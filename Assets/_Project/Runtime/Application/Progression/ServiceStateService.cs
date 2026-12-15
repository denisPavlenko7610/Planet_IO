using System;
using System.Threading;
using RD.Foundation;
using RD.Save;
using UnityEngine;

namespace PlanetIO
{
	public sealed class ServiceStateService : IServiceStateService
	{
		private const string Slot = "service-state";

		private readonly SaveStore _saves;
		private readonly PendingSave<ServiceState> _pendingSave;
		private ServiceState _state = new();
		private bool _initialized;

		public ServiceStateService(SaveStore saves)
		{
			_saves = saves ?? throw new ArgumentNullException(nameof(saves));
			_pendingSave = new PendingSave<ServiceState>(_saves, Slot, () => _state);
		}

		public event Action Changed;

		public SaveSlotLoadStatus LoadStatus { get; private set; }

		public bool IsWriteSuspended => _pendingSave.IsSuspended;

		public bool IsLoaded => _initialized;

		public ServiceState State => _state;

		public async Awaitable InitializeAsync(CancellationToken cancellationToken = default)
		{
			if (_initialized)
			{
				return;
			}

			(SaveSlotLoadStatus status, ServiceState loaded) =
				await SaveSlotLoader.LoadAsync<ServiceState>(_saves, Slot, Validate, cancellationToken);
			_state = status == SaveSlotLoadStatus.Loaded ? loaded : new ServiceState();
			LoadStatus = status;
			if (SaveSlotLoader.KeepsStoredData(status))
			{
				_pendingSave.Suspend();
			}

			_initialized = true;
			Changed?.Invoke();
		}

		public void MarkDirty()
		{
			if (!_initialized)
			{
				return;
			}

			_pendingSave.MarkDirty();
			Changed?.Invoke();
		}

		public Awaitable FlushAsync() => _pendingSave.FlushAsync();

		private static void Validate(ServiceState state)
		{
			if (state == null || !state.IsValid())
			{
				if (state != null && state.Version > ServiceState.CurrentVersion)
				{
					throw new SaveVersionException(Slot, state.Version, ServiceState.CurrentVersion);
				}

				throw new InvalidSaveDataException("Unsupported or invalid Planet_IO service state.");
			}
		}
	}
}
