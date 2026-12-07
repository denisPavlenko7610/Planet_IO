#if UNITY_WEBGL && !UNITY_EDITOR
using System.IO;
using System.Threading;
using RD.Save;
using UnityEngine;

namespace PlanetIO.Bootstrap
{
	internal sealed class BrowserSaveStorage : ISaveStorage
	{
		private const string KeyPrefix = "PlanetIO.Save.";

		public async Awaitable<bool> ExistsAsync(string slotId, CancellationToken cancellationToken = default)
		{
			await Awaitable.MainThreadAsync();
			cancellationToken.ThrowIfCancellationRequested();

			return PlayerPrefs.HasKey(KeyPrefix + slotId);
		}

		public async Awaitable<string> ReadAsync(string slotId, CancellationToken cancellationToken = default)
		{
			await Awaitable.MainThreadAsync();
			cancellationToken.ThrowIfCancellationRequested();
			string key = KeyPrefix + slotId;
			if (!PlayerPrefs.HasKey(key))
			{
				throw new FileNotFoundException($"Save slot '{slotId}' does not exist.");
			}

			return PlayerPrefs.GetString(key);
		}

		public async Awaitable WriteAsync(string slotId, string payload, CancellationToken cancellationToken = default)
		{
			await Awaitable.MainThreadAsync();
			cancellationToken.ThrowIfCancellationRequested();
			PlayerPrefs.SetString(KeyPrefix + slotId, payload);
			PlayerPrefs.Save();
		}

		public async Awaitable DeleteAsync(string slotId, CancellationToken cancellationToken = default)
		{
			await Awaitable.MainThreadAsync();
			cancellationToken.ThrowIfCancellationRequested();
			PlayerPrefs.DeleteKey(KeyPrefix + slotId);
			PlayerPrefs.Save();
		}
	}
}
#endif
