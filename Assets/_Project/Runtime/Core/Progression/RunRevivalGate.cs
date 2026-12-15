namespace PlanetIO
{
	public sealed class RunRevivalGate
	{
		public const float ServerReplyTimeoutSeconds = 10f;

		private float _serverWaitRemaining;

		public RevivalRequest Pending { get; private set; }

		public bool ContinueUsed { get; private set; }

		public bool DustPending { get; private set; }

		public bool DustClaimed { get; private set; }

		public bool IsPlayAgainPending => Pending == RevivalRequest.PlayAgain;

		public bool IsAwaitingServer => _serverWaitRemaining > 0f;

		public bool TryBeginPlayAgain()
		{
			if (Pending != RevivalRequest.None)
			{
				return false;
			}

			Pending = RevivalRequest.PlayAgain;
			_serverWaitRemaining = ServerReplyTimeoutSeconds;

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

		public bool FinishContinue(bool granted)
		{
			if (Pending != RevivalRequest.Continue || ContinueUsed || IsAwaitingServer)
			{
				return false;
			}

			if (!granted)
			{
				Pending = RevivalRequest.None;

				return false;
			}

			ContinueUsed = true;
			_serverWaitRemaining = ServerReplyTimeoutSeconds;

			return true;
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

		public bool FinishDoubleDust(bool granted)
		{
			if (!DustPending)
			{
				return false;
			}

			DustPending = false;
			if (!granted)
			{
				return false;
			}

			DustClaimed = true;

			return true;
		}

		public bool Advance(float deltaTime)
		{
			if (_serverWaitRemaining <= 0f)
			{
				return false;
			}

			_serverWaitRemaining -= deltaTime;
			if (_serverWaitRemaining > 0f)
			{
				return false;
			}

			_serverWaitRemaining = 0f;
			Pending = RevivalRequest.None;

			return true;
		}

		public void ClearPending()
		{
			Pending = RevivalRequest.None;
			DustPending = false;
			DustClaimed = false;
			_serverWaitRemaining = 0f;
		}

		public void ResetContinue()
		{
			ContinueUsed = false;
		}
	}
}
