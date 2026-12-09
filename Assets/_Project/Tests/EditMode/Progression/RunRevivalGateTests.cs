using NUnit.Framework;

namespace PlanetIO.Tests
{
	public sealed class RunRevivalGateTests
	{
		[Test]
		public void TryBeginContinue_AllowsOneRequestAtATime()
		{
			RunRevivalGate gate = new();

			Assert.That(gate.TryBeginContinue(), Is.True);
			Assert.That(gate.Pending, Is.EqualTo(RevivalRequest.Continue));
			Assert.That(gate.TryBeginContinue(), Is.False);
			Assert.That(gate.TryBeginPlayAgain(), Is.False);
		}

		[Test]
		public void FinishContinue_WhenDeclinedReopensTheGateWithoutSpendingTheContinue()
		{
			RunRevivalGate gate = new();
			gate.TryBeginContinue();

			gate.FinishContinue(false);

			Assert.That(gate.Pending, Is.EqualTo(RevivalRequest.None));
			Assert.That(gate.ContinueUsed, Is.False);
			Assert.That(gate.TryBeginContinue(), Is.True);
		}

		[Test]
		public void FinishContinue_WhenGrantedSpendsTheContinueUntilReset()
		{
			RunRevivalGate gate = new();
			gate.TryBeginContinue();

			gate.FinishContinue(true);
			gate.ClearPending();

			Assert.That(gate.ContinueUsed, Is.True);
			Assert.That(gate.TryBeginContinue(), Is.False);

			gate.ResetContinue();

			Assert.That(gate.TryBeginContinue(), Is.True);
		}

		[Test]
		public void TryBeginPlayAgain_BlocksSecondRequestsAndDoubleDust()
		{
			RunRevivalGate gate = new();

			Assert.That(gate.TryBeginPlayAgain(), Is.True);
			Assert.That(gate.IsPlayAgainPending, Is.True);
			Assert.That(gate.TryBeginPlayAgain(), Is.False);
			Assert.That(gate.TryBeginContinue(), Is.False);
			Assert.That(gate.TryBeginDoubleDust(5), Is.False);
		}

		[Test]
		public void TryBeginDoubleDust_RequiresDustAndRunsOnlyOnce()
		{
			RunRevivalGate gate = new();

			Assert.That(gate.TryBeginDoubleDust(0), Is.False);
			Assert.That(gate.TryBeginDoubleDust(4), Is.True);
			Assert.That(gate.TryBeginDoubleDust(4), Is.False);

			gate.FinishDoubleDust(true);

			Assert.That(gate.DustPending, Is.False);
			Assert.That(gate.DustClaimed, Is.True);
			Assert.That(gate.TryBeginDoubleDust(4), Is.False);
		}

		[Test]
		public void FinishDoubleDust_WhenDeclinedAllowsAnotherTry()
		{
			RunRevivalGate gate = new();
			gate.TryBeginDoubleDust(4);

			gate.FinishDoubleDust(false);

			Assert.That(gate.DustClaimed, Is.False);
			Assert.That(gate.TryBeginDoubleDust(4), Is.True);
		}

		[Test]
		public void ClearPending_ResetsRequestsAndDustButKeepsTheSpentContinue()
		{
			RunRevivalGate gate = new();
			gate.TryBeginContinue();
			gate.FinishContinue(true);
			gate.TryBeginDoubleDust(3);
			gate.FinishDoubleDust(true);

			gate.ClearPending();

			Assert.That(gate.Pending, Is.EqualTo(RevivalRequest.None));
			Assert.That(gate.DustPending, Is.False);
			Assert.That(gate.DustClaimed, Is.False);
			Assert.That(gate.ContinueUsed, Is.True);
		}
	}
}
