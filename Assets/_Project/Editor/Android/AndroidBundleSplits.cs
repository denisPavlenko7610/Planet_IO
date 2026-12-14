using System.IO;
using System.Text.RegularExpressions;
using UnityEditor.Android;
using UnityEditor.Build;

namespace PlanetIO.Editor
{
	public sealed class AndroidBundleSplits : IPostGenerateGradleAndroidProject
	{
		private static readonly Regex DensitySplit = new(
			@"(\bbundle\s*\{[^{}]*(?:\{[^{}]*\}[^{}]*)*?\bdensity\s*\{\s*enableSplit\s*=?\s*)(true|false)\b",
			RegexOptions.CultureInvariant
		);

		public int callbackOrder => 100;

		public void OnPostGenerateGradleAndroidProject(string path)
		{
			string launcherGradle = Path.GetFullPath(Path.Combine(path, "..", "launcher", "build.gradle"));
			if (!File.Exists(launcherGradle))
			{
				throw new BuildFailedException($"Launcher Gradle file not found: {launcherGradle}");
			}

			string source = File.ReadAllText(launcherGradle);
			if (!TryEnableDensitySplit(source, out string patched))
			{
				throw new BuildFailedException(
					$"No bundle density split block in {launcherGradle}; the Unity launcher template changed."
				);
			}

			if (patched != source)
			{
				File.WriteAllText(launcherGradle, patched);
			}
		}

		public static bool TryEnableDensitySplit(string gradle, out string patched)
		{
			patched = gradle;
			if (string.IsNullOrEmpty(gradle))
			{
				return false;
			}

			Match match = DensitySplit.Match(gradle);
			if (!match.Success)
			{
				return false;
			}

			Group value = match.Groups[2];
			patched = gradle.Substring(0, value.Index) + "true" + gradle.Substring(value.Index + value.Length);

			return true;
		}
	}
}
