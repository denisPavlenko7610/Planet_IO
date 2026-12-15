using System;
using UnityEngine.UIElements;

namespace PlanetIO.UI.Hud
{
	public sealed partial class SessionHudView
	{
		private VisualElement _tutorialOverlay;
		private Label _tutorialDescription;
		private Button _tutorialContinue;
		private Button _tutorialSkip;
		private Button _desktopControlsDismiss;

		public event Action TutorialContinued;
		public event Action TutorialSkipped;
		public event Action DesktopControlsDismissed;

		public bool IsShowingDefeat => _defeatVisible;

		public bool CanShowTutorial => !_defeatVisible && _root?.panel != null;

		public void SetDesktopControlsVisible(bool visible) =>
			_root.EnableInClassList("desktop-controls-visible", visible);

		private void EnableTutorial()
		{
			_tutorialOverlay = _root.Q("tutorial-overlay");
			_tutorialDescription = _root.Q<Label>("tutorial-description");
			_tutorialContinue = _root.Q<Button>("tutorial-continue");
			_tutorialSkip = _root.Q<Button>("tutorial-skip");
			_tutorialContinue.clicked += OnTutorialContinued;
			_tutorialSkip.clicked += OnTutorialSkipped;
			_desktopControlsDismiss = _root.Q<Button>("desktop-controls-dismiss");
			_desktopControlsDismiss.clicked += OnDesktopControlsDismissed;
			_labels.Bind(_root.Q<Label>("desktop-controls-title"), LocalizationKeys.HudControls);
			_labels.Bind(_desktopControlsDismiss, LocalizationKeys.HudHide);
		}

		private void DisableTutorial()
		{
			_tutorialContinue.clicked -= OnTutorialContinued;
			_tutorialSkip.clicked -= OnTutorialSkipped;
			_desktopControlsDismiss.clicked -= OnDesktopControlsDismissed;
			SetDesktopControlsVisible(false);
			HideTutorial();
		}

		private void OnDesktopControlsDismissed() => DesktopControlsDismissed?.Invoke();

		private void OnTutorialContinued() => TutorialContinued?.Invoke();

		private void OnTutorialSkipped() => TutorialSkipped?.Invoke();

		public void ShowTutorial(string description, string continueLabel, string skipLabel)
		{
			_tutorialDescription.text = description;
			_tutorialContinue.text = continueLabel;
			_tutorialSkip.text = skipLabel;
			_tutorialOverlay.style.display = DisplayStyle.Flex;
			_root.AddToClassList("tutorial-visible");
			_tutorialContinue.Focus();
		}

		public void HideTutorial()
		{
			_tutorialOverlay.style.display = DisplayStyle.None;
			_root.RemoveFromClassList("tutorial-visible");
		}
	}
}
