using System;
using System.IO;
using UnityEngine;

namespace PlanetIO
{
	public enum FoodMessage : byte
	{
		Request = 1,
		Begin,
		Chunk,
		End,
		Delta,
		Effects
	}

	public sealed class FoodPacketWriter
	{
		internal const byte ProtocolVersion = 1;
		public const int HeaderBytes = sizeof(byte) + sizeof(byte) + sizeof(ulong) + sizeof(ulong);
		public const int RecordBytes = sizeof(ulong) + 4 * sizeof(float) + sizeof(byte) + sizeof(byte);
		public const int MaximumBytes = 1024;
		public const int RecordsPerPacket = 32;
		private const uint HashPrime = 16777619;

		public readonly byte[] Buffer = new byte[MaximumBytes];

		public int Length { get; private set; }

		public void Reset(FoodMessage type, ulong epoch, ulong revision)
		{
			Length = 0;
			Byte(ProtocolVersion);
			Byte((byte)type);
			UInt64(epoch);
			UInt64(revision);
		}

		public void Byte(byte value)
		{
			Buffer[Length++] = value;
		}

		public void Bool(bool value)
		{
			Byte(value ? (byte)1 : (byte)0);
		}

		public void UInt32(uint value)
		{
			for (int index = 0; index < sizeof(uint); index++)
			{
				Byte((byte)(value >> (8 * index)));
			}
		}

		public void UInt64(ulong value)
		{
			for (int index = 0; index < sizeof(ulong); index++)
			{
				Byte((byte)(value >> (8 * index)));
			}
		}

		public void Float(float value)
		{
			UInt32((uint)BitConverter.SingleToInt32Bits(value));
		}

		public void Record(FoodRecord record)
		{
			UInt64(record.Id);
			Float(record.Position.x);
			Float(record.Position.y);
			Float(record.Capacity);
			Float(record.ValueMultiplier);
			Byte(record.Flavor);
			Bool(record.Active);
		}

		public static uint Hash(uint hash, byte[] bytes, int start, int length)
		{
			for (int index = start; index < start + length; index++)
			{
				hash = unchecked((hash ^ bytes[index]) * HashPrime);
			}

			return hash;
		}
	}

	public ref struct FoodPacketReader
	{
		private readonly ReadOnlySpan<byte> _bytes;

		public FoodPacketReader(ReadOnlySpan<byte> bytes)
		{
			_bytes = bytes;
			Position = 0;
		}

		public int Position { get; private set; }

		public int Remaining => _bytes.Length - Position;

		public static bool IsSnapshotRequest(ReadOnlySpan<byte> packet)
		{
			return packet.Length == FoodPacketWriter.HeaderBytes &&
			       packet[0] == FoodPacketWriter.ProtocolVersion &&
			       packet[1] == (byte)FoodMessage.Request;
		}

		public byte Byte()
		{
			if (Remaining < 1)
			{
				throw new InvalidDataException("Truncated food packet.");
			}

			return _bytes[Position++];
		}

		public uint UInt32()
		{
			uint value = 0;
			for (int index = 0; index < sizeof(uint); index++)
			{
				value |= (uint)Byte() << (index * 8);
			}

			return value;
		}

		public ulong UInt64()
		{
			ulong value = 0;
			for (int index = 0; index < sizeof(ulong); index++)
			{
				value |= (ulong)Byte() << (index * 8);
			}

			return value;
		}

		public float Float()
		{
			float value = BitConverter.Int32BitsToSingle((int)UInt32());
			if (!float.IsFinite(value))
			{
				throw new InvalidDataException("Non-finite food value.");
			}

			return value;
		}
	}

	public readonly struct FoodEatEvent
	{
		public readonly Vector2 Position;
		public readonly float Size;
		public readonly byte Flavor;
		public readonly bool Golden;

		public FoodEatEvent(Vector2 position, float size, byte flavor, bool golden)
		{
			Position = position;
			Size = size;
			Flavor = flavor;
			Golden = golden;
		}
	}

	public sealed class FoodReplica
	{
		private const uint HashSeed = 2166136261;
		private const float MaximumRecordCapacity = 10f;
		private const float MinimumRecordValue = 1f;

		private readonly RecordUpdate[] _updates = new RecordUpdate[FoodPacketWriter.RecordsPerPacket];
		private readonly FoodEatEvent[] _effects = new FoodEatEvent[FoodPacketWriter.RecordsPerPacket];
		private FoodWorld _staging;
		private ulong _snapshotId;
		private ulong _stagingEpoch;
		private ulong _stagingRevision;
		private int _expectedRecords;
		private int _receivedRecords;
		private uint _snapshotHash;

		public FoodWorld World { get; private set; } = new(false, WorldBounds.Area);

		public ulong Epoch { get; private set; }

		public ulong Revision { get; private set; }

		public uint SnapshotProgress { get; private set; }

		public bool Ready { get; private set; }

		public bool NeedsSnapshot { get; private set; } = true;

		public event Action<FoodEatEvent> Eaten;

		public void Receive(byte[] bytes, int length)
		{
			try
			{
				Read(bytes, length);
			}
			catch (Exception error) when (error is InvalidDataException || error is OverflowException || error is ArgumentException)
			{
				NeedsSnapshot = true;
				_staging = null;
			}
		}

		private void Read(byte[] bytes, int length)
		{
			if (length > FoodPacketWriter.MaximumBytes)
			{
				throw new InvalidDataException("Food packet too large.");
			}

			FoodPacketReader reader = new(new ReadOnlySpan<byte>(bytes, 0, length));
			if (reader.Byte() != FoodPacketWriter.ProtocolVersion)
			{
				throw new InvalidDataException("Unsupported food protocol.");
			}

			FoodMessage type = (FoodMessage)reader.Byte();
			ulong epoch = reader.UInt64();
			ulong revision = reader.UInt64();
			if (epoch < Epoch)
			{
				return;
			}

			switch (type)
			{
				case FoodMessage.Begin:
					BeginSnapshot(reader, epoch, revision);
					break;
				case FoodMessage.Chunk:
				case FoodMessage.End:
					ReadSnapshotPart(bytes, length, reader, epoch, revision, type);
					break;
				case FoodMessage.Delta:
				case FoodMessage.Effects:
					ReadLiveUpdate(type, epoch, revision, reader);
					break;
				default:
					throw new InvalidDataException("Unknown food message.");
			}
		}

		private void BeginSnapshot(FoodPacketReader reader, ulong epoch, ulong revision)
		{
			ulong token = reader.UInt64();
			int count = checked((int)reader.UInt32());
			if (reader.Remaining != 0 || count > FoodWorld.MaximumRecords)
			{
				throw new InvalidDataException("Invalid food snapshot count.");
			}

			if (epoch == Epoch && (revision < Revision || token <= _snapshotId))
			{
				return;
			}

			_stagingEpoch = epoch;
			_stagingRevision = revision;
			_snapshotId = token;
			_expectedRecords = count;
			_receivedRecords = 0;
			_snapshotHash = HashSeed;
			_staging = new FoodWorld(false, WorldBounds.Area);
			NeedsSnapshot = true;
			SnapshotProgress++;
		}

		private void ReadSnapshotPart(byte[] bytes, int length, FoodPacketReader reader, ulong epoch, ulong revision,
			FoodMessage type)
		{
			ulong token = reader.UInt64();
			if (_staging == null || epoch != _stagingEpoch || revision != _stagingRevision || token != _snapshotId)
			{
				return;
			}

			if (type == FoodMessage.End)
			{
				CompleteSnapshot(reader, epoch, revision);

				return;
			}

			int offset = checked((int)reader.UInt32());
			if (offset != _receivedRecords)
			{
				throw new InvalidDataException("Food snapshot chunk gap.");
			}

			int count = reader.Byte();
			int start = reader.Position;
			ReadRecords(ref reader, count);
			if (_receivedRecords + count > _expectedRecords)
			{
				throw new InvalidDataException("Excess snapshot records.");
			}

			for (int index = 0; index < count; index++)
			{
				if (!_updates[index].Active)
				{
					throw new InvalidDataException("Inactive snapshot record.");
				}

				Apply(_staging, _updates[index]);
			}

			_snapshotHash = FoodPacketWriter.Hash(_snapshotHash, bytes, start, length - start);
			_receivedRecords += count;
			SnapshotProgress++;
		}

		private void CompleteSnapshot(FoodPacketReader reader, ulong epoch, ulong revision)
		{
			uint hash = reader.UInt32();
			bool complete = reader.Remaining == 0 &&
			                hash == _snapshotHash &&
			                _receivedRecords == _expectedRecords &&
			                _staging.ActiveCount == _expectedRecords;
			if (!complete)
			{
				throw new InvalidDataException("Incomplete food snapshot.");
			}

			World = _staging;
			_staging = null;
			Epoch = epoch;
			Revision = revision;
			Ready = true;
			NeedsSnapshot = false;
		}

		private void ReadLiveUpdate(FoodMessage type, ulong epoch, ulong revision, FoodPacketReader reader)
		{
			if (!Ready || epoch != Epoch)
			{
				NeedsSnapshot = true;

				return;
			}

			if (revision <= Revision)
			{
				return;
			}

			if (revision != Revision + 1)
			{
				NeedsSnapshot = true;

				return;
			}

			if (NeedsSnapshot)
			{
				return;
			}

			int items = reader.Byte();
			if (type == FoodMessage.Delta)
			{
				ReadRecords(ref reader, items);
				for (int index = 0; index < items; index++)
				{
					Apply(World, _updates[index]);
				}
			}
			else
			{
				ReadEffects(ref reader, items);
				for (int index = 0; index < items; index++)
				{
					Eaten?.Invoke(_effects[index]);
				}
			}

			Revision = revision;
		}

		private void ReadEffects(ref FoodPacketReader reader, int count)
		{
			if (count > _effects.Length)
			{
				throw new InvalidDataException("Excess eat effects.");
			}

			for (int index = 0; index < count; index++)
			{
				Vector2 position = new(reader.Float(), reader.Float());
				float size = reader.Float();
				byte flavor = reader.Byte();
				byte golden = reader.Byte();
				if (size <= 0 || golden > 1)
				{
					throw new InvalidDataException("Invalid eat effect.");
				}

				_effects[index] = new FoodEatEvent(position, size, flavor, golden != 0);
			}

			if (reader.Remaining != 0)
			{
				throw new InvalidDataException("Trailing food packet data.");
			}
		}

		private void ReadRecords(ref FoodPacketReader reader, int count)
		{
			if (count > _updates.Length || reader.Remaining != count * FoodPacketWriter.RecordBytes)
			{
				throw new InvalidDataException("Invalid food record count.");
			}

			for (int index = 0; index < count; index++)
			{
				ulong id = reader.UInt64();
				Vector2 position = new(reader.Float(), reader.Float());
				float capacity = reader.Float();
				float value = reader.Float();
				byte flavor = reader.Byte();
				byte active = reader.Byte();
				bool valid = FoodWorld.IsValidId(id) &&
				             capacity > 0f &&
				             capacity <= MaximumRecordCapacity &&
				             value >= MinimumRecordValue &&
				             active <= 1 &&
				             IsInsideWorld(position);
				if (!valid)
				{
					throw new InvalidDataException("Invalid food record.");
				}

				_updates[index] = new RecordUpdate
				{
					Id = id,
					Position = position,
					Capacity = capacity,
					Value = value,
					Flavor = flavor,
					Active = active != 0
				};
			}
		}

		private static bool IsInsideWorld(Vector2 position)
		{
			Rect area = WorldBounds.Area;

			return position.x >= area.xMin && position.x <= area.xMax && position.y >= area.yMin && position.y <= area.yMax;
		}

		private static void Apply(FoodWorld world, RecordUpdate update)
		{
			world.ApplyVisual(update.Id, update.Position, update.Capacity, update.Value, update.Flavor, update.Active);
		}

		private struct RecordUpdate
		{
			public ulong Id;
			public Vector2 Position;
			public float Capacity;
			public float Value;
			public byte Flavor;
			public bool Active;
		}
	}
}
