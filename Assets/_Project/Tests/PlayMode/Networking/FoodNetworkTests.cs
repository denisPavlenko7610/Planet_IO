using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using NUnit.Framework;
using PlanetIO.Core.Contracts.Loading;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace PlanetIO.Tests
{
	public sealed class FoodNetworkTests
	{
		private readonly List<GameObject> _objects = new();
		private readonly List<NetworkManager> _managers = new();
		private readonly List<ScriptableObject> _assets = new();
		private NetworkManager Node(string name, ushort port)
		{
			GameObject obj = new GameObject(name);
			_objects.Add(obj);
			NetworkManager manager = obj.AddComponent<NetworkManager>();
			UnityTransport transport = obj.AddComponent<UnityTransport>();
			transport.SetConnectionData("127.0.0.1", port);
			manager.NetworkConfig = new NetworkConfig { NetworkTransport = transport };
			manager.NetworkConfig.EnableSceneManagement = false;
			manager.NetworkConfig.ForceSamePrefabs = false;
			_managers.Add(manager);

			return manager;
		}

		private FoodSpawner Food(NetworkManager manager)
		{
			GameObject obj = new GameObject("Food table " + manager.name);
			_objects.Add(obj);
			FoodPool config = obj.AddComponent<FoodPool>();
			FoodSpawner spawner = obj.AddComponent<FoodSpawner>();
			spawner.Initialize(config, manager);

			return spawner;
		}

		private static IEnumerator Wait(System.Func<bool> condition)
		{
			float end = Time.realtimeSinceStartup + 15f;
			while (!condition() && Time.realtimeSinceStartup < end) yield return null;
			Assert.That(condition(), Is.True, "Food replication did not converge before timeout.");
		}

		[UnityTest, Timeout(60000)]
		public IEnumerator LateJoinWaitsForFoodHandlerAndRepairsRevisionGaps()
		{
			ushort port;
			using (UdpClient socket = new(0))
			{
				port = (ushort)((IPEndPoint)socket.Client.LocalEndPoint).Port;
			}

			NetworkManager host = Node("Food baseline host", port);
			Assert.That(host.StartHost(), Is.True);
			FoodSpawner server = Food(host);
			const int recordCount = 2000;
			for (int index = 0; index < recordCount; index++)
			{
				server.CreateObject();
			}

			server.MarkWorldReady();
			FoodReplication hostReplication = Replication(server);
			NetworkManager remote = Node("Food baseline late joiner", port);
			Assert.That(remote.StartClient(), Is.True);
			yield return Wait(() => remote.IsConnectedClient);

			yield return new WaitForSecondsRealtime(2.25f);
			Assert.That(hostReplication.SentPackets, Is.Zero, "The host sent food before the client's Game-scene handler was ready.");

			FoodSpawner client = Food(remote);
			yield return Wait(() => client.IsReplicaReady);
			yield return new WaitForSecondsRealtime(2.25f);
			Assert.That(client.World.ActiveCount, Is.EqualTo(recordCount));
			const int snapshotPackets = 2 + (recordCount + FoodPacketWriter.RecordsPerPacket - 1) / FoodPacketWriter.RecordsPerPacket;
			Assert.That(hostReplication.SentPackets, Is.EqualTo(snapshotPackets), "A late join should send one complete baseline.");
			TestContext.WriteLine($"One food baseline: {hostReplication.SentPackets} packets, {hostReplication.SentBytes} payload bytes.");

			FoodReplica replica = Replication(client).Replica;
			FoodPacketWriter gap = new();
			gap.Reset(FoodMessage.Delta, replica.Epoch, replica.Revision + 2);
			gap.Byte(0);
			replica.Receive(gap.Buffer, gap.Length);
			Assert.That(replica.NeedsSnapshot, Is.True);

			yield return Wait(() => !replica.NeedsSnapshot);
			Assert.That(replica.World.ActiveCount, Is.EqualTo(recordCount));
			Assert.That(hostReplication.SentPackets, Is.EqualTo(2 * snapshotPackets), "A revision gap should send one repair baseline.");
		}

		private static FoodReplication Replication(FoodSpawner spawner)
		{
			FieldInfo field = typeof(FoodSpawner).GetField("_replication", BindingFlags.Instance | BindingFlags.NonPublic);

			return (FoodReplication)field.GetValue(spawner);
		}

		[UnityTest, Timeout(60000)]
		public IEnumerator BinarySnapshotsDeltasLateJoinAndIdleTrafficWorkOverNgoTransport()
		{
			ushort port;
			using (UdpClient socket = new UdpClient(0)) port = (ushort)((IPEndPoint)socket.Client.LocalEndPoint).Port;
			NetworkManager host = Node("Food test host", port);
			Assert.That(host.StartHost(), Is.True);
			FoodSpawner server = Food(host);
			for (int i = 0; i < 2000; i++) server.CreateObject();
			server.MarkWorldReady();
			NetworkManager remote = Node("Food test client", port);
			Assert.That(remote.StartClient(), Is.True);
			FoodSpawner client = Food(remote);
			yield return Wait(() => remote.IsConnectedClient && client.IsReplicaReady);
			Assert.That(client.World.ActiveCount, Is.EqualTo(2000));
			Assert.That(host.SpawnManager.SpawnedObjects.Count, Is.Zero, "Food must not spawn individual NGO objects.");
			FoodRecord first = server.World.At(0);
			first.Position = Vector2.one;
			yield return Wait(() => client.World.Find(first.Id)?.Position == first.Position);

			NetworkManager late = Node("Food test late joiner", port);
			Assert.That(late.StartClient(), Is.True);
			FoodSpawner lateClient = Food(late);
			yield return Wait(() => late.IsConnectedClient && lateClient.IsReplicaReady);
			Assert.That(lateClient.World.ActiveCount, Is.EqualTo(2000));
			ulong old = first.Id;
			server.Respawn(first);
			yield return Wait(() => client.World.Find(first.Id) != null && lateClient.World.Find(first.Id) != null);
			Assert.That(client.World.Find(old), Is.Null);
			Assert.That(lateClient.World.Find(first.Id).Position, Is.EqualTo(first.Position));
			FoodReplication replication = Replication(server);
			yield return new WaitForSecondsRealtime(0.3f);
			int packets = replication.SentPackets;
			yield return new WaitForSecondsRealtime(0.4f);
			Assert.That(replication.SentPackets, Is.EqualTo(packets), "Idle food must send no per-item updates.");
			Debug.Log($"Food replication: 2000 records, host and two clients, payload sent={replication.SentBytes} bytes; idle packets=0.");
		}

		[UnityTest, Timeout(60000)]
		public IEnumerator FailedWorldInitializationRequestsMenuRecovery()
		{
			NetworkManager manager = Node("Offline game", 0);
			SessionSpy session = new();
			GameFlowService flow = GameFlow(manager, session, out _, out _);
			yield return WaitForStartup(flow.StartAsync());

			Assert.That(flow.State, Is.EqualTo(GameState.ShuttingDown));
			Assert.That(session.LoadFailure, Is.EqualTo("World initialization failed"));
		}

		[UnityTest, Timeout(60000)]
		public IEnumerator GuestReturnsToMenuIfFoodArrivesWithoutWorldReady()
		{
			ushort port = FreePort();
			NetworkManager host = Node("World startup host", port);
			Assert.That(host.StartHost(), Is.True);
			FoodSpawner hostFood = Food(host);
			hostFood.CreateObject();
			hostFood.MarkWorldReady();

			NetworkManager guest = Node("World startup guest", port);
			Assert.That(guest.StartClient(), Is.True);
			yield return Wait(() => guest.IsConnectedClient);
			SessionSpy session = new();
			GameFlowService flow = GameFlow(guest, session, out FoodSpawner guestFood, out LoadingViewSpy loading);
			yield return WaitForStartup(flow.StartAsync());
			yield return Wait(() => guestFood.IsReplicaReady);

			flow.Tick();
			Assert.That(flow.State, Is.EqualTo(GameState.WaitingForPlayers));
			typeof(GameFlowService).GetField("_readinessDeadline", BindingFlags.Instance | BindingFlags.NonPublic)
				.SetValue(flow, Time.realtimeSinceStartupAsDouble);

			flow.Tick();
			Assert.That(flow.State, Is.EqualTo(GameState.ShuttingDown));
			Assert.That(loading.Visible, Is.False);
			Assert.That(session.LoadFailure, Is.EqualTo("Timed out waiting for the game world to become ready"));
		}

		[UnityTest, Timeout(60000)]
		public IEnumerator GuestPlayAgainWaitsForRespawnAndUsesTheFreshPlanetStats()
		{
			const uint playerHash = 0x150f;
			ushort port = FreePort();
			NetworkManager host = Node("Run host", port);
			Assert.That(host.StartHost(), Is.True);
			FoodSpawner food = Food(host);

			NetworkManager guest = Node("Run guest", port);
			Assert.That(guest.StartClient(), Is.True);
			yield return Wait(() => guest.IsConnectedClient);
			PlanetDirectory hostArena = new(host);
			PlanetDirectory guestArena = new(guest);
			RunDependencies deps = new();
			PlanetSkinCatalog skins = ScriptableObject.CreateInstance<PlanetSkinCatalog>();
			_assets.Add(skins);
			FixturePlayerHandler handler = new(() => CreatePlayer(guest, guestArena, food, deps, skins, playerHash));
			Assert.That(guest.PrefabHandler.AddHandler(playerHash, handler), Is.True);
			NetworkObject serverObject = CreatePlayer(host, hostArena, food, deps, skins, playerHash);
			serverObject.SpawnAsPlayerObject(guest.LocalClientId);
			yield return Wait(() => guestArena.LocalPlayer != null);
			Player serverPlayer = serverObject.GetComponent<Player>();
			Player guestPlayer = guestArena.LocalPlayer;
			LocalPlayerProvider provider = new(guestArena);
			provider.Tick();
			serverPlayer.Capacity = 0.9f;
			yield return Wait(() => Mathf.Approximately(guestPlayer.Capacity, 0.9f) && guestPlayer.Tier > TierRules.MinTier);
			int previousTier = guestPlayer.Tier;
			string sharedName = guestPlayer.DisplayName;
			serverPlayer.Defeat(sharedName, killerTier: previousTier + 1);

			using RunResultService runs = new(deps, deps, provider, null, deps, deps);
			runs.Start();
			long firstRun = runs.Current.RunId;
			yield return Wait(() => runs.CurrentResult != null);

			Assert.That(runs.KillerName, Is.EqualTo(sharedName));
			Assert.That(deps.ReportedKillerTier, Is.EqualTo(previousTier + 1));
			runs.PlayAgain();
			Assert.That(guestPlayer.IsDefeated, Is.True);
			Assert.That(runs.Current.RunId, Is.EqualTo(firstRun));

			yield return Wait(() =>
			{
				runs.Tick();

				return runs.Current.RunId != firstRun;
			});

			Assert.That(guestPlayer.IsDefeated, Is.False);
			Assert.That(runs.Current.PeakScore, Is.EqualTo(Constants.CapacityToScore(guestPlayer.InitialCapacity)));
			Assert.That(runs.Current.PeakTier, Is.EqualTo(TierRules.MinTier));
		}

		private GameFlowService GameFlow(
			NetworkManager manager, SessionSpy session, out FoodSpawner food, out LoadingViewSpy loading)
		{
			GameObject root = new("World startup");
			_objects.Add(root);
			GameObject inactiveSpawners = new("Unused server spawners");
			inactiveSpawners.SetActive(false);
			inactiveSpawners.transform.SetParent(root.transform);
			food = root.AddComponent<FoodSpawner>();
			loading = new LoadingViewSpy();
			FoodPool foodPool = root.AddComponent<FoodPool>();
			NetworkWorldReadyState worldReady = root.AddComponent<NetworkWorldReadyState>();
			MatchWorldInitializer initializer = new(
				food, inactiveSpawners.AddComponent<CometSpawner>(), inactiveSpawners.AddComponent<EnemySpawner>(),
				foodPool, root.AddComponent<CometPool>(), root.AddComponent<EnemyPool>(), worldReady);

			return new GameFlowService(food, foodPool, manager, worldReady, initializer, new PlayerRegistryStub(), loading, session);
		}

		private NetworkObject CreatePlayer(
			NetworkManager manager, PlanetDirectory arena, FoodSpawner food, RunDependencies deps,
			PlanetSkinCatalog skins, uint hash)
		{
			GameObject root = new("Loopback player");
			_objects.Add(root);
			root.SetActive(false);
			NetworkObject networkObject = root.AddComponent<NetworkObject>();
			networkObject.AutoObjectParentSync = false;
			BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
			typeof(NetworkObject).GetField("GlobalObjectIdHash", fields).SetValue(networkObject, hash);
			typeof(NetworkObject).GetField("NetworkManagerOwner", fields).SetValue(networkObject, manager);
			root.AddComponent<CircleCollider2D>();
			Rigidbody2D body = root.AddComponent<Rigidbody2D>();
			body.simulated = false;
			Player player = root.AddComponent<Player>();
			player.ConstructArena(arena);
			player.Construct(null, food, null, null, deps, deps, null, null, skins);
			root.SetActive(true);

			return networkObject;
		}

		private static IEnumerator WaitForStartup(Awaitable startup)
		{
			Awaitable.Awaiter awaiter = startup.GetAwaiter();
			yield return Wait(() => awaiter.IsCompleted);
			awaiter.GetResult();
		}

		private static ushort FreePort()
		{
			using UdpClient socket = new(0);

			return (ushort)((IPEndPoint)socket.Client.LocalEndPoint).Port;
		}

		private sealed class LoadingViewSpy : IGameLoadingView
		{
			public bool Visible { get; private set; }

			public void Show() => Visible = true;

			public void Hide() => Visible = false;
		}

		private sealed class PlayerRegistryStub : IPlayerRegistry
		{
			public int Count => 0;
			public Player LocalPlayer => null;

			public bool IsAnyPlayerWithinDistance(Vector2 position, float maxDistance) => false;
		}

		private sealed class SessionSpy : INetworkSessionService
		{
			public string LoadFailure { get; private set; }

			public Awaitable ReturnToMenuAfterLoadFailureAsync(string reason)
			{
				LoadFailure = reason;

				return Awaitable.NextFrameAsync();
			}

			public event Action<float> LoadingProgressChanged { add { } remove { } }
			public event Action<NetworkSessionState, string> StateChanged { add { } remove { } }

			public NetworkSessionState State => NetworkSessionState.Loading;
			public SessionFailure LastFailure => SessionFailure.None;
			public NetworkSessionMode Mode => NetworkSessionMode.Client;
			public RoomConnectionSettings CurrentRoom => RoomConnectionSettings.Default;
			public string Status => string.Empty;
			public float LoadingProgress => 0f;
			public bool IsServer => false;
			public bool IsSceneEventInProgress => false;

			public Awaitable<bool> StartHostAsync(int maxPlayers) => throw new NotSupportedException();
			public Awaitable<bool> StartClientAsync(string relayJoinCode) => throw new NotSupportedException();
			public Awaitable<bool> StartSinglePlayerAsync() => throw new NotSupportedException();
			public Awaitable<bool> StartQuickPlayAsync() => throw new NotSupportedException();
			public Awaitable ShutdownAndReturnToMenuAsync() => throw new NotSupportedException();
		}

		private sealed class FixturePlayerHandler : INetworkPrefabInstanceHandler
		{
			private readonly Func<NetworkObject> _create;

			public FixturePlayerHandler(Func<NetworkObject> create) => _create = create;

			public NetworkObject Instantiate(ulong ownerClientId, Vector3 position, Quaternion rotation) => _create();

			public void Destroy(NetworkObject networkObject) => Object.Destroy(networkObject.gameObject);
		}

		private sealed class RunDependencies :
			IGameStateService, IPlayerProfileService, IRunCompletionService, IRewardedAdsService, IAnalyticsService
		{
			public int ReportedKillerTier { get; private set; }

			public RunReward Complete(RunSummary summary, int killerTier)
			{
				ReportedKillerTier = killerTier;

				return default;
			}

			public event Action<GameState, GameState> StateChanged { add { } remove { } }
			public event Action<string> NicknameChanged { add { } remove { } }
			public event Action<int> SkinChanged { add { } remove { } }
			public event Action SkinsUnlocked { add { } remove { } }

			public GameState State => GameState.WaitingForPlayers;
			public bool IsGameplayActive => false;
			public string Nickname => "Loopback";
			public int BestScore => 0;
			public int SelectedSkin => 0;
			public bool CanShowAd => false;

			public void FinishGame() => throw new NotSupportedException();
			public void BeginShutdown() => throw new NotSupportedException();
			public void SetNickname(string nickname) => throw new NotSupportedException();
			public void SetRandomNickname() => throw new NotSupportedException();
			public bool SubmitScore(int score) => false;
			public bool IsSkinUnlocked(int skinIndex) => false;
			public void UnlockSkin(int skinIndex) => throw new NotSupportedException();
			public bool SelectSkin(int skinIndex) => false;
			public void Initialize() => throw new NotSupportedException();
			public void LoadAd() => throw new NotSupportedException();
			public void Show(Action<bool> onCompleted) => throw new NotSupportedException();
			public void Track(string eventName, params (string Key, object Value)[] parameters) { }
		}

		[UnityTearDown]
		public IEnumerator Cleanup()
		{
			foreach (NetworkManager manager in _managers) if (manager != null) manager.Shutdown();
			for (int i = 0; i < 5; i++) yield return null;
			for (int i = _objects.Count - 1; i >= 0; i--) if (_objects[i] != null) Object.Destroy(_objects[i]);
			foreach (ScriptableObject asset in _assets)
			{
				Object.Destroy(asset);
			}

			_assets.Clear();
			_objects.Clear();
			_managers.Clear();
			yield return null;
		}
	}
}
