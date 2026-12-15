using NUnit.Framework;

namespace PlanetIO.Tests
{
	public sealed class AdPolicyTests
	{
		[TestCase("Continue (ad)", "Continue")]
		[TestCase("继续（广告）", "继续")]
		[TestCase("Weiter (Werbung)", "Weiter")]
		[TestCase("Swap", "Swap")]
		public void Plain_RemovesTheTrailingAdNote(string label, string expected)
		{
			Assert.That(AdPolicy.Plain(label), Is.EqualTo(expected));
		}

		[Test]
		public void Label_KeepsTheAdNoteWhenAdsAreShown()
		{
			Assert.That(AdPolicy.Label("Swap (ad)", true), Is.EqualTo("Swap (ad)"));
			Assert.That(AdPolicy.Label("Swap (ad)", false), Is.EqualTo("Swap"));
		}
	}
}
