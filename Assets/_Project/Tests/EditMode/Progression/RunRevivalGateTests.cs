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
		public void FinishDoubleDust_RepeatedGrantedCallbackPaysOnce()
		{
			RunRevivalGate gate = new();
			gate.TryBeginDoubleDust(4);

			Assert.That(gate.FinishDoubleDust(true), Is.True);
			Assert.That(gate.FinishDoubleDust(true), Is.False);
			Assert.That(gate.FinishDoubleDust(false), Is.False);
			Assert.That(gate.DustClaimed, Is.True);
		}

		[Test]
		public void FinishDoubleDust_WithoutARequestDoesNotPay()
		{
			RunRevivalGate gate = new();

			Assert.That(gate.FinishDoubleDust(true), Is.False);
			Assert.That(gate.DustClaimed, Is.False);
		}

		[Test]
		public void FinishDoubleDust_AfterClearPendingDoesNotPay()
		{
			RunRevivalGate gate = new();
			gate.TryBeginDoubleDust(4);

			gate.ClearPending();

			Assert.That(gate.FinishDoubleDust(true), Is.False);
		}

		[Test]
		public void FinishContinue_RepeatedGrantedCallbackSendsOneRequest()
		{
			RunRevivalGate gate = new();
			gate.TryBeginContinue();

			Assert.That(gate.FinishContinue(true), Is.True);
			Assert.That(gate.FinishContinue(true), Is.False);
			Assert.That(gate.FinishContinue(false), Is.False);
			Assert.That(gate.Pending, Is.EqualTo(RevivalRequest.Continue));
		}

		[Test]
		public void FinishContinue_WithoutARequestDoesNothing()
		{
			RunRevivalGate gate = new();

			Assert.That(gate.FinishContinue(true), Is.False);
			Assert.That(gate.ContinueUsed, Is.False);
		}

		[Test]
		public void Advance_ReleasesAnUnansweredContinueButKeepsItSpent()
		{
			RunRevivalGate gate = new();
			gate.TryBeginContinue();
			gate.FinishContinue(true);

			Assert.That(gate.Advance(RunRevivalGate.ServerReplyTimeoutSeconds * 0.5f), Is.False);
			Assert.That(gate.TryBeginPlayAgain(), Is.False);
			Assert.That(gate.Advance(RunRevivalGate.ServerReplyTimeoutSeconds), Is.True);

			Assert.That(gate.Pending, Is.EqualTo(RevivalRequest.None));
			Assert.That(gate.ContinueUsed, Is.True);
			Assert.That(gate.TryBeginContinue(), Is.False);
			Assert.That(gate.TryBeginPlayAgain(), Is.True);
		}

		[Test]
		public void Advance_ReleasesAnUnansweredPlayAgain()
		{
			RunRevivalGate gate = new();
			gate.TryBeginPlayAgain();

			Assert.That(gate.Advance(RunRevivalGate.ServerReplyTimeoutSeconds + 1f), Is.True);
			Assert.That(gate.IsPlayAgainPending, Is.False);
			Assert.That(gate.TryBeginPlayAgain(), Is.True);
		}

		[Test]
		public void Advance_DoesNotTimeOutAnAdThatIsStillShowing()
		{
			RunRevivalGate gate = new();
			gate.TryBeginContinue();

			Assert.That(gate.Advance(RunRevivalGate.ServerReplyTimeoutSeconds * 3f), Is.False);
			Assert.That(gate.Pending, Is.EqualTo(RevivalRequest.Continue));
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
