using System;
using System.Threading;

namespace PlanetIO
{
	public sealed class SessionAttempts : IDisposable
	{
		private CancellationTokenSource _cancellation;
		private int _id;

		public int CurrentId => _id;

		public bool HasActive => _cancellation != null;

		public int Begin(out CancellationToken cancellation)
		{
			Invalidate();
			_cancellation = new CancellationTokenSource();
			cancellation = _cancellation.Token;

			return _id;
		}

		public void Invalidate()
		{
			_id++;

			if (_cancellation == null)
			{
				return;
			}

			_cancellation.Cancel();
			_cancellation.Dispose();
			_cancellation = null;
		}

		public bool IsCurrent(int attempt)
		{
			return attempt == _id;
		}

		public void Dispose()
		{
			Invalidate();
		}
	}
}
