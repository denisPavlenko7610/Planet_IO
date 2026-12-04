using System.Collections.Generic;
using UnityEngine.UIElements;

namespace PlanetIO.UI.Hud
{
	public sealed partial class SessionHudView
	{
		private Button _planetButton;
		private Button _leadersButton;
		private VisualElement _leadersDrawer;
		private VisualElement _planetDrawer;
		private VisualElement _planetPerks;
		private Label _planetNoPerks;
		private Label _planetMass;
		private Label _planetSpeed;
		private Label _planetBoost;
		private Label _planetMagnet;
		private Label _planetMoons;
		private Label _moonRole;
		private Label _planetNextPick;

		public bool PlanetStatsOpen { get; private set; }

		private void EnablePlanetDrawer()
		{
			_planetButton = _root.Q<Button>("planet-tab");
			_leadersButton = _root.Q<Button>("leaders-tab");
			_leadersDrawer = _root.Q("leaderboard-panel");
			ScrollView stats = _root.Q<ScrollView>("planet-drawer");
			_planetDrawer = stats;
			Scroller scrollbar = stats.verticalScroller;
			scrollbar.AddToClassList("planet-scrollbar");
			scrollbar.lowButton.SetDisplayed(false);
			scrollbar.highButton.SetDisplayed(false);
			_planetPerks = _root.Q("planet-perks");
			_planetNoPerks = _root.Q<Label>("planet-no-perks");
			_planetMass = _root.Q<Label>("planet-mass-value");
			_planetSpeed = _root.Q<Label>("planet-speed-value");
			_planetBoost = _root.Q<Label>("planet-boost-value");
			_planetMagnet = _root.Q<Label>("planet-magnet-value");
			_planetMoons = _root.Q<Label>("planet-moons-value");
			_moonRole = _root.Q<Label>("planet-moon-role");
			_planetNextPick = _root.Q<Label>("planet-next-pick");
			_labels.Bind(_planetButton, LocalizationKeys.HudPlanet);
			_labels.Bind(_leadersButton, LocalizationKeys.HudLeaders);
			_labels.Bind(_root.Q<Label>("planet-mass-label"), LocalizationKeys.HudPlanetMass);
			_labels.Bind(_root.Q<Label>("planet-speed-label"), LocalizationKeys.HudPlanetSpeed);
			_labels.Bind(_root.Q<Label>("planet-boost-label"), LocalizationKeys.HudPlanetBoost);
			_labels.Bind(_root.Q<Label>("planet-magnet-label"), LocalizationKeys.HudPlanetMagnet);
			_labels.Bind(_root.Q<Label>("planet-moons-label"), LocalizationKeys.HudPlanetMoons);
			_labels.Bind(_moonRole, LocalizationKeys.HudMoonRole);
			_labels.Bind(_planetNoPerks, LocalizationKeys.HudPlanetNoPerks);
			_planetButton.clicked += TogglePlanetDrawer;
			_leadersButton.clicked += ToggleLeadersDrawer;
			SetPlanetDrawer(false, true);
		}

		private void DisablePlanetDrawer()
		{
			_planetButton.clicked -= TogglePlanetDrawer;
			_leadersButton.clicked -= ToggleLeadersDrawer;
		}

		private void TogglePlanetDrawer() => SetPlanetDrawer(!PlanetStatsOpen, false);

		private void ToggleLeadersDrawer() =>
			SetPlanetDrawer(false, _leadersDrawer.style.display.value == DisplayStyle.None);

		private void SetPlanetDrawer(bool planet, bool leaders)
		{
			PlanetStatsOpen = planet;
			_planetDrawer.SetDisplayed(planet);
			_leadersDrawer.SetDisplayed(leaders);
			_planetButton.EnableInClassList("hud-tab--active", planet);
			_leadersButton.EnableInClassList("hud-tab--active", leaders);
		}

		public void ShowPlanetStats(PlanetStats stats)
		{
			_planetMass.text = $"{stats.Mass:0.00} / {stats.Cap:0.##}";
			_planetSpeed.text = $"{stats.Speed:0.00}";
			_planetBoost.text = $"{stats.BoostSpeed:0.00}";
			_planetMagnet.text = $"{stats.MagnetReach:0.00}";
			_planetMoons.text = $"{stats.ReadyMoons} / {stats.MoonSlots}";
			_moonRole.SetDisplayed(stats.MoonSlots > 0);
			if (stats.PendingChoices > 0)
			{
				_planetNextPick.text = _localization.Get(LocalizationKeys.HudPlanetChoices, stats.PendingChoices);
			}
			else if (stats.NextPerkTier <= TierRules.MaxTier)
			{
				_planetNextPick.text = _localization.Get(LocalizationKeys.HudPlanetNext,
					TierRules.LowerBound(stats.NextPerkTier));
			}
			else
			{
				_planetNextPick.text = _localization.Get(LocalizationKeys.HudPlanetComplete);
			}
		}

		private void SetPlanetPerkDetails(IReadOnlyList<ActivePerk> perks)
		{
			if (_planetPerks == null)
			{
				return;
			}

			_planetPerks.Clear();
			_planetNoPerks.SetDisplayed(perks.Count == 0);
			foreach (ActivePerk perk in perks)
			{
				VisualElement row = new();
				row.AddToClassList("planet-perk");
				Label title = new(perk.Name);
				title.AddToClassList("planet-perk-name");
				Label detail = new(perk.Description);
				detail.AddToClassList("planet-perk-detail");
				row.Add(title);
				row.Add(detail);
				_planetPerks.Add(row);
			}
		}
	}
}
