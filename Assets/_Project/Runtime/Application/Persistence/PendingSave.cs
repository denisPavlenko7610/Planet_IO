using System;
using System.IO;
using RD.Foundation;
using RD.Save;
using UnityEngine;

namespace PlanetIO
{
	internal sealed class PendingSave<T>
	{
		private readonly SaveStore _store;
		private readonly string _slot;
		private readonly Func<T> _getData;
		private readonly AsyncGate _gate = new();
		private bool _dirty;
		private bool _writing;
		private bool _suspended;
		private Exception _error;

		public PendingSave(SaveStore store, string slot, Func<T> getData)
		{
			_store = store;
			_slot = slot;
			_getData = getData;
		}

		public bool IsSuspended => _suspended;

		public void Suspend()
		{
			_suspended = true;
		}

		public void MarkDirty()
		{
			_dirty = true;
			StartWrite();
		}

		public async Awaitable FlushAsync()
		{
			if (_suspended)
			{
				return;
			}

			StartWrite();
			using (await _gate.EnterAsync())
			{
				if (_error != null)
				{
					throw new IOException($"Could not save slot '{_slot}'.", _error);
				}
			}
		}

		private void StartWrite()
		{
			if (_dirty && !_writing && !_suspended)
			{
				_writing = true;
				_ = WritePendingAsync();
			}
		}

		private async Awaitable WritePendingAsync()
		{
			using (await _gate.EnterAsync())
			{
				_error = null;
				try
				{
					while (_dirty)
					{
						_dirty = false;
						await _store.SaveAsync(_slot, _getData());
					}
				}
				catch (Exception exception)
				{
					_dirty = true;
					_error = exception;
					UnityLogger.LogException(exception);
				}
				finally
				{
					_writing = false;
				}
			}
		}
	}
}
