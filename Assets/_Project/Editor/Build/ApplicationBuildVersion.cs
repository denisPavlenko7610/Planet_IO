#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace PlanetIO.Editor
{
	public static class ApplicationBuildVersion
	{
		public static string IncrementPatch(string version)
		{
			Version parsed;
			if (!Version.TryParse(version, out parsed) || parsed.Build < 0 || parsed.Revision >= 0)
			{
				throw new BuildFailedException(
					$"Application version '{version}' must use the format major.minor.patch."
				);
			}

			if (parsed.Build == int.MaxValue)
			{
				throw new BuildFailedException($"Application version '{version}' cannot be incremented.");
			}

			return new Version(parsed.Major, parsed.Minor, parsed.Build + 1).ToString(3);
		}

		public static void PrepareForBuild()
		{
			string nextVersion = IncrementPatch(PlayerSettings.bundleVersion);
			PlayerSettings.bundleVersion = nextVersion;
			AssetDatabase.SaveAssets();
			Debug.Log($"Application version is now {nextVersion}.");
		}
	}

	internal sealed class ApplicationVersionBuildProcessor : IPreprocessBuildWithReport
	{
		public int callbackOrder => int.MinValue;

		public void OnPreprocessBuild(BuildReport report)
		{
			ApplicationBuildVersion.PrepareForBuild();
		}
	}
}
#endif