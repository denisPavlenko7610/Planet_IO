using System;
using RD.Haptics;
using RD.Localization;
using UnityEngine;
using VContainer.Unity;

namespace PlanetIO.UI.Hud
{
	public sealed class PlayerHudPresenter : IStartable, ITickable, IDisposable
	{
		private const float PickPitch = 1.4f;
		private const float PickVolume = 0.8f;

		private readonly IPerkView _view;
		private readonly IScoreView _score;
		private readonly ILocalPlayerProvider _localPlayerProvider;
		private readonly ILocalizationService _localization;
		private readonly ISfxPlayer _sfxPlayer;
		private Player _localPlayer;
		private PlayerDirectionArrow _arrow;
		private PlayerMovement _movement;
		private float _refreshStatsAt;
		private float _offerEndTime;
		private float _offerDuration;
		private bool _offerVisible;

		public PlayerHudPresenter(
			IPerkView view,
			IScoreView score,
			ILocalPlayerProvider localPlayerProvider,
			ILocalizationService localization,
			ISfxPlayer sfxPlayer)
		{
			_view = view ?? throw new ArgumentNullException(nameof(view));
			_score = score ?? throw new ArgumentNullException(nameof(score));
			_localPlayerProvider = localPlayerProvider ?? throw new ArgumentNullException(nameof(localPlayerProvider));
			_localization = localization ?? throw new ArgumentNullException(nameof(localization));
			_sfxPlayer = sfxPlayer ?? throw new ArgumentNullException(nameof(sfxPlayer));
		}

		public void Start()
		{
			_view.PerkChosen += OnPerkChosen;
			_localization.LocaleChanged += OnLocaleChanged;
			_localPlayerProvider.LocalPlayerChanged += BindPlayer;
			BindPlayer(_localPlayerProvider.LocalPlayer);
		}

		public void Dispose()
		{
			_view.PerkChosen -= OnPerkChosen;
			_localization.LocaleChanged -= OnLocaleChanged;
			_localPlayerProvider.LocalPlayerChanged -= BindPlayer;
			BindPlayer(null);
		}

		public void Tick()
		{
			RefreshPlanetStats();
			if (!_offerVisible)
			{
				return;
			}

			float remaining = _offerEndTime - Time.time;
			_view.SetPerkTimer(_offerDuration > 0f ? remaining / _offerDuration : 0f);
		}

		private void RefreshPlanetStats()
		{
			if (!_view.PlanetStatsOpen)
			{
				_refreshStatsAt = 0f;

				return;
			}

			if (_localPlayer == null || _movement == null || Time.unscaledTime < _refreshStatsAt)
			{
				return;
			}

			_refreshStatsAt = Time.unscaledTime + 0.2f;
			int ready = 0;
			byte moonMask = _localPlayer.MoonMask;
			for (int slot = 0; slot < _localPlayer.MoonSlots; slot++)
			{
				ready += (moonMask >> slot) & 1;
			}

			_view.ShowPlanetStats(new PlanetStats(_localPlayer.Capacity, _localPlayer.MaximumMass,
				_movement.EffectiveSpeed(false), _movement.EffectiveSpeed(true), _localPlayer.MagnetReach,
				ready, _localPlayer.MoonSlots, _localPlayer.NextPerkTier, _localPlayer.PendingPerkChoices));
		}

		private void BindPlayer(Player player)
		{
			if (_localPlayer != null)
			{
				_localPlayer.CapacityChanged -= UpdateScore;
				_localPlayer.TierChanged -= OnTierChanged;
				_localPlayer.PerkOfferShown -= OnOfferShown;
				_localPlayer.PerkOfferClosed -= HideOffer;
				_localPlayer.Defeated -= HideOffer;
				_localPlayer.PerksChanged -= OnPerksChanged;
			}

			if (_arrow != null)
			{
				_arrow.Hide();
			}

			_arrow = null;
			_movement = null;
			HideOffer();
			_localPlayer = player;
			if (_localPlayer == null)
			{
				_score.ShowScore(0);
				_score.ShowTier(TierRules.MinTier, 0f);
				_view.SetActivePerks(Array.Empty<ActivePerk>());

				return;
			}

			_localPlayer.CapacityChanged += UpdateScore;
			_localPlayer.TierChanged += OnTierChanged;
			UpdateScore(_localPlayer.Capacity);

			_arrow = player.GetComponentInChildren<PlayerDirectionArrow>();
			player.TryGetComponent(out _movement);
			if (_arrow != null && _movement != null)
			{
				_arrow.Bind(_movement);
				_arrow.Show();
			}

			_localPlayer.PerkOfferShown += OnOfferShown;
			_localPlayer.PerkOfferClosed += HideOffer;
			_localPlayer.Defeated += HideOffer;
			_localPlayer.PerksChanged += OnPerksChanged;
			OnPerksChanged(_localPlayer.PerkMask);
		}

		private void UpdateScore(float capacity)
		{
			_score.ShowScore(Constants.CapacityToScore(capacity));
			ShowTier(capacity);
		}

		private void OnTierChanged(int _)
		{
			if (_localPlayer != null)
			{
				ShowTier(_localPlayer.Capacity);
			}
		}

		private void ShowTier(float capacity)
		{
			int tier = _localPlayer.Tier;
			_score.ShowTier(tier, TierRules.Progress(capacity, tier));
		}

		private void OnLocaleChanged(LocaleChanged _)
		{
			_refreshStatsAt = 0f;
			OnPerksChanged(_localPlayer != null ? _localPlayer.PerkMask : (ushort)0);
		}

		private void OnPerksChanged(ushort mask)
		{
			ActivePerk[] perks = new ActivePerk[PerkRules.OwnedCount(mask)];
			int count = 0;
			for (int index = 0; index < PerkRules.Count; index++)
			{
				PerkId id = (PerkId)index;
				if (!PerkRules.Has(mask, id))
				{
					continue;
				}

				perks[count++] = new ActivePerk(id, _localization.Get(LocalizationKeys.PerkName(id)),
					_localization.Get(LocalizationKeys.PerkDescription(id)));
			}

			_view.SetActivePerks(perks);
		}

		private void OnOfferShown(PerkId[] perks, float seconds)
		{
			PerkOfferCard[] cards = new PerkOfferCard[perks.Length];
			for (int index = 0; index < perks.Length; index++)
			{
				PerkId id = perks[index];
				string description = _localization.Get(LocalizationKeys.PerkDescription(id));
				if (index == 0)
				{
					description += "\n" + _localization.Get(LocalizationKeys.PerkAutoPick);
				}

				cards[index] = new PerkOfferCard(id, _localization.Get(LocalizationKeys.PerkName(id)), description);
			}

			_offerDuration = seconds;
			_offerEndTime = Time.time + seconds;
			_offerVisible = true;
			_view.ShowPerkOffer(_localization.Get(LocalizationKeys.PerkTitle), cards);
		}

		private void OnPerkChosen(int index)
		{
			if (!_offerVisible || _localPlayer == null)
			{
				return;
			}

			_localPlayer.ChoosePerk(index);
			_sfxPlayer.Play(SfxId.Kill, PickPitch, PickVolume);
			Haptics.Play(HapticPreset.Success);
			HideOffer();
		}

		private void HideOffer()
		{
			if (!_offerVisible)
			{
				return;
			}

			_offerVisible = false;
			_view.HidePerkOffer();
		}
	}
}
