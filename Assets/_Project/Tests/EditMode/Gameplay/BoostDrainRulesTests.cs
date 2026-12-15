using NUnit.Framework;

namespace PlanetIO.Tests
{
	public sealed class BoostDrainRulesTests
	{
		[Test]
		public void ConsumeDrainTicks_DrainsImmediatelyWhenBoostStarts()
		{
			float timer = 0f;

			Assert.That(BoostRules.ConsumeDrainTicks(ref timer, 0.016f, 0.15f), Is.EqualTo(1));
			Assert.That(timer, Is.GreaterThan(0f));
		}

		[Test]
		public void ConsumeDrainTicks_DrainsTheSameAmountAtLowAndHighFrameRates()
		{
			float fastTimer = 0f;
			float slowTimer = 0f;
			int fastTicks = 0;
			int slowTicks = 0;
			for (int frame = 0; frame < 600; frame++)
			{
				fastTicks += BoostRules.ConsumeDrainTicks(ref fastTimer, 1f / 60f, 0.15f);
			}

			for (int frame = 0; frame < 50; frame++)
			{
				slowTicks += BoostRules.ConsumeDrainTicks(ref slowTimer, 0.2f, 0.15f);
			}

			Assert.That(slowTicks, Is.EqualTo(fastTicks).Within(1));
		}

		[Test]
		public void ConsumeDrainTicks_CapsTheBacklogAfterAHitch()
		{
			float timer = 0.1f;

			int ticks = BoostRules.ConsumeDrainTicks(ref timer, 5f, 0.15f);

			Assert.That(ticks, Is.EqualTo(BoostRules.MaximumDrainTicksPerUpdate));
			Assert.That(timer, Is.GreaterThan(0f));
			Assert.That(BoostRules.ConsumeDrainTicks(ref timer, 0f, 0.15f), Is.Zero);
		}

		[Test]
		public void ConsumeDrainTicks_IgnoresNegativeTimeAndZeroInterval()
		{
			float timer = 0.05f;

			Assert.That(BoostRules.ConsumeDrainTicks(ref timer, -1f, 0.15f), Is.Zero);
			Assert.That(BoostRules.ConsumeDrainTicks(ref timer, 0.1f, 0f), Is.LessThanOrEqualTo(BoostRules.MaximumDrainTicksPerUpdate));
			Assert.That(timer, Is.GreaterThan(0f));
		}
	}
}
