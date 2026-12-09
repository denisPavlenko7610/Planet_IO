using System.Threading;
using NUnit.Framework;

namespace PlanetIO.Tests
{
	public sealed class SessionAttemptsTests
	{
		[Test]
		public void Begin_ReturnsAFreshCurrentAttemptWithALiveToken()
		{
			SessionAttempts attempts = new();

			int attempt = attempts.Begin(out CancellationToken token);

			Assert.That(attempts.IsCurrent(attempt), Is.True);
			Assert.That(attempts.HasActive, Is.True);
			Assert.That(token.IsCancellationRequested, Is.False);
		}

		[Test]
		public void Begin_CancelsAndSupersedesThePreviousAttempt()
		{
			SessionAttempts attempts = new();
			int first = attempts.Begin(out CancellationToken firstToken);

			int second = attempts.Begin(out CancellationToken secondToken);

			Assert.That(second, Is.Not.EqualTo(first));
			Assert.That(attempts.IsCurrent(first), Is.False);
			Assert.That(attempts.IsCurrent(second), Is.True);
			Assert.That(firstToken.IsCancellationRequested, Is.True);
			Assert.That(secondToken.IsCancellationRequested, Is.False);
		}

		[Test]
		public void Invalidate_CancelsTheTokenAndMakesTheAttemptStale()
		{
			SessionAttempts attempts = new();
			int attempt = attempts.Begin(out CancellationToken token);

			attempts.Invalidate();

			Assert.That(attempts.IsCurrent(attempt), Is.False);
			Assert.That(attempts.HasActive, Is.False);
			Assert.That(token.IsCancellationRequested, Is.True);
		}

		[Test]
		public void Invalidate_WithoutAnActiveAttemptStillAdvancesTheId()
		{
			SessionAttempts attempts = new();
			int before = attempts.CurrentId;

			attempts.Invalidate();

			Assert.That(attempts.CurrentId, Is.EqualTo(before + 1));
			Assert.That(attempts.HasActive, Is.False);
		}

		[Test]
		public void Dispose_InvalidatesTheActiveAttemptAndCanRepeat()
		{
			SessionAttempts attempts = new();
			int attempt = attempts.Begin(out CancellationToken token);

			attempts.Dispose();
			attempts.Dispose();

			Assert.That(attempts.IsCurrent(attempt), Is.False);
			Assert.That(token.IsCancellationRequested, Is.True);
		}
	}
}
