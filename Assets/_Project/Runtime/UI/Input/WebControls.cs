namespace PlanetIO
{
	internal static class WebControls
	{
		public static bool IsWebPlayer
		{
			get
			{
#if UNITY_WEBGL && !UNITY_EDITOR
				return true;
#else
				return false;
#endif
			}
		}

		public static bool ShowKeyboardControls => IsWebPlayer && !UnityEngine.Application.isMobilePlatform;
	}
}
