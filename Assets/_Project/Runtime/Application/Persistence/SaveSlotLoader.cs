using System;
using System.IO;
using System.Threading;
using RD.Foundation;
using RD.Save;
using UnityEngine;

namespace PlanetIO
{
	internal static class SaveSlotLoader
	{
		public const int ReadAttempts = 2;

		public static async Awaitable<(SaveSlotLoadStatus Status, T Data)> LoadAsync<T>(
			SaveStore saves,
			string slot,
			Action<T> validate,
			CancellationToken cancellationToken)
		{
			Exception lastFailure = null;
			for (int attempt = 0; attempt < ReadAttempts; attempt++)
			{
				try
				{
					T data = await saves.LoadAsync(slot, validate, cancellationToken);

					return (SaveSlotLoadStatus.Loaded, data);
				}
				catch (FileNotFoundException)
				{
					return (SaveSlotLoadStatus.Missing, default);
				}
				catch (OperationCanceledException)
				{
					throw;
				}
				catch (SaveVersionException exception)
				{
					UnityLogger.LogException(exception);

					return (SaveSlotLoadStatus.Incompatible, default);
				}
				catch (InvalidSaveDataException exception)
				{
					UnityLogger.LogException(exception);

					return (SaveSlotLoadStatus.Corrupt, default);
				}
				catch (Exception exception)
				{
					lastFailure = exception;
				}
			}

			UnityLogger.LogException(new IOException($"Save slot '{slot}' could not be read.", lastFailure));

			return (SaveSlotLoadStatus.Unavailable, default);
		}

		public static bool KeepsStoredData(SaveSlotLoadStatus status)
		{
			return status is SaveSlotLoadStatus.Incompatible or SaveSlotLoadStatus.Unavailable;
		}
	}
}
