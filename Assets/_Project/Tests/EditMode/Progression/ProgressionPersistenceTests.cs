using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using NUnit.Framework;
using RD.Save;
using UnityEngine;
using UnityEngine.TestTools;

namespace PlanetIO.Tests
{
	public sealed class ProgressionPersistenceTests
	{
		private const string ProgressSlot = "player-progress";
		private const string ServiceSlot = "service-state";

		[UnityTest]
		public IEnumerator MissingSave_StartsFreshAndWrites() =>
			AwaitableTestRunner.Run(VerifyMissingSaveAsync());

		[UnityTest]
		public IEnumerator UnreadableSave_KeepsTheStoredDataUntouched() =>
			AwaitableTestRunner.Run(VerifyUnreadableSaveAsync());

		[UnityTest]
		public IEnumerator TransientReadFailure_IsRetriedOnce() =>
			AwaitableTestRunner.Run(VerifyTransientReadAsync());

		[UnityTest]
		public IEnumerator NewerVersion_KeepsTheStoredDataUntouched() =>
			AwaitableTestRunner.Run(VerifyNewerVersionAsync());

		[UnityTest]
		public IEnumerator CorruptSave_StartsFreshAndBecomesWritable() =>
			AwaitableTestRunner.Run(VerifyCorruptSaveAsync());

		[UnityTest]
		public IEnumerator FailedWrite_IsRetriedByTheNextFlush() =>
			AwaitableTestRunner.Run(VerifyWriteRetryAsync());

		[UnityTest]
		public IEnumerator UnreadableServiceState_KeepsTheStoredDataUntouched() =>
			AwaitableTestRunner.Run(VerifyUnreadableServiceStateAsync());

		private static async Awaitable VerifyMissingSaveAsync()
		{
			ScriptedStorage storage = new();
			ProgressionService progression = Create(storage);

			await progression.InitializeAsync();
			await progression.FlushAsync();

			Assert.That(progression.LoadStatus, Is.EqualTo(SaveSlotLoadStatus.Missing));
			Assert.That(progression.IsWriteSuspended, Is.False);
			Assert.That(storage.Slots.ContainsKey(ProgressSlot), Is.True);
		}

		private static async Awaitable VerifyUnreadableSaveAsync()
		{
			ScriptedStorage storage = new();
			storage.Slots[ProgressSlot] = "{\"Xp\":500}";
			storage.ReadFailures = int.MaxValue;
			ProgressionService progression = Create(storage);
			LogAssert.Expect(LogType.Exception, new Regex("IOException"));

			await progression.InitializeAsync();
			progression.ApplyRun(new RunSummary(1, 120f, 300, 2, 3, 0));
			await progression.FlushAsync();

			Assert.That(progression.LoadStatus, Is.EqualTo(SaveSlotLoadStatus.Unavailable));
			Assert.That(progression.IsWriteSuspended, Is.True);
			Assert.That(storage.Slots[ProgressSlot], Is.EqualTo("{\"Xp\":500}"));
			Assert.That(storage.Writes, Is.Zero);
		}

		private static async Awaitable VerifyTransientReadAsync()
		{
			ScriptedStorage storage = new();
			await new SaveStore(storage, new UnityJsonSaveSerializer())
				.SaveAsync(ProgressSlot, new ProgressionState { Xp = 42, LastLoginDay = 100 });
			storage.ReadFailures = 1;
			ProgressionService progression = Create(storage);

			await progression.InitializeAsync();

			Assert.That(progression.LoadStatus, Is.EqualTo(SaveSlotLoadStatus.Loaded));
			Assert.That(progression.Xp, Is.EqualTo(42));
			Assert.That(progression.IsWriteSuspended, Is.False);
		}

		private static async Awaitable VerifyNewerVersionAsync()
		{
			ScriptedStorage storage = new();
			string payload = JsonUtility.ToJson(new ProgressionState
			{
				Version = ProgressionState.CurrentVersion + 1,
				Xp = 900
			});
			storage.Slots[ProgressSlot] = payload;
			ProgressionService progression = Create(storage);
			LogAssert.Expect(LogType.Exception, new Regex("version"));

			await progression.InitializeAsync();
			await progression.FlushAsync();

			Assert.That(progression.LoadStatus, Is.EqualTo(SaveSlotLoadStatus.Incompatible));
			Assert.That(storage.Slots[ProgressSlot], Is.EqualTo(payload));
		}

		private static async Awaitable VerifyCorruptSaveAsync()
		{
			ScriptedStorage storage = new();
			storage.Slots[ProgressSlot] = "{ broken";
			ProgressionService progression = Create(storage);
			LogAssert.Expect(LogType.Exception, new Regex("."));

			await progression.InitializeAsync();
			await progression.FlushAsync();

			Assert.That(progression.LoadStatus, Is.EqualTo(SaveSlotLoadStatus.Corrupt));
			Assert.That(progression.IsWriteSuspended, Is.False);
			Assert.That(storage.Slots[ProgressSlot], Is.Not.EqualTo("{ broken"));
		}

		private static async Awaitable VerifyWriteRetryAsync()
		{
			ScriptedStorage storage = new();
			ProgressionService progression = Create(storage);
			await progression.InitializeAsync();
			await progression.FlushAsync();

			storage.FailWrites = true;
			LogAssert.Expect(LogType.Exception, new Regex(ScriptedStorage.WriteFailure));
			progression.ApplyRun(new RunSummary(7, 120f, 300, 2, 3, 0));
			bool reported = false;
			try
			{
				await progression.FlushAsync();
			}
			catch (IOException)
			{
				reported = true;
			}

			storage.FailWrites = false;
			await progression.FlushAsync();

			ProgressionService reloaded = Create(storage);
			await reloaded.InitializeAsync();
			Assert.That(reported, Is.True);
			Assert.That(reloaded.Xp, Is.EqualTo(progression.Xp));
			Assert.That(reloaded.Xp, Is.GreaterThan(0));
		}

		private static async Awaitable VerifyUnreadableServiceStateAsync()
		{
			ScriptedStorage storage = new();
			storage.Slots[ServiceSlot] = "{\"RunsFinished\":9}";
			storage.ReadFailures = int.MaxValue;
			ServiceStateService service = new(new SaveStore(storage, new UnityJsonSaveSerializer()));
			LogAssert.Expect(LogType.Exception, new Regex("IOException"));

			await service.InitializeAsync();
			service.MarkDirty();
			await service.FlushAsync();

			Assert.That(service.LoadStatus, Is.EqualTo(SaveSlotLoadStatus.Unavailable));
			Assert.That(storage.Slots[ServiceSlot], Is.EqualTo("{\"RunsFinished\":9}"));
			Assert.That(storage.Writes, Is.Zero);
		}

		private static ProgressionService Create(ScriptedStorage storage)
		{
			SaveStore saves = new(storage, new UnityJsonSaveSerializer());

			return new ProgressionService(saves, new FakeAnalytics()) { DayProvider = () => 100 };
		}

		private sealed class ScriptedStorage : ISaveStorage
		{
			public const string WriteFailure = "scripted write failure";

			public readonly Dictionary<string, string> Slots = new();

			public int ReadFailures { get; set; }
			public bool FailWrites { get; set; }
			public int Writes { get; private set; }

			public async Awaitable<bool> ExistsAsync(string slotId, CancellationToken token = default)
			{
				await System.Threading.Tasks.Task.Delay(1, token);

				return Slots.ContainsKey(slotId);
			}

			public async Awaitable<string> ReadAsync(string slotId, CancellationToken token = default)
			{
				await System.Threading.Tasks.Task.Delay(1, token);
				if (ReadFailures > 0)
				{
					ReadFailures--;

					throw new IOException("scripted read failure");
				}

				return Slots.TryGetValue(slotId, out string payload) ? payload : throw new FileNotFoundException();
			}

			public async Awaitable WriteAsync(string slotId, string payload, CancellationToken token = default)
			{
				await System.Threading.Tasks.Task.Delay(1, token);
				if (FailWrites)
				{
					throw new IOException(WriteFailure);
				}

				Writes++;
				Slots[slotId] = payload;
			}

			public async Awaitable DeleteAsync(string slotId, CancellationToken token = default)
			{
				await System.Threading.Tasks.Task.Delay(1, token);
				Slots.Remove(slotId);
			}
		}
	}
}
