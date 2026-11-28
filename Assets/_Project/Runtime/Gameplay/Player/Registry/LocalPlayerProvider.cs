using System;
using VContainer.Unity;

namespace PlanetIO
{
	public interface ILocalPlayerProvider
	{
		event Action<Player> LocalPlayerChanged;

		Player LocalPlayer { get; }
	}

	public sealed class LocalPlayerProvider : ILocalPlayerProvider, ITickable, IDisposable
	{
		private readonly PlanetDirectory _arena;

		public LocalPlayerProvider(PlanetDirectory arena)
		{
			_arena = arena ?? throw new ArgumentNullException(nameof(arena));
		}

		public event Action<Player> LocalPlayerChanged;

		public Player LocalPlayer { get; private set; }

		public void Tick()
		{
			Player currentPlayer = _arena.LocalPlayer;

			if (currentPlayer == LocalPlayer)
			{
				return;
			}

			LocalPlayer = currentPlayer;
			LocalPlayerChanged?.Invoke(LocalPlayer);
		}

		public void Dispose()
		{
			LocalPlayer = null;
			LocalPlayerChanged = null;
		}
	}
}