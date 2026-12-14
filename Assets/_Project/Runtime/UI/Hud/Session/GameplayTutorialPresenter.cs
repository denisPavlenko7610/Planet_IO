using System;
using System.Collections.Generic;
using RD.Localization;
using RD.Pause;
using RD.Settings;
using RD.Tutorials;
using UnityEngine;
using VContainer.Unity;

namespace PlanetIO.UI.Hud
{
	public sealed class GameplayTutorialPresenter : IStartable, ITickable, IDisposable
	{
		private enum Lesson
		{
			Move,
			Food,
			Bot,
			Comet,
			BlackHole,
			Rank,
			Count
		}

		private const float ScanInterval = 0.2f;
		private const float DesktopControlsSeconds = 8f;
		private const float FoodNoticeDistance = 4f;
		private const float CometNoticeDistance = 5f;
		private const float BotNoticeDistance = 6f;

		private readonly SessionHudView _hud;
		private readonly LocalPlayerProvider _players;
		private readonly PlanetDirectory _arena;
		private readonly ILocalizationService _localization;
		private readonly ISettingsService _settings;
		private readonly IAnalyticsService _analytics;
		private readonly INetworkSessionService _session;
		private readonly IGameStateService _game;
		private readonly IPauseService _pauses;
		private readonly IFoodService _food;
		private readonly IProgressionService _progression;
		private readonly ObjectPool<Comet> _comets;
		private readonly TutorialService _tutorials = new(new PlayerPrefsTutorialProgressStore("PlanetIO.Onboarding."));
		private readonly TutorialDefinition[] _lessons = new TutorialDefinition[(int)Lesson.Count];
		private readonly List<FoodRecord> _nearbyFood = new();
		private IDisposable _pause;
		private int _lessonsRemaining;
		private int _lastRank;
		private bool _rankIncreased;
		private float _nextScan;
		private float _desktopControlsRemaining;

		public GameplayTutorialPresenter(
			SessionHudView view,
			LocalPlayerProvider players,
			PlanetDirectory arena,
			ILocalizationService localization,
			ISettingsService settings,
			IAnalyticsService analytics,
			INetworkSessionService session,
			IGameStateService game,
			IPauseService pauses,
			IFoodService food,
			IProgressionService progression,
			ObjectPool<Comet> comets)
		{
			_hud = view;
			_players = players;
			_arena = arena;
			_localization = localization;
			_settings = settings;
			_analytics = analytics;
			_session = session;
			_game = game;
			_pauses = pauses;
			_food = food;
			_progression = progression;
			_comets = comets;
		}

		public void Start()
		{
			if (WebControls.ShowKeyboardControls && _session.Mode == NetworkSessionMode.SinglePlayer)
			{
				_desktopControlsRemaining = DesktopControlsSeconds;
				_hud.DesktopControlsDismissed += OnDesktopControlsDismissed;
			}

			if (_session.Mode != NetworkSessionMode.SinglePlayer || _settings.Get(GameSettingKeys.TutorialCompleted))
			{
				return;
			}

			if (!WebControls.ShowKeyboardControls)
			{
				AddLesson(Lesson.Move, "move", LocalizationKeys.FtueMove);
			}

			AddLesson(Lesson.Food, "food", LocalizationKeys.TutorialEat);
			AddLesson(Lesson.Bot, "bot", LocalizationKeys.TutorialBot);
			AddLesson(Lesson.Comet, "comet", LocalizationKeys.TutorialComet);
			AddLesson(Lesson.BlackHole, "black-hole", LocalizationKeys.TutorialBlackHole);
			AddLesson(Lesson.Rank, "rank", LocalizationKeys.TutorialRank);
			_lastRank = _progression.Rank;

			_tutorials.Started += OnLessonStarted;
			_tutorials.StepChanged += RenderLesson;
			_tutorials.Ended += OnLessonEnded;
			_progression.Changed += OnProgressionChanged;
			_localization.LocaleChanged += OnLocaleChanged;
			_hud.TutorialContinued += OnContinue;
			_hud.TutorialSkipped += OnSkip;
		}

		public void Dispose()
		{
			_tutorials.Cancel();
			_tutorials.Started -= OnLessonStarted;
			_tutorials.StepChanged -= RenderLesson;
			_tutorials.Ended -= OnLessonEnded;
			_progression.Changed -= OnProgressionChanged;
			_localization.LocaleChanged -= OnLocaleChanged;
			_hud.TutorialContinued -= OnContinue;
			_hud.TutorialSkipped -= OnSkip;
			_hud.DesktopControlsDismissed -= OnDesktopControlsDismissed;

			foreach (TutorialDefinition lesson in _lessons)
			{
				if (lesson != null)
				{
					UnityEngine.Object.Destroy(lesson);
				}
			}
		}

		public void Tick()
		{
			if (_desktopControlsRemaining > 0f)
			{
				bool showControls = _game.IsGameplayActive && _hud.CanShowTutorial && !_pauses.IsPaused;
				if (showControls)
				{
					_desktopControlsRemaining -= Time.unscaledDeltaTime;
				}

				_hud.SetDesktopControlsVisible(showControls && _desktopControlsRemaining > 0f);

				return;
			}

			if (_lessonsRemaining == 0 || _pauses.IsPaused || _session.Mode != NetworkSessionMode.SinglePlayer)
			{
				return;
			}

			Player player = _players.LocalPlayer;
			if (player == null || !player.IsSpawned)
			{
				return;
			}

			if (player.IsDefeated)
			{
				if (_rankIncreased && _hud.IsShowingDefeat)
				{
					TryShow(Lesson.Rank);
				}

				return;
			}

			if (!_game.IsGameplayActive || !_hud.CanShowTutorial)
			{
				return;
			}

			if (TryShow(Lesson.Move))
			{
				return;
			}

			if (Time.time < _nextScan)
			{
				return;
			}

			_nextScan = Time.time + ScanInterval;
			ScanEncounters(player);
		}

		private void OnDesktopControlsDismissed()
		{
			_desktopControlsRemaining = 0f;
			_hud.SetDesktopControlsVisible(false);
		}

		private void AddLesson(Lesson lesson, string id, string description)
		{
			TutorialDefinition definition = TutorialDefinition.CreateRuntime(id,
				new TutorialStep(id).WithDescriptionKey(description));
			if (_tutorials.IsFinished(definition))
			{
				UnityEngine.Object.Destroy(definition);

				return;
			}

			_lessons[(int)lesson] = definition;
			_lessonsRemaining++;
		}

		private void ScanEncounters(Player player)
		{
			Vector2 position = player.transform.position;
			UnityEngine.Camera camera = UnityEngine.Camera.main;
			if (camera == null)
			{
				return;
			}

			MapFeatureField.Anchor hole = MapFeatureField.GetAnchor(MapFeatureField.BlackHoleSlot);
			float holeNoticeDistance = hole.ZoneRadius + 2f;
			if (IsPending(Lesson.BlackHole) && hole.Radius > 0f &&
				IsNear(hole.Position, position, holeNoticeDistance) && TryShow(Lesson.BlackHole))
			{
				return;
			}

			if (IsPending(Lesson.Comet))
			{
				IReadOnlyList<Comet> comets = _comets.Created;
				for (int index = 0; index < comets.Count; index++)
				{
					Comet comet = comets[index];
					if (comet != null && comet.IsSpawned && IsNear(comet.transform.position, position, CometNoticeDistance) &&
						IsVisible(camera, comet.transform.position) && TryShow(Lesson.Comet))
					{
						return;
					}
				}
			}

			if (IsPending(Lesson.Food) && _food.World != null)
			{
				_food.Query(position, FoodNoticeDistance, _nearbyFood);
				foreach (FoodRecord food in _nearbyFood)
				{
					if (IsVisible(camera, food.Position) && TryShow(Lesson.Food))
					{
						return;
					}
				}
			}

			if (IsPending(Lesson.Bot))
			{
				foreach (PlanetBody planet in _arena.All)
				{
					if (planet is Enemy enemy && enemy.IsSpawned && enemy.AreMoonsVisible &&
						IsNear(enemy.transform.position, position, BotNoticeDistance) &&
						IsVisible(camera, enemy.transform.position) && TryShow(Lesson.Bot))
					{
						return;
					}
				}
			}
		}

		private static bool IsNear(Vector2 target, Vector2 position, float range)
		{
			return (target - position).sqrMagnitude <= range * range;
		}

		private static bool IsVisible(UnityEngine.Camera camera, Vector3 position)
		{
			Vector3 point = camera.WorldToViewportPoint(position);

			return point.z > 0f && point.x >= 0f && point.x <= 1f && point.y >= 0f && point.y <= 1f;
		}

		private bool IsPending(Lesson lesson) => _lessons[(int)lesson] != null;

		private bool TryShow(Lesson lesson)
		{
			TutorialDefinition definition = _lessons[(int)lesson];

			return definition != null && _tutorials.Start(definition);
		}

		private void OnProgressionChanged()
		{
			int rank = _progression.Rank;
			_rankIncreased |= rank > _lastRank;
			_lastRank = rank;
		}

		private void OnLessonStarted(TutorialDefinition _) => _pause = _pauses.RequestPause("tutorial");

		private void RenderLesson(TutorialStepState state)
		{
			_hud.ShowTutorial(
				_localization.Get(state.Step.DescriptionKey),
				_localization.Get(LocalizationKeys.TutorialContinue),
				_localization.Get(LocalizationKeys.TutorialSkip));
		}

		private void OnLocaleChanged(LocaleChanged _)
		{
			if (_tutorials.TryGetCurrentStep(out TutorialStepState state))
			{
				RenderLesson(state);
			}
		}

		private void OnContinue()
		{
			if (_tutorials.IsActive)
			{
				_tutorials.CompleteCurrentStep();
			}
		}

		private void OnSkip()
		{
			if (_tutorials.IsActive)
			{
				_tutorials.Skip();
			}
		}

		private void OnLessonEnded(TutorialEnded ended)
		{
			_hud.HideTutorial();
			_pause?.Dispose();
			_pause = null;

			if (ended.Reason == TutorialEndReason.Cancelled)
			{
				return;
			}

			int index = Array.IndexOf(_lessons, ended.Tutorial);
			_analytics.Track(AnalyticsEvents.TutorialStep, ("step", ended.Tutorial.Id),
				("skipped", ended.Reason == TutorialEndReason.Skipped ? 1 : 0));

			_lessons[index] = null;
			UnityEngine.Object.Destroy(ended.Tutorial);
			_lessonsRemaining--;

			if (ended.Reason == TutorialEndReason.Skipped || _lessonsRemaining == 0)
			{
				_lessonsRemaining = 0;
				_settings.Set(GameSettingKeys.TutorialCompleted, true);
				_settings.Flush();
			}
		}
	}
}
