using System;
using PlanetIO.Application;
using RD.Haptics;
using RD.Localization;
using UnityEngine;
using VContainer.Unity;

namespace PlanetIO.UI.Hud
{
	public sealed class DefeatPresenter : IStartable, IDisposable
	{
		private readonly ISessionHudView _view;
		private readonly IRunResultView _resultView;
		private readonly RunResultService _runs;
		private readonly ILocalizationService _localization;
		private readonly ISfxPlayer _sfx;
		private RunReward _reward;

		public DefeatPresenter(
			ISessionHudView view,
			IRunResultView resultView,
			RunResultService runs,
			ILocalizationService localization,
			ISfxPlayer sfx)
		{
			_view = view;
			_resultView = resultView;
			_runs = runs;
			_localization = localization;
			_sfx = sfx;
		}

		public void Start()
		{
			_view.PlayAgainRequested += _runs.PlayAgain;
			_view.ContinueRequested += _runs.Continue;
			_resultView.DoubleDustRequested += _runs.DoubleDust;
			_runs.DefeatReady += ShowResult;
			_runs.DefeatHidden += _view.HideDefeat;
			_runs.DustDoubled += ShowDoubledDust;
			if (_runs.CurrentResult is RunResultService.Result result)
			{
				ShowResult(result);
			}
		}

		public void Dispose()
		{
			_view.PlayAgainRequested -= _runs.PlayAgain;
			_view.ContinueRequested -= _runs.Continue;
			_resultView.DoubleDustRequested -= _runs.DoubleDust;
			_runs.DefeatReady -= ShowResult;
			_runs.DefeatHidden -= _view.HideDefeat;
			_runs.DustDoubled -= ShowDoubledDust;
		}

		private void ShowResult(RunResultService.Result result)
		{
			_sfx.Play(SfxId.Death);
			Haptics.Play(HapticPreset.Failure);

			string score = _localization.Get(
				LocalizationKeys.HudFinalScore, result.Score.ToString("N0"), result.BestScore.ToString("N0"));
			_view.ShowDefeat(_localization.Get(LocalizationKeys.HudYouLost), score);
			_view.SetContinueVisible(result.CanContinue);
			_view.SetLeaveButtonInteractable(true);

			RunSummary summary = result.Summary;
			int seconds = Mathf.Max(0, Mathf.RoundToInt(summary.DurationSeconds));
			string duration = $"{seconds / 60}:{seconds % 60:00}";
			string details = _localization.Get(LocalizationKeys.ResultDetails, duration, summary.Kills, summary.PeakTier);
			if (!string.IsNullOrEmpty(result.KillerName))
			{
				details += "\n" + _localization.Get(LocalizationKeys.ResultKilledBy, result.KillerName);
			}

			_reward = result.Reward;
			_resultView.ShowRunResult(
				details,
				_localization.Get(LocalizationKeys.ResultRank, _reward.RankAfter),
				XpRules.Progress(_reward.XpBefore),
				XpRules.Progress(_reward.XpAfter),
				_reward.RankedUp,
				BuildRewardText(_reward.DustGained));
			_resultView.SetDoubleDust(result.CanDoubleDust, _localization.Get(LocalizationKeys.ResultDoubleDust));
		}

		private void ShowDoubledDust(int dust)
		{
			_resultView.SetRewardText(BuildRewardText(dust));
			_resultView.SetDoubleDust(false, string.Empty);
		}

		private string BuildRewardText(int dust)
		{
			string text = _localization.Get(LocalizationKeys.ResultReward, _reward.XpGained, dust);
			return _reward.RankedUp
				? _localization.Get(LocalizationKeys.ResultRankUp) + "\n" + text
				: text;
		}
	}
}
