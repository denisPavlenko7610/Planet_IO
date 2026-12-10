using NUnit.Framework;
using PlanetIO.Editor;
using UnityEditor.Build;

namespace PlanetIO.Tests
{
	public sealed class ApplicationBuildVersionTests
	{
		[TestCase("1.1.1", "1.1.2")]
		[TestCase("1.1.9", "1.1.10")]
		[TestCase("12.34.56", "12.34.57")]
		public void IncrementPatch_IncrementsThePatchComponent(string current, string expected)
		{
			Assert.That(ApplicationBuildVersion.IncrementPatch(current), Is.EqualTo(expected));
		}

		[TestCase("1.1")]
		[TestCase("1.1.1.1")]
		[TestCase("1.1.invalid")]
		[TestCase("1.1.2147483647")]
		public void IncrementPatch_RejectsUnsupportedVersions(string current)
		{
			Assert.Throws<BuildFailedException>(() => ApplicationBuildVersion.IncrementPatch(current));
		}
	}
}