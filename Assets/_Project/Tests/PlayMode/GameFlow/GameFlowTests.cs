using System;
using System.Collections;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using NUnit.Framework;
using PlanetIO.Bootstrap;
using PlanetIO.Infrastructure.Networking;
using PlanetIO.UI.Hud;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using VContainer;
using Object = UnityEngine.Object;

namespace PlanetIO.Tests
{
	public sealed partial class GameFlowTests
	{
		[UnityTest]
		[Timeout(45000)]
		public IEnumerator BootToSoloGameAndBackToMenu_Completes()
		{
			yield return OpenMenu();

			string[] menuTracks = { "MenuTheme", "StellerDreams" };
			yield return WaitForMusicClip(menuTracks, 5f);

			string initialMenuTrack = GameObject.Find("Addressable Music").GetComponent<AudioSource>().clip.name;

			Button soloButton = FindButton("play-with-bots");
			Assert.That(soloButton, Is.Not.Null);
			INetworkSessionService session = Resolve<INetworkSessionService>();
			VisualElement loadingOverlay = soloButton.panel.visualTree.Q<VisualElement>("session-loading");
			bool showedLoadingProgress = false;
			void ObserveLoading(NetworkSessionState state, string _)
			{
				if (state == NetworkSessionState.Loading)
				{
					showedLoadingProgress = loadingOverlay.style.display == DisplayStyle.Flex &&
						session.LoadingProgress > 0f;
				}
			}

			session.StateChanged += ObserveLoading;
			try
			{
				Click(soloButton);
				yield return WaitForScene(SceneNames.Game, 18f);
			}
			finally
			{
				session.StateChanged -= ObserveLoading;
			}

			Assert.That(showedLoadingProgress, Is.True, "The menu should show progress while NGO loads Game.");
			yield return WaitForOpponentCount(20, 5f);
			yield return WaitForMusicClip(new[] { "GameTheme", "ExplorationTheme", "SpaceEcho", "OuterSpaceLoop" }, 5f);

			Assert.That(GameObject.Find("SessionHud"), Is.Not.Null);
			Assert.That(
				Object.FindObjectsByType<Enemy>(FindObjectsInactive.Exclude).Length,
				Is.EqualTo(20)
			);

			Player localPlayer = FindLocalPlayer();
			Assert.That(localPlayer, Is.Not.Null);
			localPlayer.Defeat();

			yield return WaitForDefeatView(2f);

			Assert.That(localPlayer.IsDefeated, Is.True);

			Button leaveButton = FindButton("leave-button");
			Assert.That(leaveButton, Is.Not.Null);
			Click(leaveButton);

			yield return WaitForScene(SceneNames.Menu, 10f);
			yield return WaitForMusicClip(menuTracks.Where(name => name != initialMenuTrack).ToArray(), 5f);
		}

		[UnityTest]
		[Timeout(45000)]
		public IEnumerator LocalPlayer_PreservesSkinColorsAfterSpawnProtection()
		{
			yield return StartSoloGame();

			Player localPlayer = FindLocalPlayer();
			Assert.That(localPlayer, Is.Not.Null);

			yield return new WaitForSeconds(2.5f);

			Color expected = Color.white;
			Color actual = localPlayer.GetComponent<SpriteRenderer>().color;
			Assert.That(
				ColorDistance(expected, actual),
				Is.LessThan(0.02f),
				$"Expected {expected}, got {actual}."
			);

			yield return LeaveToMenu();
		}

		[UnityTest]
		[Timeout(45000)]
		public IEnumerator Continue_AfterLethalDamage_RestoresMassPerksAndPosition()
		{
			yield return StartSoloGame();

			Player localPlayer = FindLocalPlayer();
			Assert.That(localPlayer, Is.Not.Null);

			localPlayer.Capacity = 0.5f;
			GrantPerk(localPlayer, PerkId.SolarSail);
			ushort perks = localPlayer.PerkMask;
			localPlayer.Capacity = 0f;
			Vector3 defeatPosition = localPlayer.transform.position;
			Vector3 revivePosition = default;
			localPlayer.Revived += () => revivePosition = localPlayer.transform.position;

			yield return WaitForDefeatView(2f);

			Assert.That(localPlayer.IsDefeated, Is.True);

			Button continueButton = FindButton("continue-button");
			Assert.That(continueButton, Is.Not.Null);
			Click(continueButton);

			float deadline = Time.realtimeSinceStartup + 3f;
			while (localPlayer.IsDefeated && Time.realtimeSinceStartup < deadline)
			{
				yield return null;
			}

			Assert.That(localPlayer.IsDefeated, Is.False);
			Assert.That(localPlayer.Capacity, Is.EqualTo(0.5f).Within(1e-5f));
			Assert.That(localPlayer.PerkMask, Is.EqualTo(perks));
			Assert.That(revivePosition, Is.EqualTo(defeatPosition));
			Assert.That(localPlayer.IsSpawnProtected, Is.True);

			yield return LeaveToMenu();
		}

		[UnityTest]
		[Timeout(45000)]
		public IEnumerator PlayAgain_AfterBeingEaten_RespawnsInSameSession()
		{
			yield return StartSoloGame();

			Player localPlayer = FindLocalPlayer();
			Assert.That(localPlayer, Is.Not.Null);

			localPlayer.Defeat();
			yield return WaitForDefeatView(2f);

			Button playAgainButton = FindButton("play-again");
			Assert.That(playAgainButton, Is.Not.Null);
			Click(playAgainButton);

			float deadline = Time.realtimeSinceStartup + 3f;
			while (localPlayer.IsDefeated && Time.realtimeSinceStartup < deadline)
			{
				yield return null;
			}

			Assert.That(localPlayer.IsDefeated, Is.False);
			Assert.That(localPlayer.IsSpawnProtected, Is.True);
			Assert.That(localPlayer.Capacity, Is.GreaterThanOrEqualTo(localPlayer.MinCapacity));
			Assert.That(FindLocalPlayer(), Is.SameAs(localPlayer));

			float respawnCapacity = localPlayer.Capacity;
			int repeatedRespawnEvents = 0;
			localPlayer.Revived += () => repeatedRespawnEvents++;
			localPlayer.RespawnRpc();
			Assert.That(localPlayer.Capacity, Is.EqualTo(respawnCapacity));
			Assert.That(repeatedRespawnEvents, Is.Zero);

			yield return LeaveToMenu();
		}

		[UnityTest, SharedWorld]
		[Timeout(45000)]
		public IEnumerator Defeat_DropsLootAndContinueRestoresFullMass()
		{
			yield return StartSharedMoonGame();

			Player localPlayer = FindLocalPlayer();
			Assert.That(localPlayer, Is.Not.Null);

			localPlayer.Capacity = 1f;
			float capacity = localPlayer.Capacity;
			float droppedBefore = SumDroppedNutrition();

			localPlayer.Defeat();

			Assert.That(localPlayer.IsDefeated, Is.True);
			Assert.That(
				SumDroppedNutrition() - droppedBefore,
				Is.EqualTo(capacity * FoodSpawner.LootMassFraction).Within(1e-3f)
			);

			localPlayer.ContinueRpc();

			Assert.That(localPlayer.IsDefeated, Is.False);
			Assert.That(localPlayer.Capacity, Is.EqualTo(capacity).Within(1e-4f));
			Assert.That(SumDroppedNutrition() - droppedBefore, Is.EqualTo(0f).Within(1e-3f));

			float continuedCapacity = localPlayer.Capacity;
			int repeatedContinueEvents = 0;
			localPlayer.Revived += () => repeatedContinueEvents++;
			localPlayer.ContinueRpc();
			Assert.That(localPlayer.Capacity, Is.EqualTo(continuedCapacity));
			Assert.That(repeatedContinueEvents, Is.Zero);
		}

		[UnityTest, SharedWorld]
		[Timeout(45000)]
		public IEnumerator PlayerEatsFood_WithAndWithoutSpawnProtection([Values(true, false)] bool spawnProtected)
		{
			yield return StartSharedMoonGame();

			Player localPlayer = FindLocalPlayer();
			Assert.That(localPlayer, Is.Not.Null);

			if (spawnProtected)
			{
				localPlayer.Defeat();
				localPlayer.ContinueRpc();
			}
			else
			{
				float protectionDeadline = Time.realtimeSinceStartup + 6f;
				while (localPlayer.IsSpawnProtected && Time.realtimeSinceStartup < protectionDeadline)
				{
					yield return null;
				}
			}

			Assert.That(localPlayer.IsSpawnProtected, Is.EqualTo(spawnProtected));

			FoodRecord food = AllFood().First(item => !item.IsDropped);
			float capacityBefore = localPlayer.Capacity;

			localPlayer.TryEatFood(food);

			Assert.That(localPlayer.Capacity, Is.GreaterThan(capacityBefore));
			Assert.That(localPlayer.IsSpawnProtected, Is.EqualTo(spawnProtected));
		}

		[UnityTest, SharedWorld]
		[Timeout(45000)]
		public IEnumerator CometHit_HurtsOnlyUnprotectedPlayer([Values(true, false)] bool spawnProtected)
		{
			yield return StartSharedMoonGame();

			Player localPlayer = FindLocalPlayer();
			Assert.That(localPlayer, Is.Not.Null);

			if (spawnProtected)
			{
				localPlayer.Defeat();
				localPlayer.ContinueRpc();
			}
			else
			{
				float protectionDeadline = Time.realtimeSinceStartup + 6f;
				while (localPlayer.IsSpawnProtected && Time.realtimeSinceStartup < protectionDeadline)
				{
					yield return null;
				}
			}

			Assert.That(localPlayer.IsSpawnProtected, Is.EqualTo(spawnProtected));
			localPlayer.Capacity = 1f;

			Comet comet = Object.FindObjectsByType<Comet>(FindObjectsInactive.Exclude).First();
			float capacityBefore = localPlayer.Capacity;

			TouchWith(localPlayer, comet.GetComponent<Collider2D>());

			if (spawnProtected)
			{
				Assert.That(localPlayer.Capacity, Is.EqualTo(capacityBefore));
			}
			else
			{
				Assert.That(localPlayer.Capacity, Is.EqualTo(capacityBefore * 0.5f).Within(1e-5f));
			}
		}

		[UnityTest]
		[Timeout(45000)]
		public IEnumerator LeavingGame_ReleasesStaticPlayerState()
		{
			yield return StartSoloGame();

			IPlayerRegistry registry =
				Object.FindAnyObjectByType<GameLifetimeScope>().Container.Resolve<IPlayerRegistry>();
			Assert.That(registry.Count, Is.GreaterThan(0));
			Assert.That(registry.LocalPlayer, Is.Not.Null);

			IProgressionService progression = Resolve<IProgressionService>();
			int xp = progression.Xp;
			int dust = progression.Dust;

			yield return LeaveToMenu();
			yield return null;
			yield return null;

			Assert.That(progression.Xp, Is.EqualTo(xp));
			Assert.That(progression.Dust, Is.EqualTo(dust));
			Assert.That(registry.Count, Is.Zero);
			Assert.That(registry.LocalPlayer, Is.Null);
			Assert.That(CountDefeatAnnouncementSubscribers(), Is.Zero);
		}

		[UnityTest]
		[Timeout(45000)]
		public IEnumerator HostShutdown_ReturnsGuestToMenu()
		{
			yield return CheckGuestReturnsToMenu(withholdFoodSnapshot: false);
		}

		[UnityTest]
		[Timeout(45000)]
		public IEnumerator MissingInitialFoodSnapshot_ReturnsConnectedGuestToMenu()
		{
			yield return CheckGuestReturnsToMenu(withholdFoodSnapshot: true);
		}

		private static IEnumerator CheckGuestReturnsToMenu(bool withholdFoodSnapshot)
		{
			yield return OpenMenu();

			ushort port;
			using (UdpClient socket = new(0))
			{
				port = (ushort)((IPEndPoint)socket.Client.LocalEndPoint).Port;
			}

			NetworkSessionService session = (NetworkSessionService)Resolve<INetworkSessionService>();
			NetworkManager guest = Resolve<NetworkManager>();
			UnityTransport guestTransport = (UnityTransport)guest.NetworkConfig.NetworkTransport;
			UnityTransport.ConnectionAddressData originalAddress = guestTransport.ConnectionData;
			bool sceneManagement = guest.NetworkConfig.EnableSceneManagement;
			bool samePrefabs = guest.NetworkConfig.ForceSamePrefabs;
			bool connectionApproval = guest.NetworkConfig.ConnectionApproval;

			GameObject hostObject = new("Room shutdown test host");
			NetworkManager host = hostObject.AddComponent<NetworkManager>();
			UnityTransport hostTransport = hostObject.AddComponent<UnityTransport>();
			hostTransport.SetConnectionData("127.0.0.1", port);
			host.NetworkConfig = new NetworkConfig
			{
				NetworkTransport = hostTransport,
				EnableSceneManagement = false,
				ForceSamePrefabs = false
			};

			try
			{
				guestTransport.SetConnectionData("127.0.0.1", port);
				guest.NetworkConfig.EnableSceneManagement = false;
				guest.NetworkConfig.ForceSamePrefabs = false;
				guest.NetworkConfig.ConnectionApproval = false;
				Assert.That(host.StartHost(), Is.True);
				Assert.That(guest.StartClient(), Is.True);
				yield return WaitUntil(() => guest.IsConnectedClient, 10f);

				// Seed the state normally reached after Relay and Game scene synchronization.
				typeof(NetworkSessionService).GetProperty(nameof(NetworkSessionService.Mode))
					.SetValue(session, NetworkSessionMode.Client);
				typeof(NetworkSessionService).GetProperty(nameof(NetworkSessionService.State))
					.SetValue(session, NetworkSessionState.InGame);

				SessionFailure expectedFailure = SessionFailure.HostLeft;
				if (withholdFoodSnapshot)
				{
					int foodRequests = 0;
					host.CustomMessagingManager.RegisterNamedMessageHandler(
						FoodReplication.MessageName, (_, _) => foodRequests++);
					SceneManager.LoadScene(SceneNames.Game);
					yield return WaitForScene(SceneNames.Game, 5f);
					yield return WaitUntil(() => foodRequests > 0, 5f);

					Assert.That(guest.IsConnectedClient, Is.True);
					Assert.That(Object.FindAnyObjectByType<FoodSpawner>().IsReplicaReady, Is.False);
					expectedFailure = SessionFailure.MatchLoadFailed;
				}
				else
				{
					host.Shutdown();
				}

				yield return WaitUntil(
					() => session.State == NetworkSessionState.Failed && session.Mode == NetworkSessionMode.None, 20f);
				Assert.That(session.LastFailure, Is.EqualTo(expectedFailure));
				if (withholdFoodSnapshot)
				{
					Assert.That(session.Status, Does.Contain("initial food snapshot"));
					Assert.That(host.IsListening, Is.True, "The host should continue running after the guest gives up.");
				}

				Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(SceneNames.Menu));
				Assert.That(guest.IsListening, Is.False);
			}
			finally
			{
				guest.NetworkConfig.EnableSceneManagement = sceneManagement;
				guest.NetworkConfig.ForceSamePrefabs = samePrefabs;
				guest.NetworkConfig.ConnectionApproval = connectionApproval;
				guestTransport.ConnectionData = originalAddress;
				Object.Destroy(hostObject);
			}
		}

		[UnityTest]
		[Timeout(45000)]
		public IEnumerator LeavingDuringGameLoad_ReturnsToMenuAndRestoresInteraction()
		{
			yield return OpenMenu();

			INetworkSessionService session = Resolve<INetworkSessionService>();
			Button soloButton = FindButton("play-with-bots");
			Click(soloButton);
			yield return WaitUntil(() => session.State == NetworkSessionState.Loading, 5f);

			_ = session.ShutdownAndReturnToMenuAsync();
			yield return WaitUntil(() => session.State == NetworkSessionState.Offline, 10f);
			Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(SceneNames.Menu));
			Assert.That(session.State, Is.EqualTo(NetworkSessionState.Offline));
			Assert.That(FindButton("play-with-bots").enabledInHierarchy, Is.True);
		}

		[UnityTest]
		[Timeout(45000)]
		public IEnumerator RejectedGameSceneLoad_ReturnsToMenuAndAllowsAnotherMatch()
		{
			yield return OpenMenu();

			INetworkSessionService session = Resolve<INetworkSessionService>();
			NetworkManager manager = Resolve<NetworkManager>();
			Awaitable<bool> starting = session.StartSinglePlayerAsync();
			manager.SceneManager.VerifySceneBeforeLoading = (_, sceneName, _) => sceneName != SceneNames.Game;

			bool started = false;
			yield return Await(starting, result => started = result);
			Assert.That(started, Is.False, "A rejected Game load should fail the start request.");
			yield return WaitUntil(
				() => session.State == NetworkSessionState.Failed && session.Mode == NetworkSessionMode.None, 15f);

			Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(SceneNames.Menu));
			Assert.That(session.LastFailure, Is.EqualTo(SessionFailure.MatchLoadFailed));
			Assert.That(session.Status, Does.Contain(SceneEventProgressStatus.SceneFailedVerification.ToString()));
			Assert.That(manager.IsListening, Is.False);

			yield return StartSoloGame();
			yield return WaitForGameplay(5f);
		}

		[UnityTest]
		[Timeout(45000)]
		public IEnumerator RejectedSessionStart_DoesNotChangeActiveSession([Values("ABCD", "")] string roomCode)
		{
			yield return StartSoloGame();

			INetworkSessionService session = Resolve<INetworkSessionService>();
			RoomConnectionSettings activeRoom = session.CurrentRoom;
			NetworkSessionMode activeMode = session.Mode;
			NetworkSessionState activeState = session.State;
			SessionFailure activeFailure = session.LastFailure;
			string activeStatus = session.Status;
			bool started = true;

			yield return Await(session.StartClientAsync(roomCode), result => started = result);

			Assert.That(started, Is.False);
			Assert.That(session.CurrentRoom, Is.EqualTo(activeRoom));
			Assert.That(session.Mode, Is.EqualTo(activeMode));
			Assert.That(session.State, Is.EqualTo(activeState));
			Assert.That(session.LastFailure, Is.EqualTo(activeFailure));
			Assert.That(session.Status, Is.EqualTo(activeStatus));

			yield return LeaveToMenu();
		}

		[UnityTest]
		[Timeout(45000)]
		public IEnumerator RoomApproval_RejectsClientWhenRoomIsFull()
		{
			yield return StartSoloGame();

			ConnectionApprovalHandler handler = new(Resolve<NetworkManager>());
			byte[] payload = ConnectionApprovalHandler.SerializePayload(
				new ConnectionApprovalHandler.RoomConnectionPayload
				{
					Protocol = RoomRules.ProtocolVersion,
					Nickname = "Guest"
				}
			);
			NetworkManager.ConnectionApprovalRequest request = new() { ClientNetworkId = 99, Payload = payload };

			NetworkManager.ConnectionApprovalResponse full = new();
			handler.ApproveRoomConnection(request, full, new RoomConnectionSettings("ROOM", 1));
			NetworkManager.ConnectionApprovalResponse spare = new();
			handler.ApproveRoomConnection(request, spare, new RoomConnectionSettings("ROOM", 2));

			Assert.That(full.Approved, Is.False);
			Assert.That(full.Reason, Is.EqualTo(SessionFailureReasons.RoomFull));
			Assert.That(spare.Approved, Is.True);

			yield return LeaveToMenu();
		}

		[UnityTest]
		[Timeout(45000)]
		public IEnumerator Boost_StopsWhenMassIsInsufficientAndResetsAfterRespawn()
		{
			yield return StartSoloGame();
			yield return WaitForGameplay(10f);

			Player player = FindLocalPlayer();
			PlayerMovement movement = player.GetComponent<PlayerMovement>();
			foreach (FoodRecord food in AllFood())
			{
				food.TryClaim();
			}

			player.Capacity = player.MinCapacity + 0.001f;
			movement.SendMessage("OnBoostChanged", true);
			yield return new WaitForFixedUpdate();
			yield return new WaitForFixedUpdate();

			Assert.That(player.CanBoost, Is.False);
			Assert.That(player.IsBoosting, Is.False);
			Assert.That(
				player.GetComponent<Rigidbody2D>().linearVelocity.magnitude,
				Is.LessThanOrEqualTo(ReadPrivateField<float>(movement, "_normalSpeed") + 0.01f)
			);

			player.Defeat();
			player.RespawnRpc();
			Assert.That(ReadPrivateField<bool>(movement, "_isBoosting"), Is.False);
			yield return LeaveToMenu();
		}

		[UnityTest]
		[Timeout(45000)]
		public IEnumerator UnityInstantiatedPlayer_IsInjectedBeforeEnable()
		{
			yield return StartSoloGame();

			GameLifetimeScope scope = Object.FindAnyObjectByType<GameLifetimeScope>();
			IPlayerRegistry registry = scope.Container.Resolve<IPlayerRegistry>();
			NetworkObject prefab = scope.Container.Resolve<NetworkObject>();
			int countBefore = registry.Count;
			NetworkObject replica = Object.Instantiate(prefab);
			try
			{
				Assert.That(registry.Count, Is.EqualTo(countBefore + 1));
				Assert.That(
					ReadPrivateField<IGameStateService>(
						replica.GetComponent<PlayerMovement>(),
						"_gameStateService"
					),
					Is.SameAs(scope.Container.Resolve<IGameStateService>())
				);
			}
			finally
			{
				Object.Destroy(replica.gameObject);
			}
			yield return null;

			Assert.That(registry.Count, Is.EqualTo(countBefore));
			yield return LeaveToMenu();
		}

		private static IEnumerator StartSoloGame()
		{
			yield return OpenMenu();

			Button soloButton = FindButton("play-with-bots");
			Assert.That(soloButton, Is.Not.Null);
			Click(soloButton);

			yield return WaitForScene(SceneNames.Game, 18f);

			float deadline = Time.realtimeSinceStartup + 5f;
			while (FindLocalPlayer() == null && Time.realtimeSinceStartup < deadline)
			{
				yield return null;
			}
		}

		[UnityTearDown]
		public IEnumerator StopSession()
		{
			if (KeepSharedWorld())
			{
				yield break;
			}

			_sharedWorldActive = false;
			yield return ShutdownSession();
			if (_restoreMenuAfterSkinPurchase)
			{
				_restoreMenuAfterSkinPurchase = false;
				yield return SceneManager.LoadSceneAsync(SceneNames.Menu);
			}
		}

		private static IEnumerator ShutdownSession()
		{
			ApplicationLifetimeScope scope = Object.FindAnyObjectByType<ApplicationLifetimeScope>();
			if (scope == null || scope.Container == null)
			{
				yield break;
			}
			var operation = scope.Container.Resolve<INetworkSessionService>().ShutdownAndReturnToMenuAsync();
			var awaiter = operation.GetAwaiter();
			while (!awaiter.IsCompleted)
				yield return null;

			awaiter.GetResult();
			_menuIsFresh = SceneManager.GetActiveScene().name == SceneNames.Menu;
		}

		private static bool _menuIsFresh;

		private static IEnumerator OpenMenu()
		{
			yield return EndSharedWorld();
			bool applicationStarted = Object.FindAnyObjectByType<ApplicationLifetimeScope>() != null;
			bool menuIsFresh = _menuIsFresh && SceneManager.GetActiveScene().name == SceneNames.Menu;
			_menuIsFresh = false;
			if (!menuIsFresh)
			{
				SceneManager.LoadScene(applicationStarted ? SceneNames.Menu : SceneNames.Boot);
			}

			yield return WaitForScene(SceneNames.Menu, 30f);
		}

		private static IEnumerator LeaveToMenu()
		{
			Button leaveButton = FindButton("leave-button");
			Assert.That(leaveButton, Is.Not.Null);
			Click(leaveButton);

			yield return WaitForScene(SceneNames.Menu, 10f);
		}

		private static IPlayerProfileService ResolveProfile() => Resolve<IPlayerProfileService>();

		private static T Resolve<T>() => Object.FindAnyObjectByType<ApplicationLifetimeScope>().Container.Resolve<T>();

		private static IEnumerator Await(Awaitable<bool> operation, Action<bool> onResult)
		{
			var awaiter = operation.GetAwaiter();
			while (!awaiter.IsCompleted)
			{
				yield return null;
			}

			onResult(awaiter.GetResult());
		}

		private static IEnumerator WaitForGameplay(float timeoutSeconds)
		{
			float deadline = Time.realtimeSinceStartup + timeoutSeconds;
			while (Time.realtimeSinceStartup < deadline)
			{
				GameLifetimeScope scope = Object.FindAnyObjectByType<GameLifetimeScope>();
				if (scope != null &&
					scope.Container != null &&
					scope.Container.Resolve<IGameStateService>().IsGameplayActive)
				{
					yield break;
				}

				yield return null;
			}

			Assert.Fail("Gameplay did not become active in time.");
		}

		private static void CompletePlanetCapture(PlanetBody attacker, PlanetBody victim)
		{
			MethodInfo resolved = attacker.GetType().GetMethod("ResolvePlanetContact", BindingFlags.Instance | BindingFlags.NonPublic);
			resolved.Invoke(attacker, new object[] { victim });
		}

		private static void TouchWith(Player player, Collider2D other)
		{
			MethodInfo method = typeof(Player).GetMethod(
				"OnTriggerEnter2D",
				BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public
			);
			Assert.That(method, Is.Not.Null, "Player.OnTriggerEnter2D");
			method.Invoke(player, new object[] { other });
		}

		private static FoodRecord[] AllFood()
		{
			FoodWorld world = Object.FindFirstObjectByType<FoodSpawner>().World;
			return Enumerable.Range(0, world.UsedSlots).Select(world.At).Where(food => food?.Active == true).ToArray();
		}

		private static float SumDroppedNutrition()
		{
			float total = 0f;
			foreach (FoodRecord food in AllFood())
			{
				if (food.IsDropped)
				{
					total += food.Nutrition;
				}
			}

			return total;
		}

		private static T ReadPrivateField<T>(object target, string fieldName)
		{
			FieldInfo field = target.GetType().GetField(
				fieldName,
				BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public
			);
			Assert.That(field, Is.Not.Null, fieldName);
			return (T)field.GetValue(target);
		}

		private static int CountDefeatAnnouncementSubscribers()
		{
			FieldInfo field = typeof(Player).GetField(
				"DefeatAnnounced",
				BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public
			);
			Assert.That(field, Is.Not.Null, "Player.DefeatAnnounced backing field");
			return (field.GetValue(null) as Delegate)?.GetInvocationList().Length ?? 0;
		}

		private static float ColorDistance(Color left, Color right) => Mathf.Abs(left.r - right.r) +
			Mathf.Abs(left.g - right.g) +
			Mathf.Abs(left.b - right.b);

		private static IEnumerator WaitForScene(
			string sceneName,
			float timeoutSeconds
		)
		{
			float deadline = Time.realtimeSinceStartup + timeoutSeconds;
			while (SceneManager.GetActiveScene().name != sceneName &&
				Time.realtimeSinceStartup < deadline)
			{
				yield return null;
			}

			Assert.That(
				SceneManager.GetActiveScene().name,
				Is.EqualTo(sceneName),
				$"Scene '{sceneName}' was not loaded in time."
			);
		}

		private static IEnumerator WaitForOpponentCount(
			int minimumCount,
			float timeoutSeconds
		)
		{
			float deadline = Time.realtimeSinceStartup + timeoutSeconds;
			while (CountOpponents() < minimumCount &&
				Time.realtimeSinceStartup < deadline)
			{
				yield return null;
			}
		}

		private static IEnumerator WaitForMusicClip(
			string[] expectedClipNames,
			float timeoutSeconds
		)
		{
			float deadline = Time.realtimeSinceStartup + timeoutSeconds;
			AudioSource musicSource = null;

			while (Time.realtimeSinceStartup < deadline)
			{
				GameObject musicObject =
					GameObject.Find("Addressable Music");
				musicSource = musicObject != null
					? musicObject.GetComponent<AudioSource>()
					: null;

				if (musicSource?.clip != null &&
					expectedClipNames.Contains(musicSource.clip.name))
				{
					break;
				}

				yield return null;
			}

			Assert.That(musicSource, Is.Not.Null);
			Assert.That(musicSource.clip, Is.Not.Null);
			Assert.That(
				expectedClipNames,
				Does.Contain(musicSource.clip.name)
			);
		}

		private static int CountOpponents() => Object.FindObjectsByType<Enemy>(FindObjectsInactive.Exclude).Length;

		private static Player FindLocalPlayer() => Object.FindObjectsByType<Player>(FindObjectsInactive.Exclude)
			.FirstOrDefault(player => player.IsOwner);

		private static IEnumerator WaitForDefeatView(float timeoutSeconds)
		{
			float deadline = Time.realtimeSinceStartup + timeoutSeconds;
			while (Time.realtimeSinceStartup < deadline)
			{
				SessionHudView view =
					Object.FindAnyObjectByType<SessionHudView>(FindObjectsInactive.Exclude);
				if (view != null && view.IsDefeatVisible)
				{
					yield break;
				}

				yield return null;
			}

			Assert.Fail("Defeat UI was not shown in time.");
		}

		private static Button FindButton(string elementName)
		{
			foreach (UIDocument document in Object.FindObjectsByType<UIDocument>(FindObjectsInactive.Exclude))
			{
				Button button = document.rootVisualElement?.Q<Button>(elementName);
				if (button != null)
				{
					return button;
				}
			}

			return null;
		}

		private static void Click(Button button)
		{
			using NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled();
			submit.target = button;
			button.SendEvent(submit);
		}
	}
}