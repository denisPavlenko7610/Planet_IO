namespace PlanetIO
{
	internal static class WebControls
	{
		public static bool UsesSoloMenu
		{
			get
			{
				#if (UNITY_WEBGL || UNITY_STANDALONE_WIN) && !UNITY_EDITOR
				return true;
				#else
				return false;
				#endif
			}
		}

		public static bool ShowKeyboardControls => UsesSoloMenu && !UnityEngine.Application.isMobilePlatform;
	}
}