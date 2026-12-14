using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace PlanetIO.UI.Hud
{
	public sealed partial class SessionHudView
	{
		private sealed class PerkCard
		{
			public readonly VisualElement Container;
			public readonly Label Name;
			public readonly Label Description;
			public readonly VisualElement Icon;

			public PerkCard(VisualElement root, int index)
			{
				Container = root.Q<VisualElement>($"perk-card-{index}");
				Name = root.Q<Label>($"perk-name-{index}");
				Description = root.Q<Label>($"perk-desc-{index}");
				Icon = Container.Q<VisualElement>($"perk-icon-{index}");
			}
		}

		private const int PerkCardCount = PerkRules.OfferSize;

		private VisualElement _perkPanel;
		private VisualElement _perkStrip;
		private VisualElement _perkTimerFill;
		private Label _perkTitle;
		private readonly PerkCard[] _perkCards = new PerkCard[PerkCardCount];

		public event Action<int> PerkChosen;

		private void EnablePerkPanel()
		{
			_perkPanel = _root.Q<VisualElement>("perk-panel");
			_perkStrip = _root.Q<VisualElement>("perk-strip");
			_perkTitle = _root.Q<Label>("perk-title");
			_perkTimerFill = _root.Q<VisualElement>("perk-timer-fill");

			for (int index = 0; index < _perkCards.Length; index++)
			{
				PerkCard card = new(_root, index);
				_perkCards[index] = card;
				card.Container.userData = index;
				card.Container.RegisterCallback<ClickEvent>(OnPerkCardClicked);
			}

			_perkPanel.style.display = DisplayStyle.None;
		}

		private void DisablePerkPanel()
		{
			foreach (PerkCard card in _perkCards)
			{
				card?.Container.UnregisterCallback<ClickEvent>(OnPerkCardClicked);
			}
		}

		public void ShowPerkOffer(string title, IReadOnlyList<PerkOfferCard> cards)
		{
			_perkTitle.text = title;

			for (int index = 0; index < _perkCards.Length; index++)
			{
				PerkCard card = _perkCards[index];
				bool available = index < cards.Count;
				card.Container.SetDisplayed(available);
				card.Icon.ClearClassList();
				card.Icon.AddToClassList("perk-icon");

				if (available)
				{
					PerkOfferCard data = cards[index];
					card.Name.text = data.Name;
					card.Description.text = data.Description;
					card.Icon.AddToClassList($"perk-icon--{(int)data.Id}");
				}
			}

			SetPerkTimer(1f);
			_perkPanel.style.display = DisplayStyle.Flex;
			_root.AddToClassList("perk-offer-visible");
			_planetButton?.AddToClassList("hud-tab--perk");
		}

		public void SetPerkTimer(float fraction)
		{
			_perkTimerFill.style.width = Length.Percent(Mathf.Clamp01(fraction) * 100f);
		}

		public void HidePerkOffer()
		{
			_root.RemoveFromClassList("perk-offer-visible");
			_planetButton?.RemoveFromClassList("hud-tab--perk");
			_perkPanel.style.display = DisplayStyle.None;
		}

		public void SetActivePerks(IReadOnlyList<ActivePerk> perks)
		{
			_perkStrip.Clear();
			SetPlanetPerkDetails(perks);

			foreach (ActivePerk perk in perks)
			{
				VisualElement chip = new()
				{
					pickingMode = PickingMode.Ignore,
					tooltip = perk.Name
				};
				chip.AddToClassList("perk-chip");
				chip.AddToClassList($"perk-chip--{(int)perk.Id}");
				VisualElement icon = new() { pickingMode = PickingMode.Ignore };
				icon.AddToClassList("perk-icon");
				icon.AddToClassList($"perk-icon--{(int)perk.Id}");
				chip.Add(icon);
				_perkStrip.Add(chip);
			}
		}

		private void OnPerkCardClicked(ClickEvent evt)
		{
			if (evt.currentTarget is VisualElement { userData: int index })
			{
				PerkChosen?.Invoke(index);
			}
		}
	}
}
