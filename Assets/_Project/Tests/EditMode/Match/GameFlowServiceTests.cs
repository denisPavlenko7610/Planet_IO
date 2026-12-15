using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace PlanetIO.Tests
{
	public sealed class GameFlowServiceTests
	{
		private sealed class LoadingViewSpy : IGameLoadingView
		{
			public int ShowCount { get; private set; }
			public int HideCount { get; private set; }

			public void Show() => ShowCount++;

			public void Hide() => HideCount++;
		}

		private readonly List<(GameState Previous, GameState Next)> _transitions = new();
		private GameObject _root;
		private LoadingViewSpy _loadingView;
		private GameFlowService _service;

		[SetUp]
		public void SetUp()
		{
			_transitions.Clear();
			_root = new GameObject("GameFlowServiceTests");
			_loadingView = new LoadingViewSpy();
			FoodSpawner foodSpawner = _root.AddComponent<FoodSpawner>();
			FoodPool foodPool = _root.AddComponent<FoodPool>();
			NetworkWorldReadyState worldReadyState = _root.AddComponent<NetworkWorldReadyState>();
			MatchWorldInitializer worldInitializer = new(
				foodSpawner,
				_root.AddComponent<CometSpawner>(),
				_root.AddComponent<EnemySpawner>(),
				foodPool,
				_root.AddComponent<CometPool>(),
				_root.AddComponent<EnemyPool>(),
				worldReadyState);
			_service = new GameFlowService(
				foodSpawner,
				foodPool,
				_root.AddComponent<NetworkManager>(),
				worldReadyState,
				worldInitializer,
				new FakePlayerRegistry(),
				_loadingView,
				new FakeNetworkSession());
			_service.StateChanged += (previous, next) => _transitions.Add((previous, next));
		}

		[TearDown]
		public void TearDown()
		{
			Object.DestroyImmediate(_root);
		}

		[UnityTest]
		public IEnumerator StartAsync_WithoutListeningNetwork_FailsStartupAndShutsDown()
		{
			yield return AwaitableTestRunner.Run(_service.StartAsync());

			Assert.That(_service.State, Is.EqualTo(GameState.ShuttingDown));
			Assert.That(_service.IsGameplayActive, Is.False);
			Assert.That(_loadingView.ShowCount, Is.EqualTo(1));
			Assert.That(_loadingView.HideCount, Is.GreaterThanOrEqualTo(1));
			Assert.That(
				_transitions,
				Is.EqualTo(new[]
				{
					(GameState.None, GameState.Initializing),
					(GameState.Initializing, GameState.ShuttingDown)
				}));
		}

		[Test]
		public void Dispose_ShutsDownOnceAndHidesLoading()
		{
			_service.Dispose();
			_service.Dispose();

			Assert.That(_service.State, Is.EqualTo(GameState.ShuttingDown));
			Assert.That(_service.IsGameplayActive, Is.False);
			Assert.That(_transitions, Has.Count.EqualTo(1));
			Assert.That(_loadingView.HideCount, Is.GreaterThanOrEqualTo(1));
		}

		[Test]
		public void SessionLostWhileWaiting_EndsTheGameAndHidesLoading()
		{
			typeof(GameFlowService).GetProperty(nameof(GameFlowService.State)).SetValue(_service, GameState.WaitingForPlayers);
			int hiddenBefore = _loadingView.HideCount;

			_service.Tick();

			Assert.That(_service.State, Is.EqualTo(GameState.GameOver));
			Assert.That(_loadingView.HideCount, Is.EqualTo(hiddenBefore + 1));
		}

		[TestCase(GameState.None, GameState.Initializing, true)]
		[TestCase(GameState.Initializing, GameState.WaitingForPlayers, true)]
		[TestCase(GameState.WaitingForPlayers, GameState.Playing, true)]
		[TestCase(GameState.WaitingForPlayers, GameState.GameOver, true)]
		[TestCase(GameState.Playing, GameState.GameOver, true)]
		[TestCase(GameState.GameOver, GameState.ShuttingDown, true)]
		[TestCase(GameState.None, GameState.ShuttingDown, true)]
		[TestCase(GameState.ShuttingDown, GameState.ShuttingDown, false)]
		[TestCase(GameState.None, GameState.Playing, false)]
		[TestCase(GameState.Initializing, GameState.Playing, false)]
		[TestCase(GameState.GameOver, GameState.Playing, false)]
		[TestCase(GameState.ShuttingDown, GameState.Initializing, false)]
		[TestCase(GameState.Playing, GameState.WaitingForPlayers, false)]
		public void Transitions_FollowTheStateMachine(GameState from, GameState to, bool allowed)
		{
			MethodInfo check = typeof(GameFlowService).GetMethod("IsValidTransition", BindingFlags.NonPublic | BindingFlags.Static);

			Assert.That(check.Invoke(null, new object[] { from, to }), Is.EqualTo(allowed));
		}

		[Test]
		public void BeforeStart_TickAndFinishGameDoNotChangeState()
		{
			_service.Tick();
			_service.FinishGame();

			Assert.That(_service.State, Is.EqualTo(GameState.None));
			Assert.That(_service.IsGameplayActive, Is.False);
			Assert.That(_transitions, Is.Empty);
		}
	}
}
