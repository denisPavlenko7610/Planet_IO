namespace PlanetIO
{
	internal static class WebControls
	{
		public static bool ShowKeyboardControls
		{
			get
			{
#if UNITY_WEBGL && !UNITY_EDITOR
				return !UnityEngine.Application.isMobilePlatform;
#else
				return false;
#endif
			}
		}
	}
}
