using System;
using System.Collections.Generic;
using RD.Localization;
using UnityEngine;
using UnityEngine.UIElements;
using VContainer;

namespace PlanetIO.UI.Hud
{
    public enum PingQuality
    {
        Hidden,
        Good,
        Fair,
        Poor
    }

    public interface ISessionHudView
    {
        event Action LeaveRequested;
        event Action PlayAgainRequested;
        event Action ContinueRequested;
        event Action SettingsRequested;

        void ShowSessionText(string text);
        void ShowLeaderboardText(string text);
        void ShowDefeat(string title, string body);
        void HideDefeat();
        void SetButtonLabels(string leave, string playAgain, string watchAd);
        void SetLeaveButtonInteractable(bool interactable);
        void SetContinueVisible(bool visible);
        void ShowKillFeed(string message);
        void ShowScorePopup(Vector2 screenPosition, int score);
        void ShowHint(string message);
        void SetBorderWarning(float strength);
        void SetPing(int milliseconds, PingQuality quality);
        void SetControlsSwapped(bool swapped);
        void SetFixedJoystick(bool fixedJoystick);
    }

    public interface IRunResultView
    {
        event Action DoubleDustRequested;

        void ShowRunResult(
            string details,
            string rankText,
            float fromProgress,
            float toProgress,
            bool rankedUp,
            string rewardText);

        void SetRewardText(string rewardText);
        void SetDoubleDust(bool visible, string label);
    }

    public interface IWorldHudView
    {
        void ShowEventBanner(string text);
    }

	public readonly record struct PerkOfferCard(PerkId Id, string Name, string Description);

	public readonly record struct ActivePerk(PerkId Id, string Name, string Description = null);

	public readonly record struct PlanetStats(float Mass, float Cap, float Speed, float BoostSpeed,
		float MagnetReach, int ReadyMoons, int MoonSlots, int NextPerkTier, int PendingChoices);

    public interface IPerkView
    {
        event Action<int> PerkChosen;

		void ShowPerkOffer(string title, IReadOnlyList<PerkOfferCard> cards);
		bool PlanetStatsOpen { get; }
		void ShowPlanetStats(PlanetStats stats);
        void SetPerkTimer(float fraction);
        void HidePerkOffer();
		void SetActivePerks(IReadOnlyList<ActivePerk> perks);
    }

    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(UIDocument))]
    public sealed partial class SessionHudView : MonoBehaviour, ISessionHudView, IPerkView, IRunResultView, IWorldHudView
    {
        private const float EventBannerSeconds = 5f;

        private const float KillFeedFadeSeconds = 3f;
        private const float ScorePopupSeconds = 0.9f;
        private const float ScorePopupRiseSpeed = 80f;
        private const float HintFadeSeconds = 4f;
        private const string ControlsSwappedClass = "controls-swapped";

        private ILocalizationService _localization;
        private LocalizedLabels _labels;
        private VisualElement _root;
        private VisualElement _borderWarning;
        private Label _sessionText;
        private Label _leaderboardText;
        private Label _killFeedText;
        private Label _scorePopupText;
        private Label _hintText;
        private Label _pingText;
        private Button _leaveButton;
        private Button _settingsButton;
        private Label _eventBannerText;
        private float _eventBannerRemaining;
        private float _killFeedTimeRemaining;
        private float _scorePopupTimeRemaining;
        private float _hintTimeRemaining;
        private Vector2 _scorePopupOrigin;

        public event Action LeaveRequested;
        public event Action SettingsRequested;

        [Inject]
        public void Construct(ILocalizationService localization)
        {
            _localization = localization;
        }

        private void OnEnable()
        {
            _root = GetComponent<UIDocument>().rootVisualElement;
			EnableTutorial();
            _borderWarning = _root.Q<VisualElement>("border-warning");
            _sessionText = _root.Q<Label>("session-text");
            _leaderboardText = _root.Q<Label>("leaderboard-text");
            _killFeedText = _root.Q<Label>("kill-feed");
            _scorePopupText = _root.Q<Label>("score-popup");
            _damagePopup = _root.Q<Label>("damage-popup");
            _borderStrength = 0f;
            ClearDamage();
            _hintText = _root.Q<Label>("hint-text");
            _pingText = _root.Q<Label>("ping-text");
            _pingText.style.display = DisplayStyle.None;
            _leaveButton = _root.Q<Button>("leave-button");
            _settingsButton = _root.Q<Button>("settings-button");

            _eventBannerText = _root.Q<Label>("event-banner");
            _eventBannerText.style.opacity = 0f;
            _eventBannerRemaining = 0f;

			EnableDefeatPanel();
			EnablePerkPanel();
            _killFeedText.style.opacity = 0f;
            _scorePopupText.style.opacity = 0f;
            _hintText.style.opacity = 0f;

            _leaveButton.clicked += OnLeaveClicked;
            _settingsButton.clicked += OnSettingsClicked;

            _labels?.Dispose();
            _labels = new LocalizedLabels(_localization);
            _labels.BindLanguageClass(_root);
            _labels.Bind(_root.Q<Label>("loading-title"), LocalizationKeys.StatusLoading);
			EnablePlanetDrawer();
        }

        private void OnDisable()
        {
			DisableTutorial();
            ClearDamage();
            _leaveButton.clicked -= OnLeaveClicked;
            _settingsButton.clicked -= OnSettingsClicked;
			DisableDefeatPanel();
			DisablePerkPanel();
			DisablePlanetDrawer();

            _labels?.Dispose();
            _labels = null;
        }

		private void Update()
		{
			float deltaTime = Time.unscaledDeltaTime;
			UpdateRankAnimation(deltaTime);
			UpdateDamage(deltaTime);

			UpdateFade(_eventBannerText, ref _eventBannerRemaining, deltaTime, EventBannerSeconds * 0.4f);
			UpdateFade(_killFeedText, ref _killFeedTimeRemaining, deltaTime, KillFeedFadeSeconds);

			if (_scorePopupTimeRemaining > 0f)
			{
				_scorePopupTimeRemaining -= deltaTime;
				_scorePopupOrigin.y -= ScorePopupRiseSpeed * deltaTime;
				_scorePopupText.style.top = _scorePopupOrigin.y;
				_scorePopupText.style.opacity = Mathf.Clamp01(_scorePopupTimeRemaining / ScorePopupSeconds);
			}

			UpdateFade(_hintText, ref _hintTimeRemaining, deltaTime, HintFadeSeconds * 0.4f);
		}

		private static void UpdateFade(Label label, ref float remaining, float deltaTime, float fadeSeconds)
		{
			if (remaining > 0f)
			{
				remaining -= deltaTime;
				label.style.opacity = Mathf.Clamp01(remaining / fadeSeconds);
			}
		}

        public void ShowSessionText(string text)
        {
            _sessionText.text = text;
        }

        public void ShowLeaderboardText(string text)
        {
            _leaderboardText.text = text;
        }

        public void ShowKillFeed(string message)
        {
            _killFeedText.text = message;
            _killFeedText.style.opacity = 1f;
            _killFeedTimeRemaining = KillFeedFadeSeconds;
        }

        public void ShowScorePopup(Vector2 screenPosition, int score)
        {
            IPanel panel = _root.panel;
            if (panel != null)
            {
                _scorePopupOrigin = RuntimePanelUtils.ScreenToPanel(
                    panel, new Vector2(screenPosition.x, Screen.height - screenPosition.y));
                _scorePopupText.style.left = _scorePopupOrigin.x;
                _scorePopupText.style.top = _scorePopupOrigin.y;
            }

            _scorePopupText.text = $"+{score:N0}";
            _scorePopupText.style.opacity = 1f;
            _scorePopupTimeRemaining = ScorePopupSeconds;
        }

        public void ShowHint(string message)
        {
            _hintText.text = message;
            _hintText.style.opacity = 1f;
            _hintTimeRemaining = HintFadeSeconds;
        }

        public void SetBorderWarning(float strength)
        {
            _borderStrength = Mathf.Clamp01(strength);
            ApplyWarning();
        }

        public void SetControlsSwapped(bool swapped)
        {
            _root.EnableInClassList(ControlsSwappedClass, swapped);
        }

        public void SetFixedJoystick(bool fixedJoystick)
        {
            GetComponent<OnScreenStickView>().SetFixedJoystick(fixedJoystick);
        }

        public void SetPing(int milliseconds, PingQuality quality)
        {
            bool visible = quality != PingQuality.Hidden;
            _pingText.SetDisplayed(visible);
            _pingText.EnableInClassList("ping-good", quality == PingQuality.Good);
            _pingText.EnableInClassList("ping-fair", quality == PingQuality.Fair);
            _pingText.EnableInClassList("ping-poor", quality == PingQuality.Poor);
            if (visible)
            {
                _pingText.text = $"{milliseconds} ms";
            }
        }

        public void ShowEventBanner(string text)
        {
            _eventBannerText.text = text;
            _eventBannerText.style.opacity = 1f;
            _eventBannerRemaining = EventBannerSeconds;
        }

        private void OnLeaveClicked() => LeaveRequested?.Invoke();

        private void OnSettingsClicked() => SettingsRequested?.Invoke();
    }
}