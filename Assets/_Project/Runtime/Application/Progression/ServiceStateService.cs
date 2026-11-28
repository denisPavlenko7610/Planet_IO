using System;
using System.IO;
using System.Threading;
using RD.Foundation;
using RD.Save;
using UnityEngine;

namespace PlanetIO.Application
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

        public bool IsLoaded => _initialized;

        public ServiceState State => _state;

        public async Awaitable InitializeAsync(CancellationToken cancellationToken = default)
        {
            if (_initialized)
            {
                return;
            }

            try
            {
                _state = await _saves.LoadAsync<ServiceState>(Slot, Validate, cancellationToken);
            }
            catch (FileNotFoundException)
            {
                _state = new ServiceState();
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                UnityLogger.LogException(exception);
                _state = new ServiceState();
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
                throw new InvalidSaveDataException("Unsupported or invalid Planet_IO service state.");
            }
        }
    }
}
