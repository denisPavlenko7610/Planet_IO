using NUnit.Framework;

namespace PlanetIO.Tests
{
	public sealed class FrameRateRulesTests
	{
		[Test]
		public void Normalize_UnknownLimitFallsBackToDefault()
		{
			Assert.That(FrameRateRules.Normalize(75), Is.EqualTo(FrameRateRules.DefaultLimit));
			Assert.That(FrameRateRules.Normalize(144), Is.EqualTo(144));
		}

		[Test]
		public void Step_WrapsThroughOptionsIncludingUnlimited()
		{
			Assert.That(FrameRateRules.Step(30, -1), Is.EqualTo(FrameRateRules.Unlimited));
			Assert.That(FrameRateRules.Step(FrameRateRules.Unlimited, 1), Is.EqualTo(30));
			Assert.That(FrameRateRules.Step(60, 1), Is.EqualTo(120));
		}

		[Test]
		public void TargetFrameRate_UnlimitedMapsToEngineDefault()
		{
			Assert.That(FrameRateRules.TargetFrameRate(FrameRateRules.Unlimited), Is.EqualTo(-1));
			Assert.That(FrameRateRules.TargetFrameRate(60), Is.EqualTo(60));
		}
	}
}
