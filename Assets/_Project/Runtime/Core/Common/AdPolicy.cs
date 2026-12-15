using System.Text.RegularExpressions;

namespace PlanetIO
{
	public static class AdPolicy
	{
		private static readonly Regex TrailingNote = new(@"\s*[（(][^）)]*[）)]\s*$", RegexOptions.Compiled);

#if (UNITY_STANDALONE_WIN || UNITY_WEBGL) && !UNITY_EDITOR
		public const bool ShowsAds = false;
#else
		public const bool ShowsAds = true;
#endif

		public static string Plain(string label)
		{
			return string.IsNullOrEmpty(label) ? label : TrailingNote.Replace(label, string.Empty);
		}

		public static string Label(string label, bool showsAds)
		{
			return showsAds ? label : Plain(label);
		}
	}
}
