namespace PlanetIO
{
	public sealed class RunRevivalGate
	{
		public RevivalRequest Pending { get; private set; }

		public bool ContinueUsed { get; private set; }

		public bool DustPending { get; private set; }

		public bool DustClaimed { get; private set; }

		public bool IsPlayAgainPending => Pending == RevivalRequest.PlayAgain;

		public bool TryBeginPlayAgain()
		{
			if (Pending != RevivalRequest.None)
			{
				return false;
			}

			Pending = RevivalRequest.PlayAgain;

			return true;
		}

		public bool TryBeginContinue()
		{
			if (ContinueUsed || Pending != RevivalRequest.None)
			{
				return false;
			}

			Pending = RevivalRequest.Continue;

			return true;
		}

		public void FinishContinue(bool granted)
		{
			if (granted)
			{
				ContinueUsed = true;

				return;
			}

			Pending = RevivalRequest.None;
		}

		public bool TryBeginDoubleDust(int dustGained)
		{
			if (DustPending || DustClaimed || IsPlayAgainPending || dustGained <= 0)
			{
				return false;
			}

			DustPending = true;

			return true;
		}

		public void FinishDoubleDust(bool granted)
		{
			DustPending = false;

			if (granted)
			{
				DustClaimed = true;
			}
		}

		public void ClearPending()
		{
			Pending = RevivalRequest.None;
			DustPending = false;
			DustClaimed = false;
		}

		public void ResetContinue()
		{
			ContinueUsed = false;
		}
	}
}
