using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace PlanetIO.UI.Hud
{
	public sealed partial class SessionHudView
	{
		private const float RankAnimationSeconds = 1.2f;

		private VisualElement _defeatPanel;
		private Label _defeatTitleText;
		private Label _defeatBodyText;
		private Button _defeatLeaveButton;
		private Button _playAgainButton;
		private Button _continueButton;
		private Button _doubleDustButton;
		private Label _resultDetails;
		private Label _rankText;
		private Label _rewardText;
		private VisualElement _rankFill;
		private float _rankFrom;
		private float _rankTo;
		private float _rankAnimationTime;
		private bool _rankUp;
		private bool _rankAnimating;
		private bool _defeatVisible;

		public event Action PlayAgainRequested;
		public event Action ContinueRequested;
		public event Action DoubleDustRequested;

		public bool IsDefeatVisible => _defeatVisible;

		private void EnableDefeatPanel()
		{
			_defeatPanel = _root.Q<VisualElement>("defeat-panel");
			_defeatTitleText = _root.Q<Label>("defeat-title");
			_defeatBodyText = _root.Q<Label>("defeat-body");
			_defeatLeaveButton = _root.Q<Button>("defeat-leave");
			_playAgainButton = _root.Q<Button>("play-again");
			_continueButton = _root.Q<Button>("continue-button");
			_doubleDustButton = _root.Q<Button>("double-dust");
			_resultDetails = _root.Q<Label>("result-details");
			_rankText = _root.Q<Label>("rank-text");
			_rewardText = _root.Q<Label>("reward-text");
			_rankFill = _root.Q<VisualElement>("rank-fill");

			_defeatLeaveButton.clicked += OnLeaveClicked;
			_playAgainButton.clicked += OnPlayAgainClicked;
			_continueButton.clicked += OnContinueClicked;
			_doubleDustButton.clicked += OnDoubleDustClicked;

			_rankAnimating = false;
			HideDefeat();
		}

		private void DisableDefeatPanel()
		{
			_defeatLeaveButton.clicked -= OnLeaveClicked;
			_playAgainButton.clicked -= OnPlayAgainClicked;
			_continueButton.clicked -= OnContinueClicked;
			_doubleDustButton.clicked -= OnDoubleDustClicked;
		}

		public void ShowDefeat(string title, string body)
		{
			ClearDamage();
			_defeatTitleText.text = title;
			_defeatBodyText.text = body;
			_playAgainButton.SetEnabled(true);
			_defeatPanel.style.display = DisplayStyle.Flex;
			_defeatVisible = true;
		}

		public void HideDefeat()
		{
			_defeatPanel.style.display = DisplayStyle.None;
			_defeatVisible = false;
		}

		public void SetButtonLabels(string leave, string playAgain, string watchAd)
		{
			_defeatLeaveButton.text = leave;
			_playAgainButton.text = playAgain;
			_continueButton.text = watchAd;
		}

		public void SetLeaveButtonInteractable(bool interactable)
		{
			_leaveButton.SetEnabled(interactable);
			_defeatLeaveButton.SetEnabled(interactable);
		}

		public void SetContinueVisible(bool visible)
		{
			_continueButton.SetDisplayed(visible);
		}

		public void ShowRunResult(
			string details,
			string rankText,
			float fromProgress,
			float toProgress,
			bool rankedUp,
			string rewardText)
		{
			_resultDetails.text = details;
			_rankText.text = rankText;
			_rewardText.text = rewardText;
			_rankFrom = Mathf.Clamp01(fromProgress);
			_rankTo = Mathf.Clamp01(toProgress);
			_rankUp = rankedUp;
			_rankAnimationTime = 0f;
			_rankAnimating = true;
			SetRankFill(_rankFrom);
		}

		public void SetRewardText(string rewardText)
		{
			_rewardText.text = rewardText;
		}

		public void SetDoubleDust(bool visible, string label)
		{
			_doubleDustButton.text = label;
			_doubleDustButton.SetDisplayed(visible);
		}

		private void UpdateRankAnimation(float deltaTime)
		{
			if (!_rankAnimating)
			{
				return;
			}

			_rankAnimationTime += deltaTime;
			float t = Mathf.Clamp01(_rankAnimationTime / RankAnimationSeconds);
			float value;

			if (_rankUp)
			{
				value = t < 0.5f
					? Mathf.Lerp(_rankFrom, 1f, t / 0.5f)
					: Mathf.Lerp(0f, _rankTo, (t - 0.5f) / 0.5f);
			}
			else
			{
				value = Mathf.Lerp(_rankFrom, _rankTo, t);
			}

			SetRankFill(value);

			if (t >= 1f)
			{
				_rankAnimating = false;
			}
		}

		private void SetRankFill(float progress)
		{
			_rankFill.style.width = Length.Percent(Mathf.Clamp01(progress) * 100f);
		}

		private void OnPlayAgainClicked() => PlayAgainRequested?.Invoke();

		private void OnContinueClicked() => ContinueRequested?.Invoke();

		private void OnDoubleDustClicked() => DoubleDustRequested?.Invoke();
	}
}
