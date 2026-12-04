using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using NUnit.Framework;
using PlanetIO.Application;
using PlanetIO.Bootstrap;
using PlanetIO.UI.Hud;
using RD.Save;
using RD.Settings;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using VContainer;
using VContainer.Unity;
using Object = UnityEngine.Object;

namespace PlanetIO.Tests
{
    public sealed partial class GameFlowTests
    {
		private bool _restoreMenuAfterSkinPurchase;

		[UnityTest, Timeout(60000)]
		public IEnumerator Progress_TrackEasyExposureUntilTheNextRun()
		{
			yield return StartMoonGame();

			ISettingsService settings = Resolve<ISettingsService>();
			IRunStats stats = ResolveGame<IRunStats>();
			int previousDifficulty = settings.Get(GameSettingKeys.BotDifficulty);
			try
			{
				settings.Set(GameSettingKeys.BotDifficulty, (int)BotDifficulty.Medium);
				stats.BeginRun();
				long runId = stats.Current.RunId;
				Assert.That(stats.Current.UsedEasyDifficulty, Is.False);

				settings.Set(GameSettingKeys.BotDifficulty, (int)BotDifficulty.Easy);
				yield return null;

				settings.Set(GameSettingKeys.BotDifficulty, (int)BotDifficulty.Medium);
				yield return null;

				Assert.That(stats.Current.RunId, Is.EqualTo(runId));
				Assert.That(stats.Current.UsedEasyDifficulty, Is.True);
				stats.BeginRun();
				Assert.That(stats.Current.UsedEasyDifficulty, Is.False);
			}
			finally
			{
				settings.Set(GameSettingKeys.BotDifficulty, previousDifficulty);
			}
		}

        [UnityTest, Timeout(60000)]
        public IEnumerator Progress_DefeatAwardsRunXpOnceAndShowsTheResult()
        {
            yield return StartMoonGame();
            IProgressionService progression = Resolve<IProgressionService>();
            IRunStats stats = ResolveGame<IRunStats>();
            Player player = PrepareMoonPlayer();
            int xpBefore = progression.Xp;
            int dustBefore = progression.Dust;
            player.Capacity = 0.5f;
            yield return new WaitForSeconds(1.2f);

            player.Defeat();
            yield return WaitForDefeatView(3f);

            RunSummary summary = stats.Current;
            Assert.That(summary.DurationSeconds, Is.GreaterThan(1f));
            Assert.That(summary.PeakTier, Is.GreaterThanOrEqualTo(2));
            Assert.That(progression.Xp - xpBefore, Is.EqualTo(XpRules.RunXp(summary)));
            Assert.That(progression.Dust, Is.EqualTo(dustBefore + DustRules.RunDust(XpRules.RunXp(summary))));
            Assert.That(FindLabel("result-details").text, Is.Not.Empty);
            Assert.That(FindLabel("rank-text").text, Is.Not.Empty);
            Assert.That(FindLabel("reward-text").text, Does.Contain(XpRules.RunXp(summary).ToString()));
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator PlatformServices_DefeatCountsTheRunOnceAndEveryServiceResolves()
        {
            yield return StartMoonGame();
            IServiceStateService state = Resolve<IServiceStateService>();
            Assert.That(state.IsLoaded, Is.True);
            Assert.That(Resolve<IPostRunService>(), Is.Not.Null);
            Assert.That(Resolve<ICloudSyncService>(), Is.Not.Null);
            Assert.That(Resolve<IPlayGamesService>(), Is.Not.Null);
            Assert.That(Resolve<IReviewService>(), Is.Not.Null);
            Assert.That(System.Enum.IsDefined(typeof(BotDifficulty), Resolve<IRunDifficultyProvider>().Current), Is.True);
            int runsBefore = state.State.RunsFinished;
            Player player = PrepareMoonPlayer();
            player.Capacity = 0.5f;
            yield return new WaitForSeconds(1.2f);

            player.Defeat();
            yield return WaitForDefeatView(3f);

            Assert.That(state.State.RunsFinished, Is.EqualTo(runsBefore + 1));
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator Progress_ContinueThenSecondDefeatPaysOnlyTheDifference()
        {
            yield return StartMoonGame();
            IProgressionService progression = Resolve<IProgressionService>();
            IRunStats stats = ResolveGame<IRunStats>();
            Player player = PrepareMoonPlayer();
            int xpBefore = progression.Xp;
            player.Capacity = 0.5f;
            yield return new WaitForSeconds(0.6f);

            player.Defeat();
            yield return WaitForDefeatView(3f);
            int afterFirst = progression.Xp;
            player.ContinueRpc();
            player.Capacity = 1.2f;
            yield return new WaitForSeconds(0.8f);
            SetMoonField(player, "_invincibilityTimeRemaining", 0f);
            player.Defeat();
            yield return WaitForDefeatView(3f);

            Assert.That(afterFirst, Is.GreaterThan(xpBefore));
            Assert.That(progression.Xp, Is.GreaterThan(afterFirst), "A longer run pays the extra experience.");
            Assert.That(progression.Xp - xpBefore, Is.EqualTo(XpRules.RunXp(stats.Current)), "No double counting.");
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator Progress_PlayAgainStartsAFreshRun()
        {
            yield return StartMoonGame();
            IProgressionService progression = Resolve<IProgressionService>();
            IRunStats stats = ResolveGame<IRunStats>();
            Player player = PrepareMoonPlayer();
            player.Capacity = 0.5f;
            yield return new WaitForSeconds(0.6f);
            player.Defeat();
            yield return WaitForDefeatView(3f);
            long firstRun = stats.Current.RunId;
            int afterFirst = progression.Xp;

            Click(FindButton("play-again"));
            yield return null;

            Assert.That(stats.Current.RunId, Is.Not.EqualTo(firstRun));
            Assert.That(stats.Current.Kills, Is.Zero);
            Assert.That(stats.Current.DurationSeconds, Is.LessThan(0.5f));

            player = FindLocalPlayer();
            SetMoonField(player, "_invincibilityTimeRemaining", 0f);
            player.Capacity = 0.5f;
            yield return new WaitForSeconds(0.6f);
            player.Defeat();
            yield return WaitForDefeatView(3f);

            Assert.That(progression.Xp - afterFirst, Is.EqualTo(XpRules.RunXp(stats.Current)));
        }

		[UnityTest, Timeout(60000)]
		public IEnumerator DefeatPanel_ReenableBindsPlayAgainOnceAndAnimatesRank()
		{
			yield return StartMoonGame();

			SessionHudView view = Object.FindAnyObjectByType<SessionHudView>();
			view.enabled = false;
			view.enabled = true;
			Assert.That(view.IsDefeatVisible, Is.False);

			view.ShowDefeat("Defeat", "Run finished");
			view.ShowRunResult("Details", "Rank", 0.2f, 0.6f, true, "Reward");
			VisualElement rankFill = view.GetComponent<UIDocument>().rootVisualElement.Q("rank-fill");
			Assert.That(rankFill.style.width.value.value, Is.EqualTo(20f).Within(0.01f));

			yield return new WaitForSecondsRealtime(1.4f);

			Assert.That(rankFill.style.width.value.value, Is.EqualTo(60f).Within(0.01f));
			int requests = 0;
			void CountRequest() => requests++;

			view.PlayAgainRequested += CountRequest;
			try
			{
				Click(FindButton("play-again"));
				Assert.That(requests, Is.EqualTo(1));
			}
			finally
			{
				view.PlayAgainRequested -= CountRequest;
				view.HideDefeat();
			}
		}

		[UnityTest, Timeout(60000)]
		public IEnumerator Progress_DoubleDustIgnoresAnAdFromThePreviousDefeat()
		{
			yield return StartMoonGame();

			Player player = PrepareMoonPlayer();
			IProgressionService progression = Resolve<IProgressionService>();
			DeferredRewardedAd ads = new();
			using RunResultService results = new(
				Resolve<IPlayerProfileService>(),
				new FixedRunReward(),
				ResolveGame<ILocalPlayerProvider>(),
				progression,
				ads,
				Resolve<IAnalyticsService>()
			);
			results.Start();

			player.Defeat();
			results.DoubleDust();
			Action<bool> previousAd = ads.Completion;
			Assert.That(previousAd, Is.Not.Null);

			results.PlayAgain();
			yield return null;

			results.Tick();

			SetMoonField(player, "_invincibilityTimeRemaining", 0f);
			player.Defeat();
			results.DoubleDust();
			Action<bool> currentAd = ads.Completion;
			int dustBefore = progression.Dust;

			Assert.That(currentAd, Is.Not.Null.And.Not.SameAs(previousAd));
			previousAd(true);
			Assert.That(progression.Dust, Is.EqualTo(dustBefore));

			currentAd(true);
			Assert.That(progression.Dust, Is.EqualTo(dustBefore + FixedRunReward.Dust));
		}

		private sealed class DeferredRewardedAd : IRewardedAdsService
		{
			public bool CanShowAd => true;

			public Action<bool> Completion { get; private set; }

			public void Initialize() { }

			public void LoadAd() { }

			public void Show(Action<bool> onCompleted) => Completion = onCompleted;
		}

		private sealed class FixedRunReward : IRunCompletionService
		{
			public const int Dust = 10;

			public RunReward Complete(RunSummary summary, int killerTier) => new(0, Dust, 0, 0, 1, 1, 0);
		}

        [UnityTest, Timeout(60000)]
        public IEnumerator Progress_TrackerCountsKillsPerksAndTier()
        {
            yield return StartMoonGame();
            IRunStats stats = ResolveGame<IRunStats>();
            Player player = PrepareMoonPlayer();
            player.Capacity = 0.1f;

            player.Capacity = 0.9f;
            yield return null;

            Assert.That(stats.Current.PeakTier, Is.GreaterThanOrEqualTo(3));
            Assert.That(stats.Current.PeakScore, Is.GreaterThanOrEqualTo(90));
            GrantPerk(player, PerkId.Predator);
            yield return WaitUntil(() => stats.Current.PerksPicked >= 1, 2f);
            Assert.That(stats.Current.PerksPicked, Is.EqualTo(1));
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator Progress_MenuHidesRankAndShowsVersionAndMissions()
        {
            yield return OpenMenu();
            IProgressionService progression = Resolve<IProgressionService>();
            yield return null;

			Assert.That(FindLabel("rank-dust"), Is.Null);
			Assert.That(FindLabel("version-text").text, Is.EqualTo("v" + UnityEngine.Application.version));
            Assert.That(progression.Missions.Count, Is.EqualTo(MissionRules.DailyCount));
            VisualElement overlay = FindElement("missions-overlay");
            Assert.That(overlay.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));

            Click(FindButton("missions-button"));
            yield return null;

            Assert.That(overlay.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(FindLabel("missions-title").text, Is.Not.Empty);
            for (int index = 0; index < MissionRules.DailyCount; index++)
            {
                Assert.That(FindLabel($"mission-name-{index}").text, Is.Not.Empty);
                Assert.That(FindLabel($"mission-progress-{index}").text, Does.Contain("/"));
            }

            Click(FindButton("missions-close"));
            yield return null;

            Assert.That(overlay.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
        }

		[UnityTest, Timeout(60000)]
		public IEnumerator Progress_BrowsingThenBuyingALockedSkinSpendsDustOnce()
		{
			yield return OpenMenu();

			PlanetSkinCatalog catalog = Resolve<PlanetSkinCatalog>();
			SaveStore saves = new(new SkinPurchaseStorage(), new UnityJsonSaveSerializer());
			PlayerProfileService profile = new(catalog, saves);
			ProgressionService progression = new(saves, Resolve<IAnalyticsService>());
			Awaitable.Awaiter setup = InitializeSkinPurchaseProfileAsync(saves, profile, progression).GetAwaiter();
			while (!setup.IsCompleted)
			{
				yield return null;
			}

			setup.GetResult();

			_restoreMenuAfterSkinPurchase = true;
			// Override only the menu scope so the real shop uses this test's profile and wallet.
			using (LifetimeScope.Enqueue(builder =>
			{
				builder.RegisterInstance<IPlayerProfileService>(profile);
				builder.RegisterInstance<IProgressionService>(progression);
			}))
			{
				yield return SceneManager.LoadSceneAsync(SceneNames.Menu);
				yield return WaitUntil(() => !string.IsNullOrEmpty(FindLabel("skin-name")?.text), 3f);
			}

			MenuLifetimeScope menu = Object.FindAnyObjectByType<MenuLifetimeScope>();
			Assert.That(menu.Container.Resolve<IPlayerProfileService>(), Is.SameAs(profile));
			Assert.That(menu.Container.Resolve<IProgressionService>(), Is.SameAs(progression));
			Assert.That(FindLabel("skin-name").text, Is.Not.Empty, "The shop presenter must initialize before browsing.");

			int selectedBefore = profile.SelectedSkin;
			int steps = 1;
			while (steps < catalog.Count && profile.IsSkinUnlocked((selectedBefore + steps) % catalog.Count))
			{
				steps++;
			}

			Assert.That(steps, Is.LessThan(catalog.Count), "The test profile needs a locked skin.");
			int locked = (selectedBefore + steps) % catalog.Count;
			progression.AddDust(DustRules.SkinPrice);
			int dustBefore = progression.Dust;

			Click(FindButton("profile-button"));
			for (int step = 0; step < steps; step++)
			{
				Click(FindButton("skin-next"));
			}

			Assert.That(profile.IsSkinUnlocked(locked), Is.False);
			Assert.That(profile.SelectedSkin, Is.EqualTo(selectedBefore));
			Assert.That(progression.Dust, Is.EqualTo(dustBefore));

			Button buy = FindButton("skin-select");
			Assert.That(buy.enabledInHierarchy, Is.True);
			Click(buy);
			yield return null;

			Assert.That(profile.IsSkinUnlocked(locked), Is.True);
			Assert.That(profile.SelectedSkin, Is.EqualTo(locked));
			Assert.That(progression.Dust, Is.EqualTo(dustBefore - DustRules.SkinPrice));
			Assert.That(buy.enabledInHierarchy, Is.False);
		}

		private static async Awaitable InitializeSkinPurchaseProfileAsync(
			SaveStore saves, PlayerProfileService profile, ProgressionService progression)
		{
			// Seed the profile slot to bypass migration from the user's legacy PlayerPrefs.
			PlayerProfileService.ProfileData data = new()
			{
				Version = 1,
				Nickname = "Skin Tester",
				SelectedSkin = string.Empty,
				UnlockedSkins = Array.Empty<string>()
			};
			await saves.SaveAsync("player-profile", data);
			await profile.InitializeAsync();
			await progression.InitializeAsync();
		}

		private sealed class SkinPurchaseStorage : ISaveStorage
		{
			private readonly Dictionary<string, string> _slots = new();

			public async Awaitable<bool> ExistsAsync(string slotId, CancellationToken cancellationToken = default)
			{
				await Awaitable.MainThreadAsync();
				cancellationToken.ThrowIfCancellationRequested();

				return _slots.ContainsKey(slotId);
			}

			public async Awaitable<string> ReadAsync(string slotId, CancellationToken cancellationToken = default)
			{
				await Awaitable.MainThreadAsync();
				cancellationToken.ThrowIfCancellationRequested();

				return _slots.TryGetValue(slotId, out string payload) ? payload : throw new FileNotFoundException(slotId);
			}

			public async Awaitable WriteAsync(string slotId, string payload, CancellationToken cancellationToken = default)
			{
				await Awaitable.MainThreadAsync();
				cancellationToken.ThrowIfCancellationRequested();
				_slots[slotId] = payload;
			}

			public async Awaitable DeleteAsync(string slotId, CancellationToken cancellationToken = default)
			{
				await Awaitable.MainThreadAsync();
				cancellationToken.ThrowIfCancellationRequested();
				_slots.Remove(slotId);
			}
		}

        private static T ResolveGame<T>() => Object.FindAnyObjectByType<GameLifetimeScope>().Container.Resolve<T>();

        private static Label FindLabel(string elementName)
        {
            foreach (UIDocument document in Object.FindObjectsByType<UIDocument>(FindObjectsInactive.Exclude))
            {
                Label label = document.rootVisualElement?.Q<Label>(elementName);
                if (label != null)
                {
                    return label;
                }
            }

            return null;
        }

        private static VisualElement FindElement(string elementName)
        {
            foreach (UIDocument document in Object.FindObjectsByType<UIDocument>(FindObjectsInactive.Exclude))
            {
                VisualElement element = document.rootVisualElement?.Q<VisualElement>(elementName);
                if (element != null)
                {
                    return element;
                }
            }

            return null;
        }

    }
}
