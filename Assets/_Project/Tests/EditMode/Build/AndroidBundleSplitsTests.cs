using NUnit.Framework;
using PlanetIO.Editor;

namespace PlanetIO.Tests
{
	public sealed class AndroidBundleSplitsTests
	{
		private const string LauncherBundle =
			"android {\n" +
			"    packaging {\n        jniLibs {\n            useLegacyPackaging true\n        }\n    }\n" +
			"    bundle {\n" +
			"        language {\n            enableSplit false\n        }\n" +
			"        density {\n            enableSplit false\n        }\n" +
			"        abi {\n            enableSplit true\n        }\n" +
			"        texture {\n            enableSplit true\n        }\n" +
			"    }\n" +
			"}\n";

		[Test]
		public void TryEnableDensitySplit_TurnsOnOnlyTheDensitySplit()
		{
			bool found = AndroidBundleSplits.TryEnableDensitySplit(LauncherBundle, out string patched);

			Assert.That(found, Is.True);
			Assert.That(patched, Does.Contain("density {\n            enableSplit true"));
			Assert.That(patched, Does.Contain("language {\n            enableSplit false"));
			Assert.That(patched.Replace("density {\n            enableSplit true", "density {\n            enableSplit false"),
				Is.EqualTo(LauncherBundle));
		}

		[Test]
		public void TryEnableDensitySplit_KeepsAnAlreadyEnabledSplit()
		{
			string enabled = LauncherBundle.Replace(
				"density {\n            enableSplit false", "density {\n            enableSplit = true");

			bool found = AndroidBundleSplits.TryEnableDensitySplit(enabled, out string patched);

			Assert.That(found, Is.True);
			Assert.That(patched, Is.EqualTo(enabled));
		}

		[TestCase("")]
		[TestCase(null)]
		[TestCase("android {\n    density {\n        enableSplit false\n    }\n}\n")]
		[TestCase("android {\n    bundle {\n        abi {\n            enableSplit true\n        }\n    }\n}\n")]
		public void TryEnableDensitySplit_FailsWithoutABundleDensityBlock(string gradle)
		{
			bool found = AndroidBundleSplits.TryEnableDensitySplit(gradle, out string patched);

			Assert.That(found, Is.False);
			Assert.That(patched, Is.EqualTo(gradle));
		}
	}
}
