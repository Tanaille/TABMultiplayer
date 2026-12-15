using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using DXVision;
using TABMP.Game;

namespace TABMP.Sim;

/// <summary>
/// The per-tick state checksum the players compare to detect a desync. It hashes (FNV-1a, 64-bit) every shared unit's
/// id, type and exact position (the float's bits), in id order, plus the "globals": the next sim id and the colony's
/// public numbers (ZXLevelState properties: resources, production, counters). The colony's private fields and the
/// zombie noise grid are recorded with each snapshot for the desync report but not hashed.
/// The last 12 snapshots are kept, so a late-arriving checksum can still be compared and reported.
/// </summary>
public static class Checksum
{
	/// <summary>One entity in a snapshot: id, type hash and position bits (Extra is unused, always 0).</summary>
	public struct Row
	{
		public ulong Id;

		public int Type;

		public uint X;

		public uint Y;

		public int Extra;
	}

	/// <summary>One tick's checksum, its entity rows and its globals.</summary>
	public sealed class Snapshot
	{
		public long Tick;

		public ulong Hash;

		/// <summary>The rows, in a buffer that may be longer than <see cref="Count"/> (buffers are reused).</summary>
		public Row[] Buf;

		public int Count;

		private Row[] _rows;

		public long[] Globals;

		public Row[] Rows
		{
			get
			{
				if (_rows == null)
				{
					Row[] array = new Row[Count];
					if (Count > 0)
					{
						Array.Copy(Buf, array, Count);
					}
					_rows = array;
				}
				return _rows;
			}
			set
			{
				_rows = value;
				Buf = value;
				Count = ((value != null) ? value.Length : 0);
			}
		}

		/// <summary>Detaches the reusable buffer (the snapshot keeps an exact copy if <see cref="Rows"/> was read) and returns it for reuse.</summary>
		internal Row[] Release()
		{
			Row[] buf = Buf;
			if (buf == _rows)
			{
				return null;
			}
			Buf = _rows;
			Row[] rows = _rows;
			Count = ((rows != null) ? rows.Length : 0);
			return buf;
		}
	}

	private sealed class ById : IComparer<Row>
	{
		public int Compare(Row a, Row b)
		{
			return a.Id.CompareTo(b.Id);
		}
	}

	private static readonly ById _byId = new ById();

	/// <summary>Row buffers for reuse (a 9k-unit map makes a 300 KB buffer every tick otherwise).</summary>
	private static readonly Stack<Row[]> _free = new Stack<Row[]>();

	private static readonly Dictionary<long, Snapshot> _recent = new Dictionary<long, Snapshot>();

	private static readonly Queue<long> _order = new Queue<long>();

	private static readonly Dictionary<Type, int> _typeHash = new Dictionary<Type, int>();

	private static readonly Dictionary<int, string> _typeNames = new Dictionary<int, string>();

	private static PropertyInfo[] _resourceProps;

	private static HashSet<string> _clockFields;

	/// <summary>
	/// 0.20.2 (issue #4): the level state's fields that hold real-clock or platform bookkeeping (the backing fields of its
	/// properties named ...Paused..., ...Steam..., ...Time..., ...Seconds...): TotalTimePausedSeconds grows on the PC
	/// where the pause button was pressed, by its wall-clock length. The globals leave them out; so must the other
	/// players' colony states (<see cref="TABMP.MP.Colonies.ExtraHash"/>).
	/// </summary>
	public static HashSet<string> ClockFields(Type levelState)
	{
		HashSet<string> set = _clockFields;
		if (set != null)
		{
			return set;
		}
		set = new HashSet<string>();
		string[] skip = new string[4] { "Paused", "Steam", "Time", "Seconds" };
		foreach (PropertyInfo item in from p in levelState.GetProperties(BindingFlags.Instance | BindingFlags.Public)
			where skip.Any((string k) => p.Name.Contains(k))
			select p)
		{
			try
			{
				byte[] array = item.GetGetMethod(nonPublic: true)?.GetMethodBody()?.GetILAsByteArray();
				if (array != null && array.Length >= 7 && array[0] == 2 && array[1] == 123)
				{
					FieldInfo fieldInfo = item.GetGetMethod(nonPublic: true).Module.ResolveField(BitConverter.ToInt32(array, 2));
					if (fieldInfo != null)
					{
						set.Add(fieldInfo.Name);
					}
				}
			}
			catch
			{
			}
		}
		_clockFields = set;
		return set;
	}

	private static FieldInfo[] _privateFields;

	/// <summary>How many of the globals go into the hash: the next id and the public numbers.</summary>
	public static int HashedGlobals = int.MaxValue;

	private static PropertyInfo _activity;

	/// <summary>The names of the globals, for reports ("Wood: host 1009, client 999").</summary>
	public static string[] GlobalNames = new string[0];

	private const int FillChunk = 4096;

	private static Row[][] _chunkRows = new Row[0][];

	private static int[] _chunkN = new int[0];

	private static List<DXEntity> _fillList;

	// The multi-core simulation fills the rows in 4096-entity chunks on worker threads.
	private static readonly Action<int> _fillChunk = delegate(int ci)
	{
		List<DXEntity> fillList = _fillList;
		int num = ci * 4096;
		int num2 = Math.Min(fillList.Count, num + 4096);
		Row[] array = _chunkRows[ci] ?? (_chunkRows[ci] = new Row[4096]);
		int num3 = 0;
		Type type = null;
		int type2 = 0;
		for (int i = num; i < num2; i++)
		{
			DXEntity dXEntity = fillList[i];
			if (dXEntity != null && !dXEntity.Disposed && !IsLocal(dXEntity) && Hud.ZXEntityType.IsInstanceOfType(dXEntity))
			{
				PointF position = dXEntity.Position;
				Type type3 = dXEntity.GetType();
				if ((object)type3 != type)
				{
					type = type3;
					type2 = TypeHash(type3);
				}
				array[num3].Id = dXEntity.ID;
				array[num3].Type = type2;
				array[num3].X = Bits(position.X);
				array[num3].Y = Bits(position.Y);
				array[num3].Extra = 0;
				num3++;
			}
		}
		_chunkN[ci] = num3;
	};

	/// <summary>A float's raw bits: positions are compared exactly, not rounded.</summary>
	private unsafe static uint Bits(float f)
	{
		return *(uint*)(&f);
	}

	/// <summary>ZXLevelState.LayerActivity: the noise grid (building, fighting) that draws zombies.</summary>
	public static int[,] Activity(object ls)
	{
		if (ls == null)
		{
			return null;
		}
		if (_activity == null)
		{
			_activity = ls.GetType().GetProperty("LayerActivity", BindingFlags.Instance | BindingFlags.Public);
		}
		try
		{
			return _activity?.GetValue(ls) as int[,];
		}
		catch
		{
			return null;
		}
	}

	private static ulong ActivityHash(object ls)
	{
		int[,] array = Activity(ls);
		if (array == null)
		{
			return 0uL;
		}
		ulong num = 1469598103934665603uL;
		int[,] array2 = array;
		foreach (int num2 in array2)
		{
			num = (num ^ (uint)num2) * 1099511628211L;
		}
		return num;
	}

	/// <summary>A type's hash from its decompiled name (the same on GOG and Steam); the names are kept for reports.</summary>
	private static int TypeHash(Type t)
	{
		lock (_typeHash)
		{
			if (_typeHash.TryGetValue(t, out var value))
			{
				return value;
			}
			value = StableHash(G.NeutralTypeName(t));   // 0.14.0: was t.FullName (differs between the builds for obfuscated types)
			_typeHash[t] = value;
			_typeNames[value] = ReadableName(t);
			return value;
		}
	}

	private static string ReadableName(Type t)
	{
		return G.ReadableTypeName(t) ?? t.FullName;
	}

	/// <summary>FNV-1a of a string: stable across runs and machines (string.GetHashCode isn't).</summary>
	public static int StableHash(string s)
	{
		int num = -2128831035;
		foreach (char c in s)
		{
			num ^= c;
			num *= 16777619;
		}
		return num;
	}

	/// <summary>An entity only this PC has (see <see cref="SimContext.IsPrivate"/>).</summary>
	private static bool IsLocal(DXEntity e)
	{
		return SimContext.IsPrivate(e.ID);
	}

	private static int FillParallel(List<DXEntity> list, ref Row[] buf)
	{
		int num = (list.Count + 4096 - 1) / 4096;
		if (_chunkRows.Length < num)
		{
			Array.Resize(ref _chunkRows, num);
			Array.Resize(ref _chunkN, num);
		}
		_fillList = list;
		try
		{
			TilePhase.ParallelFor(num, _fillChunk, TilePhase.Threads);
		}
		finally
		{
			_fillList = null;
		}
		int num2 = 0;
		for (int i = 0; i < num; i++)
		{
			num2 += _chunkN[i];
		}
		if (buf.Length < num2)
		{
			buf = new Row[num2 + 1024];
		}
		int num3 = 0;
		for (int j = 0; j < num; j++)
		{
			Array.Copy(_chunkRows[j], 0, buf, num3, _chunkN[j]);
			num3 += _chunkN[j];
		}
		return num3;
	}

	/// <summary>Takes the checksum of the current state as tick <paramref name="tick"/>'s and keeps it with the recent ones.</summary>
	public static Snapshot Take(long tick)
	{
		DXGame current = DXGame.Current;
		List<DXEntity> list = Engine.Entities(current);
		Row[] array = null;
		lock (_recent)
		{
			if (_free.Count > 0)
			{
				array = _free.Pop();
			}
		}
		if (array == null)
		{
			array = new Row[Math.Max(4096, list.Count / 3)];
		}
		int num = 0;
		Type type = null;
		int type2 = 0;
		if (TilePhase.Threads > 0 && Driver.InTick && list.Count > 8192)
		{
			num = FillParallel(list, ref array);
		}
		else
		{
			for (int i = 0; i < list.Count; i++)
			{
				DXEntity dXEntity = list[i];
				if (dXEntity != null && !dXEntity.Disposed && !IsLocal(dXEntity) && Hud.ZXEntityType.IsInstanceOfType(dXEntity))
				{
					PointF position = dXEntity.Position;
					Type type3 = dXEntity.GetType();
					if ((object)type3 != type)
					{
						type = type3;
						type2 = TypeHash(type3);
					}
					if (num == array.Length)
					{
						Array.Resize(ref array, array.Length * 2);
					}
					array[num].Id = dXEntity.ID;
					array[num].Type = type2;
					array[num].X = Bits(position.X);
					array[num].Y = Bits(position.Y);
					array[num].Extra = 0;
					num++;
				}
			}
		}
		Array.Sort(array, 0, num, _byId);
		long[] array2 = Globals();
		ulong num2 = 1469598103934665603uL;
		for (int j = 0; j < num; j++)
		{
			num2 = (num2 ^ array[j].Id) * 1099511628211L;
			num2 = (num2 ^ (uint)array[j].Type) * 1099511628211L;
			num2 = (num2 ^ array[j].X) * 1099511628211L;
			num2 = (num2 ^ array[j].Y) * 1099511628211L;
		}
		for (int k = 0; k < array2.Length && k < HashedGlobals; k++)
		{
			num2 = (num2 ^ (ulong)array2[k]) * 1099511628211L;
		}
		if (TABMP.MP.Ownership.On)
		{
			// mc14: who owns what is game state too
			num2 = (num2 ^ TABMP.MP.Ownership.Hash) * 1099511628211L;
		}
		if (TABMP.MP.Colonies.On)
		{
			num2 = (num2 ^ TABMP.MP.Colonies.ExtraHash()) * 1099511628211L;
		}
		Snapshot snapshot = new Snapshot
		{
			Tick = tick,
			Hash = num2,
			Buf = array,
			Count = num,
			Globals = array2
		};
		lock (_recent)
		{
			if (_recent.TryGetValue(tick, out var value))
			{
				Row[] array3 = value.Release();
				if (array3 != null && _free.Count < 16)
				{
					_free.Push(array3);
				}
			}
			_recent[tick] = snapshot;
			_order.Enqueue(tick);
			while (_order.Count > 12)
			{
				long num3 = _order.Dequeue();
				if (num3 != tick && _recent.TryGetValue(num3, out var value2))
				{
					_recent.Remove(num3);
					Row[] array4 = value2.Release();
					if (array4 != null && _free.Count < 16)
					{
						_free.Push(array4);
					}
				}
			}
			return snapshot;
		}
	}

	/// <summary>
	/// The globals, in a fixed order: next id, the level state's public numeric properties by name, its private numeric
	/// fields by name, then the noise grid's hash. Floats are taken as bits.
	/// </summary>
	private static long[] Globals()
	{
		List<long> list = new List<long> { SimContext.NextId };
		// mc15: player 0's colony state, whichever PC this is (the others' are in Colonies.ExtraHash)
		int savedActing = TABMP.MP.Ownership.Enter(0);
		try
		{
			object obj = Hud.LevelState();
			if (obj != null)
			{
				if (_resourceProps == null)
				{
					// Properties about the real clock or the platform, not the game state; their backing fields are found from the
					// getter's IL (ldarg.0; ldfld) and left out of the private fields too.
					string[] skip = new string[4] { "Paused", "Steam", "Time", "Seconds" };
					_resourceProps = (from p in obj.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public)
						where p.GetIndexParameters().Length == 0 && p.CanRead && (p.PropertyType == typeof(int) || p.PropertyType == typeof(long) || p.PropertyType == typeof(float) || p.PropertyType == typeof(double) || p.PropertyType == typeof(bool)) && !skip.Any((string k) => p.Name.Contains(k)) && !p.Name.StartsWith("#")
						select p).OrderBy((PropertyInfo p) => p.Name, StringComparer.Ordinal).ToArray();
					HashSet<string> backing = new HashSet<string>(_resourceProps.Select((PropertyInfo p) => "<" + p.Name + ">k__BackingField"));
					foreach (PropertyInfo item in from p in obj.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public)
						where skip.Any((string k) => p.Name.Contains(k))
						select p)
					{
						try
						{
							byte[] array = item.GetGetMethod(nonPublic: true)?.GetMethodBody()?.GetILAsByteArray();
							if (array != null && array.Length >= 7 && array[0] == 2 && array[1] == 123)
							{
								FieldInfo fieldInfo = item.GetGetMethod(nonPublic: true).Module.ResolveField(BitConverter.ToInt32(array, 2));
								if (fieldInfo != null)
								{
									backing.Add(fieldInfo.Name);
									Log.Info("Checksum: " + item.Name + " (field " + G.ReadableFieldName("ZX.ZXLevelState", fieldInfo.Name) + ") is wall-clock bookkeeping, not hashed");
								}
							}
						}
						catch
						{
						}
					}
					_privateFields = (from f in obj.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
						where (f.FieldType == typeof(int) || f.FieldType == typeof(long) || f.FieldType == typeof(float) || f.FieldType == typeof(double) || f.FieldType == typeof(bool)) && !backing.Contains(f.Name)
						select f).OrderBy((FieldInfo f) => G.NeutralTypeName(f.DeclaringType) + "::" + G.NeutralFieldName(f), StringComparer.Ordinal).ToArray();   // 0.14.0: build-neutral order (was the obfuscated name)
					HashedGlobals = 1 + _resourceProps.Length;
					GlobalNames = new string[1] { "NextId" }.Concat(_resourceProps.Select((PropertyInfo p) => p.Name)).Concat(_privateFields.Select((FieldInfo f) => "field " + G.FieldLabel(f))).Concat(new string[1] { "LayerActivity (zombie-attracting noise grid, hash)" })
						.ToArray();
					Log.Info($"Checksum globals ({GlobalNames.Length}): " + string.Join(",", GlobalNames));
				}
				PropertyInfo[] resourceProps = _resourceProps;
				foreach (PropertyInfo propertyInfo in resourceProps)
				{
					try
					{
						object value = propertyInfo.GetValue(obj);
						list.Add((value is float value2) ? BitConverter.ToInt32(BitConverter.GetBytes(value2), 0) : ((value is double value3) ? BitConverter.DoubleToInt64Bits(value3) : ((value is bool flag) ? (flag ? 1 : 0) : Convert.ToInt64(value))));
					}
					catch
					{
						list.Add(-1L);
					}
				}
				FieldInfo[] privateFields = _privateFields;
				foreach (FieldInfo fieldInfo2 in privateFields)
				{
					try
					{
						object value4 = fieldInfo2.GetValue(obj);
						list.Add((value4 is float value5) ? BitConverter.ToInt32(BitConverter.GetBytes(value5), 0) : ((value4 is double value6) ? BitConverter.DoubleToInt64Bits(value6) : ((value4 is bool flag2) ? (flag2 ? 1 : 0) : Convert.ToInt64(value4))));
					}
					catch
					{
						list.Add(-1L);
					}
				}
				list.Add((long)ActivityHash(obj));
			}
		}
		catch
		{
		}
		finally
		{
			TABMP.MP.Ownership.Restore(savedActing);
		}
		return list.ToArray();
	}

	public static Dictionary<int, string> TypeNames()
	{
		lock (_typeHash)
		{
			return new Dictionary<int, string>(_typeNames);
		}
	}

	/// <summary>A recent snapshot, or null if it is no longer kept.</summary>
	public static Snapshot Get(long tick)
	{
		lock (_recent)
		{
			Snapshot value;
			return _recent.TryGetValue(tick, out value) ? value : null;
		}
	}

	public static void Clear()
	{
		lock (_recent)
		{
			_recent.Clear();
			_order.Clear();
			_free.Clear();
		}
	}

	/// <summary>A snapshot as bytes (sent with a desync report, kept in snaps.bin).</summary>
	public static byte[] Serialize(Snapshot s)
	{
		using MemoryStream memoryStream = new MemoryStream();
		using BinaryWriter binaryWriter = new BinaryWriter(memoryStream);
		binaryWriter.Write(s.Tick);
		binaryWriter.Write(s.Hash);
		binaryWriter.Write(s.Globals.Length);
		long[] globals = s.Globals;
		foreach (long value in globals)
		{
			binaryWriter.Write(value);
		}
		binaryWriter.Write(s.Count);
		for (int j = 0; j < s.Count; j++)
		{
			Row row = s.Buf[j];
			binaryWriter.Write(row.Id);
			binaryWriter.Write(row.Type);
			binaryWriter.Write(row.X);
			binaryWriter.Write(row.Y);
		}
		binaryWriter.Flush();
		return memoryStream.ToArray();
	}

	public static Snapshot Deserialize(byte[] b)
	{
		BinaryReader binaryReader = new BinaryReader(new MemoryStream(b));
		Snapshot snapshot = new Snapshot
		{
			Tick = binaryReader.ReadInt64(),
			Hash = binaryReader.ReadUInt64()
		};
		snapshot.Globals = new long[binaryReader.ReadInt32()];
		for (int i = 0; i < snapshot.Globals.Length; i++)
		{
			snapshot.Globals[i] = binaryReader.ReadInt64();
		}
		Row[] array2 = (snapshot.Rows = new Row[binaryReader.ReadInt32()]);
		for (int j = 0; j < array2.Length; j++)
		{
			array2[j] = new Row
			{
				Id = binaryReader.ReadUInt64(),
				Type = binaryReader.ReadInt32(),
				X = binaryReader.ReadUInt32(),
				Y = binaryReader.ReadUInt32()
			};
		}
		return snapshot;
	}

	private static string TName(int h)
	{
		lock (_typeHash)
		{
			string value;
			return _typeNames.TryGetValue(h, out value) ? value : h.ToString("X8");
		}
	}

	private static float F(uint bits)
	{
		return BitConverter.ToSingle(BitConverter.GetBytes(bits), 0);
	}

	/// <summary>How two snapshots of the same tick differ (for logs; see also RunFiles.DiffSnaps).</summary>
	public static string Diff(Snapshot mine, Snapshot theirs, int max = 60)
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine($"DESYNC at tick {mine.Tick}: mine {mine.Rows.Length} entities hash {mine.Hash:X16}, theirs {theirs.Rows.Length} hash {theirs.Hash:X16}");
		stringBuilder.AppendLine("globals mine:   " + string.Join(",", mine.Globals));
		stringBuilder.AppendLine("globals theirs: " + string.Join(",", theirs.Globals));
		Dictionary<ulong, Row> dictionary = mine.Rows.ToDictionary((Row r) => r.Id);
		Dictionary<ulong, Row> dictionary2 = theirs.Rows.ToDictionary((Row r) => r.Id);
		int num = 0;
		Dictionary<string, int> dictionary3 = new Dictionary<string, int>();
		Row[] rows = mine.Rows;
		for (int i = 0; i < rows.Length; i++)
		{
			Row row = rows[i];
			if (!dictionary2.TryGetValue(row.Id, out var value))
			{
				Count(dictionary3, "only-mine " + TName(row.Type));
				if (num++ < max)
				{
					stringBuilder.AppendLine($"  only mine:   {row.Id:X16} {TName(row.Type)} ({F(row.X):0.###},{F(row.Y):0.###})");
				}
			}
			else if (value.X != row.X || value.Y != row.Y || value.Type != row.Type)
			{
				Count(dictionary3, "moved " + TName(row.Type));
				if (num++ < max)
				{
					stringBuilder.AppendLine($"  differs:     {row.Id:X16} {TName(row.Type)} mine ({F(row.X):0.###},{F(row.Y):0.###}) theirs ({F(value.X):0.###},{F(value.Y):0.###})");
				}
			}
		}
		rows = theirs.Rows;
		for (int i = 0; i < rows.Length; i++)
		{
			Row row2 = rows[i];
			if (!dictionary.ContainsKey(row2.Id))
			{
				Count(dictionary3, "only-theirs " + TName(row2.Type));
				if (num++ < max)
				{
					stringBuilder.AppendLine($"  only theirs: {row2.Id:X16} {TName(row2.Type)} ({F(row2.X):0.###},{F(row2.Y):0.###})");
				}
			}
		}
		stringBuilder.AppendLine("summary: " + string.Join("; ", from k in dictionary3
			orderby k.Value descending
			select k.Key + " x" + k.Value));
		return stringBuilder.ToString();
	}

	/// <summary>The ids of the entities that differ between two snapshots (or are only in one).</summary>
	public static HashSet<ulong> DiffIds(Snapshot mine, Snapshot theirs)
	{
		Dictionary<ulong, Row> dictionary = mine.Rows.ToDictionary((Row r) => r.Id);
		Dictionary<ulong, Row> dictionary2 = theirs.Rows.ToDictionary((Row r) => r.Id);
		HashSet<ulong> hashSet = new HashSet<ulong>();
		Row[] rows = mine.Rows;
		for (int i = 0; i < rows.Length; i++)
		{
			Row row = rows[i];
			if (!dictionary2.TryGetValue(row.Id, out var value) || value.X != row.X || value.Y != row.Y || value.Type != row.Type)
			{
				hashSet.Add(row.Id);
			}
		}
		rows = theirs.Rows;
		for (int i = 0; i < rows.Length; i++)
		{
			Row row2 = rows[i];
			if (!dictionary.ContainsKey(row2.Id))
			{
				hashSet.Add(row2.Id);
			}
		}
		return hashSet;
	}

	private static void Count(Dictionary<string, int> d, string k)
	{
		d.TryGetValue(k, out var value);
		d[k] = value + 1;
	}
}
