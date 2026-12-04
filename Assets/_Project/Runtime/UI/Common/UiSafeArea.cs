using System.Collections.Generic;
using RD.Foundation;
using UnityEngine;
using UnityEngine.UIElements;
using Screen = UnityEngine.Device.Screen;

namespace PlanetIO.UI
{
	[DefaultExecutionOrder(100)]
	[RequireComponent(typeof(UIDocument))]
	public sealed class UiSafeArea : MonoBehaviour
	{
		[SerializeField] private string _elementName = "safe-area";

		private VisualElement _root;
		private List<VisualElement> _targets;
		private Rect _applied;
		private Vector2 _appliedPanelSize;
		private Vector2Int _appliedScreenSize;

		private void OnEnable()
		{
			_root = GetComponent<UIDocument>().rootVisualElement;
			_targets = _root.Query<VisualElement>(className: "safe-modal").ToList();
			VisualElement mainArea = _root.Q<VisualElement>(_elementName);
			if (mainArea != null)
			{
				_targets.Add(mainArea);
			}

			_appliedPanelSize = default;
			Apply();
		}

		private void LateUpdate()
		{
			Apply();
		}

		private void Apply()
		{
			IPanel panel = _root.panel;
			Vector2 panelSize = _root.layout.size;
			if (panel == null || !(panelSize.x > 0f && panelSize.y > 0f))
			{
				return;
			}

			Vector2Int screenSize = new Vector2Int(Screen.width, Screen.height);
			Rect safe = Screen.safeArea;
			if (safe == _applied && panelSize == _appliedPanelSize && screenSize == _appliedScreenSize)
			{
				return;
			}

			_applied = safe;
			_appliedPanelSize = panelSize;
			_appliedScreenSize = screenSize;

			(float left, float top, float right, float bottom) =
				SafeAreaPadding.CalculateInsets(panel, panelSize, safe, screenSize.y);
			foreach (VisualElement target in _targets)
			{
				target.style.position = Position.Absolute;
				target.style.left = left;
				target.style.top = top;
				target.style.right = right;
				target.style.bottom = bottom;
			}
		}
	}
}
