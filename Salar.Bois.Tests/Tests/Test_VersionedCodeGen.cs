using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Salar.BinaryBuffers;
using Salar.Bois.Generator;
using Salar.Bois.NetFx.Tests.CodeGenFixtures;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Xunit;
using Scenarios = Salar.Bois.NetFx.Tests.CodeGenFixtures.VersionedScenariosBois;

#nullable disable

namespace Salar.Bois.NetFx.Tests.Tests;

/// <summary>
/// Versioned types ([BoisContract(Versioned = true)]) in the source generator. Every scenario runs four ways, runtime to
/// runtime, generator to generator, runtime to generator and generator to runtime, on every kind of reader and
/// writer, and checks both serializers write exactly the same bytes.
/// </summary>
public class Test_VersionedCodeGen
{
	#region Harness

	private static readonly BoisSerializer Runtime = new() { Encoding = Encoding.UTF8 };

	private sealed class NonSeekableStream(Stream inner) : Stream
	{
		public override bool CanRead => inner.CanRead;
		public override bool CanSeek => false;
		public override bool CanWrite => inner.CanWrite;
		public override long Length => throw new NotSupportedException();
		public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
		public override void Flush() => inner.Flush();
		public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
		public override int ReadByte() => inner.ReadByte();
		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
		public override void SetLength(long value) => throw new NotSupportedException();
		public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);
	}

	private delegate void SpanWriter<T>(T value, Span<byte> output);

	private delegate T SpanReader<T>(ReadOnlySpan<byte> source);

	/// <summary>The generated writers and readers of one root type.</summary>
	private sealed record Gen<T>(
		Action<T, Stream> Write, Action<T, byte[], int, int> WriteArray, SpanWriter<T> WriteSpan,
		Func<Stream, T> Read, Func<byte[], T> ReadArray, SpanReader<T> ReadSpan);

	private static readonly Gen<VcCustomerV1> CustomerV1 = new(
		Scenarios.WriteCustomerV1, Scenarios.WriteCustomerV1, Scenarios.WriteCustomerV1,
		Scenarios.ReadCustomerV1, Scenarios.ReadCustomerV1, Scenarios.ReadCustomerV1);
	private static readonly Gen<VcCustomerV2> CustomerV2 = new(
		Scenarios.WriteCustomerV2, Scenarios.WriteCustomerV2, Scenarios.WriteCustomerV2,
		Scenarios.ReadCustomerV2, Scenarios.ReadCustomerV2, Scenarios.ReadCustomerV2);
	private static readonly Gen<VcCustomerV3> CustomerV3 = new(
		Scenarios.WriteCustomerV3, Scenarios.WriteCustomerV3, Scenarios.WriteCustomerV3,
		Scenarios.ReadCustomerV3, Scenarios.ReadCustomerV3, Scenarios.ReadCustomerV3);
	private static readonly Gen<VcCustomerV3Typed> CustomerV3Typed = new(
		Scenarios.WriteCustomerV3Typed, Scenarios.WriteCustomerV3Typed, Scenarios.WriteCustomerV3Typed,
		Scenarios.ReadCustomerV3Typed, Scenarios.ReadCustomerV3Typed, Scenarios.ReadCustomerV3Typed);
	private static readonly Gen<List<VcAddress>> Addresses = new(
		Scenarios.WriteAddresses, Scenarios.WriteAddresses, Scenarios.WriteAddresses,
		Scenarios.ReadAddresses, Scenarios.ReadAddresses, Scenarios.ReadAddresses);
	private static readonly Gen<VcLegacyCustomer> LegacyCustomer = new(
		Scenarios.WriteLegacyCustomer, Scenarios.WriteLegacyCustomer, Scenarios.WriteLegacyCustomer,
		Scenarios.ReadLegacyCustomer, Scenarios.ReadLegacyCustomer, Scenarios.ReadLegacyCustomer);
	private static readonly Gen<VcPlainOuter> PlainOuter = new(
		Scenarios.WritePlainOuter, Scenarios.WritePlainOuter, Scenarios.WritePlainOuter,
		Scenarios.ReadPlainOuter, Scenarios.ReadPlainOuter, Scenarios.ReadPlainOuter);
	private static readonly Gen<VcPlainOuterOld> PlainOuterOld = new(
		Scenarios.WritePlainOuterOld, Scenarios.WritePlainOuterOld, Scenarios.WritePlainOuterOld,
		Scenarios.ReadPlainOuterOld, Scenarios.ReadPlainOuterOld, Scenarios.ReadPlainOuterOld);
	private static readonly Gen<VcOrder> Order = new(
		Scenarios.WriteOrder, Scenarios.WriteOrder, Scenarios.WriteOrder,
		Scenarios.ReadOrder, Scenarios.ReadOrder, Scenarios.ReadOrder);
	private static readonly Gen<VcDeep> Deep = new(
		Scenarios.WriteDeep, Scenarios.WriteDeep, Scenarios.WriteDeep,
		Scenarios.ReadDeep, Scenarios.ReadDeep, Scenarios.ReadDeep);
	private static readonly Gen<VcNestOnce> NestOnce = new(
		Scenarios.WriteNestOnce, Scenarios.WriteNestOnce, Scenarios.WriteNestOnce,
		Scenarios.ReadNestOnce, Scenarios.ReadNestOnce, Scenarios.ReadNestOnce);
	private static readonly Gen<VcNestTwice> NestTwice = new(
		Scenarios.WriteNestTwice, Scenarios.WriteNestTwice, Scenarios.WriteNestTwice,
		Scenarios.ReadNestTwice, Scenarios.ReadNestTwice, Scenarios.ReadNestTwice);
	private static readonly Gen<VcHolder> Holder = new(
		Scenarios.WriteHolder, Scenarios.WriteHolder, Scenarios.WriteHolder,
		Scenarios.ReadHolder, Scenarios.ReadHolder, Scenarios.ReadHolder);
	private static readonly Gen<VcBagV1> BagV1 = new(
		Scenarios.WriteBagV1, Scenarios.WriteBagV1, Scenarios.WriteBagV1,
		Scenarios.ReadBagV1, Scenarios.ReadBagV1, Scenarios.ReadBagV1);
	private static readonly Gen<VcBagV2> BagV2 = new(
		Scenarios.WriteBagV2, Scenarios.WriteBagV2, Scenarios.WriteBagV2,
		Scenarios.ReadBagV2, Scenarios.ReadBagV2, Scenarios.ReadBagV2);
	private static readonly Gen<VcPoint> Point = new(
		Scenarios.WritePoint, Scenarios.WritePoint, Scenarios.WritePoint,
		Scenarios.ReadPoint, Scenarios.ReadPoint, Scenarios.ReadPoint);
	private static readonly Gen<VcShape> Shape = new(
		Scenarios.WriteShape, Scenarios.WriteShape, Scenarios.WriteShape,
		Scenarios.ReadShape, Scenarios.ReadShape, Scenarios.ReadShape);
	private static readonly Gen<VcCornerV1> CornerV1 = new(
		Scenarios.WriteCornerV1, Scenarios.WriteCornerV1, Scenarios.WriteCornerV1,
		Scenarios.ReadCornerV1, Scenarios.ReadCornerV1, Scenarios.ReadCornerV1);
	private static readonly Gen<VcCornerV2> CornerV2 = new(
		Scenarios.WriteCornerV2, Scenarios.WriteCornerV2, Scenarios.WriteCornerV2,
		Scenarios.ReadCornerV2, Scenarios.ReadCornerV2, Scenarios.ReadCornerV2);
	private static readonly Gen<VcNode> Node = new(
		Scenarios.WriteNode, Scenarios.WriteNode, Scenarios.WriteNode,
		Scenarios.ReadNode, Scenarios.ReadNode, Scenarios.ReadNode);
	private static readonly Gen<VcSelf> Self = new(
		Scenarios.WriteSelf, Scenarios.WriteSelf, Scenarios.WriteSelf,
		Scenarios.ReadSelf, Scenarios.ReadSelf, Scenarios.ReadSelf);
	private static readonly Gen<VcPingA> Ping = new(
		Scenarios.WritePing, Scenarios.WritePing, Scenarios.WritePing,
		Scenarios.ReadPing, Scenarios.ReadPing, Scenarios.ReadPing);
	private static readonly Gen<VcVPingA> VPing = new(
		Scenarios.WriteVPing, Scenarios.WriteVPing, Scenarios.WriteVPing,
		Scenarios.ReadVPing, Scenarios.ReadVPing, Scenarios.ReadVPing);
	private static readonly Gen<VcDerived> Derived = new(
		Scenarios.WriteDerived, Scenarios.WriteDerived, Scenarios.WriteDerived,
		Scenarios.ReadDerived, Scenarios.ReadDerived, Scenarios.ReadDerived);
	private static readonly Gen<VcLegacyDerived> LegacyDerived = new(
		Scenarios.WriteLegacyDerived, Scenarios.WriteLegacyDerived, Scenarios.WriteLegacyDerived,
		Scenarios.ReadLegacyDerived, Scenarios.ReadLegacyDerived, Scenarios.ReadLegacyDerived);
	private static readonly Gen<VcLegacyDerivedHolder> LegacyDerivedHolder = new(
		Scenarios.WriteLegacyDerivedHolder, Scenarios.WriteLegacyDerivedHolder, Scenarios.WriteLegacyDerivedHolder,
		Scenarios.ReadLegacyDerivedHolder, Scenarios.ReadLegacyDerivedHolder, Scenarios.ReadLegacyDerivedHolder);
	private static readonly Gen<VcDerivedHolder> DerivedHolder = new(
		Scenarios.WriteDerivedHolder, Scenarios.WriteDerivedHolder, Scenarios.WriteDerivedHolder,
		Scenarios.ReadDerivedHolder, Scenarios.ReadDerivedHolder, Scenarios.ReadDerivedHolder);
	private static readonly Gen<VcDerivedHolderRemoved> DerivedHolderRemoved = new(
		Scenarios.WriteDerivedHolderRemoved, Scenarios.WriteDerivedHolderRemoved, Scenarios.WriteDerivedHolderRemoved,
		Scenarios.ReadDerivedHolderRemoved, Scenarios.ReadDerivedHolderRemoved, Scenarios.ReadDerivedHolderRemoved);
	private static readonly Gen<VcChainC> ChainC = new(
		Scenarios.WriteChainC, Scenarios.WriteChainC, Scenarios.WriteChainC,
		Scenarios.ReadChainC, Scenarios.ReadChainC, Scenarios.ReadChainC);
	private static readonly Gen<VcChainB> ChainB = new(
		Scenarios.WriteChainB, Scenarios.WriteChainB, Scenarios.WriteChainB,
		Scenarios.ReadChainB, Scenarios.ReadChainB, Scenarios.ReadChainB);
	private static readonly Gen<VcOnEmptyBase> OnEmptyBase = new(
		Scenarios.WriteOnEmptyBase, Scenarios.WriteOnEmptyBase, Scenarios.WriteOnEmptyBase,
		Scenarios.ReadOnEmptyBase, Scenarios.ReadOnEmptyBase, Scenarios.ReadOnEmptyBase);
	private static readonly Gen<VcOverride> Override = new(
		Scenarios.WriteOverride, Scenarios.WriteOverride, Scenarios.WriteOverride,
		Scenarios.ReadOverride, Scenarios.ReadOverride, Scenarios.ReadOverride);
	private static readonly Gen<VcHideDerived> HideDerived = new(
		Scenarios.WriteHideDerived, Scenarios.WriteHideDerived, Scenarios.WriteHideDerived,
		Scenarios.ReadHideDerived, Scenarios.ReadHideDerived, Scenarios.ReadHideDerived);
	private static readonly Gen<VcHideFieldDerived> HideFieldDerived = new(
		Scenarios.WriteHideFieldDerived, Scenarios.WriteHideFieldDerived, Scenarios.WriteHideFieldDerived,
		Scenarios.ReadHideFieldDerived, Scenarios.ReadHideFieldDerived, Scenarios.ReadHideFieldDerived);
	private static readonly Gen<VcHideGenericDerived> HideGenericDerived = new(
		Scenarios.WriteHideGenericDerived, Scenarios.WriteHideGenericDerived, Scenarios.WriteHideGenericDerived,
		Scenarios.ReadHideGenericDerived, Scenarios.ReadHideGenericDerived, Scenarios.ReadHideGenericDerived);
	private static readonly Gen<VcAllV1> AllV1 = new(
		Scenarios.WriteAllV1, Scenarios.WriteAllV1, Scenarios.WriteAllV1,
		Scenarios.ReadAllV1, Scenarios.ReadAllV1, Scenarios.ReadAllV1);
	private static readonly Gen<VcAllV2> AllV2 = new(
		Scenarios.WriteAllV2, Scenarios.WriteAllV2, Scenarios.WriteAllV2,
		Scenarios.ReadAllV2, Scenarios.ReadAllV2, Scenarios.ReadAllV2);
	private static readonly Gen<VcAccess> Access = new(
		Scenarios.WriteAccess, Scenarios.WriteAccess, Scenarios.WriteAccess,
		Scenarios.ReadAccess, Scenarios.ReadAccess, Scenarios.ReadAccess);
	private static readonly Gen<VcAccessMirror> AccessMirror = new(
		Scenarios.WriteAccessMirror, Scenarios.WriteAccessMirror, Scenarios.WriteAccessMirror,
		Scenarios.ReadAccessMirror, Scenarios.ReadAccessMirror, Scenarios.ReadAccessMirror);
	private static readonly Gen<VcAccessDerived> AccessDerived = new(
		Scenarios.WriteAccessDerived, Scenarios.WriteAccessDerived, Scenarios.WriteAccessDerived,
		Scenarios.ReadAccessDerived, Scenarios.ReadAccessDerived, Scenarios.ReadAccessDerived);
	private static readonly Gen<VcAccessStruct> AccessStruct = new(
		Scenarios.WriteAccessStruct, Scenarios.WriteAccessStruct, Scenarios.WriteAccessStruct,
		Scenarios.ReadAccessStruct, Scenarios.ReadAccessStruct, Scenarios.ReadAccessStruct);
	private static readonly Gen<VcAccessStructMirror> AccessStructMirror = new(
		Scenarios.WriteAccessStructMirror, Scenarios.WriteAccessStructMirror, Scenarios.WriteAccessStructMirror,
		Scenarios.ReadAccessStructMirror, Scenarios.ReadAccessStructMirror, Scenarios.ReadAccessStructMirror);
	private static readonly Gen<VcAccessStructHolder> AccessStructHolder = new(
		Scenarios.WriteAccessStructHolder, Scenarios.WriteAccessStructHolder, Scenarios.WriteAccessStructHolder,
		Scenarios.ReadAccessStructHolder, Scenarios.ReadAccessStructHolder, Scenarios.ReadAccessStructHolder);

	/// <summary>Writes with every kind of writer of both serializers.</summary>
	private static List<(string Name, byte[] Data)> WriteAll<T>(T value, Gen<T> gen)
	{
		var results = new List<(string, byte[])>();

		byte[] runtime = null;
		if (value is not null)
		{
			using var memory = new MemoryStream();
			Runtime.Serialize(value, memory);
			runtime = memory.ToArray();
			results.Add(("runtime stream", runtime));

			using var nonSeekable = new MemoryStream();
			Runtime.Serialize(value, new NonSeekableStream(nonSeekable));
			results.Add(("runtime non-seekable stream", nonSeekable.ToArray()));

			var array = new byte[runtime.Length + 3];
			Runtime.Serialize(value, array, 3, runtime.Length);
			results.Add(("runtime array", array.Skip(3).ToArray()));
		}

		using (var memory = new MemoryStream())
		{
			gen.Write(value, memory);
			results.Add(("generator stream", memory.ToArray()));
		}

		using (var memory = new MemoryStream())
		{
			gen.Write(value, new NonSeekableStream(memory));
			results.Add(("generator non-seekable stream", memory.ToArray()));
		}

		using (var memory = new MemoryStream())
		{
			// seekable, but not a MemoryStream
			using var buffered = new BufferedStream(memory);
			gen.Write(value, buffered);
			buffered.Flush();
			results.Add(("generator buffered stream", memory.ToArray()));
		}

		var size = results[^1].Item2.Length;
		var generated = new byte[size + 3];
		gen.WriteArray(value, generated, 3, size);
		results.Add(("generator array", generated.Skip(3).ToArray()));

		var span = new byte[size];
		gen.WriteSpan(value, span);
		results.Add(("generator span", span));

		return results;
	}

	/// <summary>Reads with every kind of reader of both serializers, and checks each leaves its reader at the end.</summary>
	private static List<(string Name, Func<byte[], T> Read)> Readers<T>(Gen<T> gen) =>
	[
		("runtime array", data => Runtime.Deserialize<T>(data, 0, data.Length)),
		("runtime stream", data => Runtime.Deserialize<T>(new MemoryStream(data))),
		("runtime non-seekable stream", data => ReadNonSeekable(data, stream => Runtime.Deserialize<T>(stream))),
		("runtime span", data =>
		{
			var reader = new BinarySpanBufferReader(data);
			var result = Runtime.Deserialize<T, BinarySpanBufferReader>(ref reader);
			Assert.Equal(data.Length, reader.Position);
			return result;
		}),
		("generator array", gen.ReadArray),
		("generator stream", data => gen.Read(new MemoryStream(data))),
		("generator non-seekable stream", data => ReadNonSeekable(data, gen.Read)),
		("generator span", data => gen.ReadSpan(data)),
	];

	private static T ReadNonSeekable<T>(byte[] data, Func<Stream, T> read)
	{
		var memory = new MemoryStream(data);
		var result = read(new NonSeekableStream(memory));
		Assert.Equal(data.Length, memory.Position);
		return result;
	}

	/// <summary>
	/// Writes <paramref name="value"/> with every writer, checks they all write the same bytes (and <paramref name="hex"/> if
	/// given), and reads them as <typeparamref name="TRead"/> with every reader, from the bytes of both serializers.
	/// </summary>
	private static byte[] Check<TWrite, TRead>(TWrite value, Gen<TWrite> writeGen, Gen<TRead> readGen, TRead expected, string hex = null)
	{
		var written = WriteAll(value, writeGen);
		var bytes = written[0].Data;
		foreach (var (name, data) in written)
			Assert.True(bytes.SequenceEqual(data),
				$"{name} wrote {Convert.ToHexString(data)}, but {written[0].Name} wrote {Convert.ToHexString(bytes)}.");
		if (hex != null)
			Assert.Equal(hex, Convert.ToHexString(bytes));

		// the bytes of each serializer, the runtime has none for a null root
		var writers = new[]
		{
			written.First(x => x.Name.StartsWith("generator")),
			written.First(x => x.Name.StartsWith("runtime") || value is null),
		};
		foreach (var writer in writers)
		{
			foreach (var (name, read) in Readers(readGen))
			{
				try
				{
					Assert.Equivalent(expected, read(writer.Data), strict: true);
				}
				catch (Exception ex)
				{
					throw new InvalidOperationException($"Reading bytes of the {writer.Name} with the {name} reader failed.", ex);
				}
			}
		}

		return bytes;
	}

	private static byte[] Check<T>(T value, Gen<T> gen, string hex = null) => Check(value, gen, gen, value, hex);

	/// <summary>Every reader of both serializers throws <typeparamref name="TException"/> for the data.</summary>
	private static void AssertAllThrow<T, TException>(byte[] data, Gen<T> gen, string messagePart = null, bool seekableOnly = false)
		where TException : Exception
	{
		foreach (var (name, read) in Readers(gen))
		{
			if (seekableOnly && name.Contains("non-seekable"))
				continue;

			var exception = Record.Exception(() => read(data));
			Assert.True(exception is TException, $"{name} reader threw {exception?.GetType().Name ?? "nothing"}: {exception?.Message}");
			if (messagePart != null)
				Assert.True(exception.Message.Contains(messagePart), $"{name}: {exception.Message}");
		}
	}

	private static byte[] Hex(string hex) => Convert.FromHexString(hex);

	#endregion

	#region Values

	private static VcAddress Address(string city = "Paris") => new() { City = city, Street = "Rue" };

	private static VcCustomerV2 FullCustomer() => new()
	{
		Id = 300,
		Name = "Ann",
		Address = Address(),
		Email = "ann@example.com",
		Tags = ["a", "b"],
	};

	private static VcAllV1 AllTypes() => new()
	{
		Int = -5, NullableLong = 1L << 40, String = "text ✓", Bytes = [1, 2, 3], Decimal = 12345.6789m, NullableDouble = 2.5, Float = 1.5f,
		Bool = true, Char = 'x', Guid = Guid.NewGuid(), NullableGuid = Guid.NewGuid(),
		DateTime = new DateTime(2024, 5, 6, 7, 8, 9, DateTimeKind.Utc),
		NullableDateTimeOffset = new DateTimeOffset(2024, 1, 2, 3, 4, 5, TimeSpan.FromHours(2)),
		TimeSpan = TimeSpan.FromMinutes(90), SmallEnum = VcSmallEnum.Two, NullableIntEnum = VcIntEnum.Big,
		IntList = [1, 100_000, -3], StringList = ["a", null, "ccc"], IntArray = [4, 5], Dictionary = new() { ["one"] = 1, ["two"] = 2 },
		Versioned = Address("X"), VersionedStruct = new VcPoint { X = 1, Y = 2 }, PlainStruct = new VcPlainStruct { A = 3, B = 4 },
		PlainClass = new VcPlainClass { Name = "plain", Value = 5 }, PlainClassList = [new VcPlainClass { Name = "p1", Value = 1 }],
		Uri = new Uri("https://example.com/a"), DateOnly = new DateOnly(2020, 2, 3), Short = -7, ULong = ulong.MaxValue, SByte = -8, Byte = 200,
		BoolList = [true, false], Headers = new NameValueCollection { { "k", "v" } },
		VersionedList = [Address("L1"), Address("L2")], VersionedDictionary = new() { ["d"] = Address("D") }, RemovedClass = Address("Gone"),
		Tail = 777,
	};

	#endregion

	#region Format

	[Fact]
	public void OrderExampleIsSixBytes()
	{
		// size 5, Id = 7, then null in slots 2 (reserved string), 3, 4 (reserved BoisSkip.Contract) and 5
		Check(new VcOrder { Id = 7 }, Order, "C50E40404040");
	}

	[Fact]
	public void SlotsAreTheSameBytesAsTodaysMembers()
	{
		var versioned = Check(new VcCustomerV1 { Id = 300, Name = "Ann", Address = new VcAddress { City = "X" } }, CustomerV1);
		var legacy = Check(new VcLegacyCustomer { Id = 300, Name = "Ann", Address = new VcLegacyAddress { City = "X" } }, LegacyCustomer);

		// a versioned object is today's object with the size in place of the member count
		Assert.Equal(legacy.Length, versioned.Length);
		Assert.Equal(0x83, legacy[0]);
		Assert.Equal(0xC0 | (versioned.Length - 1), versioned[0]);
		Assert.Equal(legacy.Skip(1).Take(legacy.Length - 5), versioned.Skip(1).Take(versioned.Length - 5));
	}

	[Fact]
	public void BigObjectsUseTheLongPrefixAndMoveWithTheirParent()
	{
		var big = Check(new VcNode { Text = new string('a', 100) }, Node);
		Assert.Equal(0x01, big[0]);

		// a long chain: every level is bigger than 63 bytes, and each one moves with its parent
		var root = new VcNode { Text = new string('r', 70) };
		var tail = root;
		for (var i = 0; i < 40; i++)
		{
			tail.Next = new VcNode { Text = new string((char)('a' + i % 26), 250 + i) };
			tail = tail.Next;
		}

		var data = Check(root, Node);
		Assert.True(data.Length > 8 * 1024, "bigger than the stream writer's buffer");
	}

	[Fact]
	public void StructsHaveAPrefixAndAreNeverNull()
	{
		var data = Check(new VcPoint { X = 1, Y = 2 }, Point);
		Assert.Equal(0xC0 | (data.Length - 1), data[0]);

		Check(new VcShape { Center = new VcPoint { X = 5, Y = 6 }, Points = [new VcPoint { X = 7 }, new VcPoint { Y = 8 }] }, Shape);
		Check(new VcShape(), Shape);

		AssertAllThrow<VcPoint, InvalidDataException>([0x40], Point, "VcPoint");
	}

	[Fact]
	public void NullableVersionedStruct()
	{
		Check(new VcCornerV1 { Id = 1, Corner = new VcPoint { X = 3, Y = -4 }, Tail = 5 }, CornerV1);
		Check(new VcCornerV1 { Id = 1, Tail = 5 }, CornerV1);

		// removed: skipped by its reserved type, with and without a value, and written back as null
		Check(new VcCornerV1 { Id = 1, Corner = new VcPoint { X = 3, Y = -4 }, Tail = 5 }, CornerV1, CornerV2, new VcCornerV2 { Id = 1, Tail = 5 });
		Check(new VcCornerV1 { Id = 1, Tail = 5 }, CornerV1, CornerV2, new VcCornerV2 { Id = 1, Tail = 5 });
		Check(new VcCornerV2 { Id = 1, Tail = 5 }, CornerV2, CornerV1, new VcCornerV1 { Id = 1, Tail = 5 });
	}

	[Fact]
	public void ReservedNullableVersionedStruct()
	{
		// both serializers write the VcPoint? member, with and without a value, and every reader skips it by its reserved type
		foreach (var corner in new VcPoint?[] { new VcPoint { X = 3, Y = -4 }, null })
			Check(new VcCornerV1 { Id = 1, Corner = corner, Tail = 5 }, CornerV1, CornerV2, new VcCornerV2 { Id = 1, Tail = 5 });

		// size 3, Id = 1, null for the reserved slot, Tail = 5. The runtime reads the null into the member
		var data = Check(new VcCornerV2 { Id = 1, Tail = 5 }, CornerV2, "C302400A");
		Assert.Equivalent(new VcCornerV1 { Id = 1, Tail = 5 }, Runtime.Deserialize<VcCornerV1>(data, 0, data.Length), strict: true);
	}

	[Fact]
	public void LongChainOfBigObjects()
	{
		// every node is more than 63 bytes on its own, so each level has the long prefix and moves with its parent
		const int depth = 1000;
		var root = new VcNode { Text = new string('r', 70) };
		var tail = root;
		for (var i = 1; i < depth; i++)
		{
			tail.Next = new VcNode { Text = new string((char)('a' + i % 26), 70) };
			tail = tail.Next;
		}

		var written = WriteAll(root, Node);
		var bytes = written[0].Data;
		foreach (var (name, data) in written)
			Assert.True(bytes.SequenceEqual(data), $"{name} wrote different bytes than the {written[0].Name}.");
		Assert.Equal(0x01, bytes[0]);

		// Assert.Equivalent stops at a depth of 50, so compare the chain node by node
		foreach (var (name, read) in Readers(Node))
		{
			var actual = read(bytes);
			var count = 0;
			for (var expected = root; expected != null; expected = expected.Next, actual = actual.Next, count++)
			{
				Assert.True(actual != null, $"The {name} reader stopped after {count} nodes.");
				Assert.Equal(expected.Text, actual.Text);
			}
			Assert.Null(actual);
			Assert.Equal(depth, count);
		}
	}

	#endregion

	#region Compatibility

	[Fact]
	public void SameVersionIsEqual()
	{
		Check(new VcCustomerV1 { Id = 1, Name = "Ann", Address = Address() }, CustomerV1);
		Check(FullCustomer(), CustomerV2);
		Check(new VcCustomerV3 { Id = 3, Email = "e" }, CustomerV3);
		Check(new VcDerived { BaseValue = 9, Name = "derived" }, Derived);
		Check(AllTypes(), AllV1);
		Check(new VcAllV2 { Tail = 5 }, AllV2);
	}

	[Fact]
	public void AddedMembersKeepTheirConstructorValues()
	{
		var v1 = new VcCustomerV1 { Id = 1, Name = "Ann", Address = Address() };

		Check(v1, CustomerV1, CustomerV2, new VcCustomerV2 { Id = 1, Name = "Ann", Address = Address(), Email = "ctor-email", Tags = ["ctor-tag"] });
	}

	[Fact]
	public void SlotsFromANewerVersionAreSkipped()
	{
		Check(FullCustomer(), CustomerV2, CustomerV1, new VcCustomerV1 { Id = 300, Name = "Ann", Address = Address() });
	}

	[Fact]
	public void RemovedMembersAreSkippedByTheirReservedType()
	{
		// Name (string), Address (BoisSkip.Contract) and Tags (last, so never written) are gone
		Check(FullCustomer(), CustomerV2, CustomerV3, new VcCustomerV3 { Id = 300, Email = "ann@example.com" });
	}

	[Fact]
	public void RemovedMembersReadAsNullOrDefault()
	{
		// the removed members have no value in the data, and the last one is not even written:
		// size 5, Id = 3, null for slots 2 and 3, Email = "e", and nothing for slot 5
		Check(new VcCustomerV3 { Id = 3, Email = "e" }, CustomerV3, CustomerV2,
			new VcCustomerV2 { Id = 3, Email = "e", Tags = ["ctor-tag"] }, "C50640408165");
	}

	[Fact]
	public void ItemsInListsDictionariesAndArraysChange()
	{
		var v1 = new VcBagV1
		{
			Items = [new VcItemV1 { Value = 1 }, new VcItemV1 { Value = 2 }],
			ByName = new() { ["a"] = new VcItemV1 { Value = 3 } },
			Array = [new VcItemV1 { Value = 4 }],
		};
		var v2 = new VcBagV2
		{
			Items = [new VcItemV2 { Value = 1, Note = "n" }, new VcItemV2 { Value = 2, Note = "m" }],
			ByName = new() { ["a"] = new VcItemV2 { Value = 3, Note = "o" } },
			Array = [new VcItemV2 { Value = 4, Note = "p" }],
		};

		// new items keep their constructor value, and old readers skip what they don't know
		Check(v1, BagV1, BagV2, new VcBagV2
		{
			Items = [new VcItemV2 { Value = 1 }, new VcItemV2 { Value = 2 }],
			ByName = new() { ["a"] = new VcItemV2 { Value = 3 } },
			Array = [new VcItemV2 { Value = 4 }],
		});
		Check(v2, BagV2, BagV1, v1);
		Check(v1, BagV1);
		Check(v2, BagV2);
		Check(new VcBagV1(), BagV1);
	}

	[Fact]
	public void EveryKindOfReservedSlotIsSkippedAndWritten()
	{
		var all = AllTypes();

		// V1 to V2: the 36 removed members are skipped by their types, only the tail is left
		Check(all, AllV1, AllV2, new VcAllV2 { Tail = 777 });

		// V2 to V1: every removed member is written as null or its default
		Check(new VcAllV2 { Tail = 5 }, AllV2, AllV1, new VcAllV1 { Tail = 5 });
	}

	[Fact]
	public void TodaysFormatIsReadByTheVersionedReader()
	{
		// a root in today's format
		var legacy = new VcLegacyCustomer { Id = 300, Name = "Ann", Address = new VcLegacyAddress { City = "X", Street = "Y" } };
		Check(legacy, LegacyCustomer, CustomerV1, new VcCustomerV1 { Id = 300, Name = "Ann", Address = new VcAddress { City = "X", Street = "Y" } });
		Check(legacy, LegacyCustomer, CustomerV2,
			new VcCustomerV2
			{
				Id = 300, Name = "Ann", Address = new VcAddress { City = "X", Street = "Y" }, Email = "ctor-email", Tags = ["ctor-tag"],
			});
		Check(new VcLegacyCustomer { Id = 1 }, LegacyCustomer, CustomerV1, new VcCustomerV1 { Id = 1 });

		// a removed address that is reserved by its type is skipped by that type's slots, as it is in today's format
		Check(legacy, LegacyCustomer, CustomerV3Typed, new VcCustomerV3Typed { Id = 300 });
		Check(FullCustomer(), CustomerV2, CustomerV3Typed, new VcCustomerV3Typed { Id = 300, Email = "ann@example.com" });

		// a normal root, with versioned objects that were written in today's format
		var old = new VcPlainOuterOld
		{
			Id = 5,
			Address = new VcLegacyAddress { City = "C", Street = "S" },
			Items = [new VcLegacyAddress { City = "1" }, new VcLegacyAddress { City = "2", Street = "x" }],
		};
		Check(old, PlainOuterOld, PlainOuter, new VcPlainOuter
		{
			Id = 5,
			Address = new VcAddress { City = "C", Street = "S" },
			Items = [new VcAddress { City = "1" }, new VcAddress { City = "2", Street = "x" }],
		});
		Check(new VcPlainOuterOld { Id = 6 }, PlainOuterOld, PlainOuter, new VcPlainOuter { Id = 6 });
	}

	[Fact]
	public void VersionedDataIsReadByTheNonVersionedType()
	{
		// the way back: a reader that doesn't know about versions only sees a member count it ignores
		Check(new VcCustomerV1 { Id = 300, Name = "Ann", Address = Address() }, CustomerV1, LegacyCustomer,
			new VcLegacyCustomer { Id = 300, Name = "Ann", Address = new VcLegacyAddress { City = "Paris", Street = "Rue" } });
		Check(new VcPlainOuter { Id = 5, Address = Address(), Items = [Address("1")] }, PlainOuter, PlainOuterOld,
			new VcPlainOuterOld
			{
				Id = 5,
				Address = new VcLegacyAddress { City = "Paris", Street = "Rue" },
				Items = [new VcLegacyAddress { City = "1", Street = "Rue" }],
			});
	}

	#endregion

	#region Hierarchies

	[Fact]
	public void BaseClassIsABlockInsideTheDerivedClass()
	{
		// size 10, then the VcBase block: size 1, BaseValue = 9 (its reserved slot 2 is last, so not written),
		// then VcDerived's own slot 1: Name = "derived"
		Check(new VcDerived { BaseValue = 9, Name = "derived" }, Derived, "CA" + "C112" + "8764657269766564");
		Check(new VcDerived(), Derived, "C3C10040");
	}

	[Fact]
	public void ThreeLevelsNestRecursively()
	{
		// C: size 7, B: size 4, A: size 1, A = 1, then B = "b", then C = 2 and Note = null.
		// VcChainMiddle is not versioned and has no serialized members, so it has no block
		Check(new VcChainC { A = 1, B = "b", C = 2 }, ChainC, "C7" + "C4" + "C102" + "8162" + "0440");

		// the middle level serialized on its own
		Check(new VcChainB { A = 1, B = "b" }, ChainB, "C4C1028162");
	}

	[Fact]
	public void LongBaseBlockInsideShortAndLongDerivedParts()
	{
		// the B block is bigger than 63 bytes, so both it and its parent have the long prefix
		var shortOwn = Check(new VcChainC { A = 1, B = new string('b', 100), C = 2 }, ChainC);
		Assert.Equal(0x01, shortOwn[0]);
		Assert.Equal(0x01, shortOwn[2]);

		var longOwn = Check(new VcChainC { A = 1, B = new string('b', 100), C = 2, Note = new string('n', 100) }, ChainC);
		Assert.Equal(0x01, longOwn[0]);
		Assert.Equal(0x01, longOwn[3]);

		// a long derived part with a short base block
		var shortBase = Check(new VcChainC { A = 1, B = "b", C = 2, Note = new string('n', 100) }, ChainC);
		Assert.Equal(0x01, shortBase[0]);
		Assert.Equal(0xC4, shortBase[2]);
	}

	[Fact]
	public void EmptyBaseLevelWritesAnEmptyBlock()
	{
		Check(new VcOnEmptyBase { Value = 3 }, OnEmptyBase, "C2" + "C0" + "06");
	}

	[Fact]
	public void AnOverrideBelongsToTheClassThatDeclaresTheMember()
	{
		// Name is in the VcVirtualBase block, Extra in VcOverride's own slot 1
		Check(new VcOverride { Name = "n", Extra = 5 }, Override, "C4" + "C2816E" + "0A");
		Assert.Equal(
			"VcOverride (versioned)\n" +
			"VcVirtualBase:\n" +
			"1: Name string\n" +
			"VcOverride:\n" +
			"1: Extra int",
			BoisContractInfo.Describe(typeof(VcOverride)));
	}

	[Fact]
	public void AHiddenBaseMemberIsWrittenInTheBaseBlock()
	{
		// size 3, the VcHideBase block: size 1, base Value = 1, then VcHideDerived's own Value = 2
		var hide = new VcHideDerived { Value = 2 };
		((VcHideBase)hide).Value = 1;
		CheckHidden(hide, HideDerived, "C3" + "C102" + "04", x => x.Value == 2 && ((VcHideBase)x).Value == 1);

		// today's format: the derived class's members, then the base class's
		foreach (var (name, read) in Readers(HideDerived))
		{
			var actual = read(Hex("82" + "04" + "02"));
			Assert.True(actual.Value == 2 && ((VcHideBase)actual).Value == 1, $"The {name} reader failed.");
		}
	}

	[Fact]
	public void AHiddenBaseFieldOfAnotherTypeIsWrittenInTheBaseBlock()
	{
		// the VcHideFieldBase block: int 7, then VcHideFieldDerived's own string "s"
		var hide = new VcHideFieldDerived { Value = "s" };
		((VcHideFieldBase)hide).Value = 7;
		CheckHidden(hide, HideFieldDerived, "C4" + "C10E" + "8173", x => x.Value == "s" && ((VcHideFieldBase)x).Value == 7);
	}

	[Fact]
	public void HiddenMembersOfAGenericBaseAreWrittenInTheBaseBlock()
	{
		// the VcHideGenericBase<string> block: Value "b", Count 3, then the derived Value 5 and Count "c"
		var hide = new VcHideGenericDerived { Value = 5, Count = "c" };
		((VcHideGenericBase<string>)hide).Value = "b";
		((VcHideGenericBase<string>)hide).Count = 3;
		CheckHidden(hide, HideGenericDerived, "C7" + "C3816206" + "0A8163", x =>
			x.Value == 5 && x.Count == "c" &&
			((VcHideGenericBase<string>)x).Value == "b" && ((VcHideGenericBase<string>)x).Count == 3);
	}

	/// <summary>
	/// Every writer of both serializers writes <paramref name="hex"/>, and every reader reads it back. Assert.Equivalent
	/// can't tell a hidden member from the member that hides it, so <paramref name="matches"/> checks the result.
	/// </summary>
	private static void CheckHidden<T>(T value, Gen<T> gen, string hex, Func<T, bool> matches)
	{
		foreach (var (name, data) in WriteAll(value, gen))
			Assert.True(hex == Convert.ToHexString(data), $"{name} wrote {Convert.ToHexString(data)}, expected {hex}.");

		foreach (var (name, read) in Readers(gen))
			Assert.True(matches(read(Hex(hex))), $"The {name} reader failed.");
	}

	[Fact]
	public void CorruptBaseBlockPrefixThrows()
	{
		// the base block must start with a size: a member count or null there is corrupt data
		foreach (var prefix in new[] { "80", "40", "00", "02" })
			AssertAllThrow<VcDerived, InvalidDataException>(Hex("C2" + prefix + "12"), Derived, "VcBase");
	}

	[Fact]
	public void HierarchyDataFromBeforeTheSwitchIsRead()
	{
		// today's order is the derived class's members, then the base class's
		var legacy = new VcLegacyDerived { BaseValue = 9, Name = "derived" };
		var bytes = Check(legacy, LegacyDerived, "82" + "8764657269766564" + "12");
		Assert.Equal(0x82, bytes[0]);

		Check(legacy, LegacyDerived, Derived, new VcDerived { BaseValue = 9, Name = "derived" });
		Check(new VcLegacyDerived { BaseValue = 9 }, LegacyDerived, Derived, new VcDerived { BaseValue = 9 });

		// inside a list: read, and skipped by type when the list was removed
		var holder = new VcLegacyDerivedHolder
		{
			Items = [legacy, new VcLegacyDerived { BaseValue = 1, Name = "x" }],
			Tail = 7,
		};
		Check(holder, LegacyDerivedHolder, DerivedHolder, new VcDerivedHolder
		{
			Items = [new VcDerived { BaseValue = 9, Name = "derived" }, new VcDerived { BaseValue = 1, Name = "x" }],
			Tail = 7,
		});
		Check(holder, LegacyDerivedHolder, DerivedHolderRemoved, new VcDerivedHolderRemoved { Tail = 7 });

		// versioned hierarchy data in a removed list is jumped over by its size
		var versioned = new VcDerivedHolder { Items = [new VcDerived { BaseValue = 2, Name = "v" }, null], Tail = 8 };
		Check(versioned, DerivedHolder);
		Check(versioned, DerivedHolder, DerivedHolderRemoved, new VcDerivedHolderRemoved { Tail = 8 });
	}

	#endregion

	#region Member access

	[Fact]
	public void NumberedInitPrivateProtectedAndReadonlyMembersAreWritten()
	{
		var value = new VcAccess("private", "protected", 42, setExcluded: true) { Id = 7, InitOnly = "init", ExcludedInit = "skip" };
		var expected = new VcAccess("private", "protected", 42) { Id = 7, InitOnly = "init" };
		var mirror = new VcAccessMirror { Id = 7, InitOnly = "init", PrivateSet = "private", ProtectedSet = "protected", ReadOnlyField = 42 };

		// the excluded members are not written: the bytes are the mirror's, which has only the numbered members
		var bytes = Check(value, Access, Access, expected);
		Assert.Equal(Convert.ToHexString(Check(mirror, AccessMirror)), Convert.ToHexString(bytes));
		Check(value, Access, AccessMirror, mirror);
		Check(mirror, AccessMirror, Access, expected);

		Assert.Equal(
			"VcAccess (versioned)\n1: Id int\n2: InitOnly string\n3: PrivateSet string\n4: ProtectedSet string\n5: ReadOnlyField int",
			BoisContractInfo.Describe(typeof(VcAccess)));
	}

	[Fact]
	public void NumberedInitPrivateProtectedAndReadonlyMembersOfABaseClassAreWritten()
	{
		var value = new VcAccessDerived("private", "protected", 42, "own", setExcluded: true) { Id = 7, InitOnly = "init" };
		var expected = new VcAccessDerived("private", "protected", 42, "own") { Id = 7, InitOnly = "init" };
		Check(value, AccessDerived, AccessDerived, expected);

		Assert.Equal(
			"VcAccessDerived (versioned)\n" +
			"VcAccessBase:\n1: InitOnly string\n2: PrivateSet string\n3: ProtectedSet string\n4: ReadOnlyField int\n" +
			"VcAccessDerived:\n1: OwnPrivateSet string\n2: Id int",
			BoisContractInfo.Describe(typeof(VcAccessDerived)));
	}

	[Fact]
	public void NumberedInitPrivateAndReadonlyMembersOfAStructAreWritten()
	{
		var value = new VcAccessStruct("private", 42) { Id = 7, InitOnly = "init", ExcludedInit = "skip" };
		var expected = new VcAccessStruct("private", 42) { Id = 7, InitOnly = "init" };
		var mirror = new VcAccessStructMirror { Id = 7, InitOnly = "init", PrivateSet = "private", ReadOnlyField = 42 };

		var bytes = Check(value, AccessStruct, AccessStruct, expected);
		Assert.Equal(Convert.ToHexString(Check(mirror, AccessStructMirror)), Convert.ToHexString(bytes));
		Check(value, AccessStruct, AccessStructMirror, mirror);
		Check(mirror, AccessStructMirror, AccessStruct, expected);

		// the struct as a member and as list items
		var holder = new VcAccessStructHolder { Value = value, Items = [value, default] };
		Check(holder, AccessStructHolder, AccessStructHolder, new VcAccessStructHolder { Value = expected, Items = [expected, default] });
	}

	#endregion

	#region Nesting

	[Fact]
	public void NullRootAndNullNestedObjects()
	{
		// the runtime serializer can't write a null root, the generator writes the null prefix
		var data = Check<VcCustomerV2, VcCustomerV2>(null, CustomerV2, CustomerV2, null);
		Assert.Equal([0x40], data);
		Check<VcCustomerV2, VcCustomerV3>(null, CustomerV2, CustomerV3, null);

		Check(new VcCustomerV1 { Id = 1 }, CustomerV1);
		Check(new VcNestOnce(), NestOnce);
		Check(new VcNestTwice { Work = Address() }, NestTwice);
		Check(new VcNode { Text = "a" }, Node);
		Check(new VcBagV1 { Items = [null, new VcItemV1 { Value = 1 }], ByName = new() { ["n"] = null } }, BagV1);
	}

	[Fact]
	public void NestedVersionedObjectsAreReadInlineOrByFunction()
	{
		Check(new VcNestOnce { Home = Address() }, NestOnce);
		Check(new VcNestTwice { Home = Address("Home"), Work = Address("Work") }, NestTwice);
		Check(new VcNestTwice { Home = Address("Home") }, NestTwice);

		// three levels read inline, with members of the same names
		Check(new VcDeep
		{
			Child = new VcLevel1 { Child = new VcLevel2 { Value = 3, Items = [1, 2] }, Items = [3] },
			Items = [4, 5],
		}, Deep);
		Check(new VcDeep { Child = new VcLevel1() }, Deep);
	}

	[Fact]
	public void VersionedInsideNormalAndNormalInsideVersioned()
	{
		Check(new VcPlainOuter { Id = 1, Address = Address(), Items = [Address("1"), Address("2")] }, PlainOuter);
		Check(new VcPlainOuter { Id = 1 }, PlainOuter);

		// a collection of versioned objects as the root
		Check([Address("1"), Address("2")], Addresses);
		Check(new List<VcAddress>(), Addresses);

		Check(new VcHolder
		{
			Plain = new VcPlainClass { Name = "p", Value = 1 },
			Struct = new VcPlainStruct { A = 2, B = 3 },
			List = [new VcPlainClass { Name = "l", Value = 4 }],
		}, Holder);
		Check(new VcHolder(), Holder);
	}

	[Fact]
	public void TypesThatContainThemselvesWork()
	{
		// each type is used once, so it would be inlined forever. Normal and versioned, directly and through another type
		Check(new VcNode { Text = "root", Next = new VcNode { Text = "next", Next = new VcNode { Text = "last" } } }, Node);

		Check(new VcSelf { Value = 1, Next = new VcSelf { Value = 2, Next = new VcSelf { Value = 3 } } }, Self);
		Check(new VcSelf(), Self);

		Check(new VcPingA { B = new VcPingB { Value = 1, A = new VcPingA { B = new VcPingB { Value = 2 } } } }, Ping);
		Check(new VcPingA(), Ping);

		Check(new VcVPingA { B = new VcVPingB { Value = 1, A = new VcVPingA { B = new VcVPingB { Value = 2 } } } }, VPing);
		Check(new VcVPingA(), VPing);
	}

	#endregion

	#region Failures

	[Fact]
	public void CorruptPrefixThrows()
	{
		foreach (var prefix in new byte[] { 0x02, 0x3F, 0x41, 0x7F })
			AssertAllThrow<VcCustomerV1, InvalidDataException>([prefix], CustomerV1, "VcCustomerV1");
	}

	[Fact]
	public void MoreMembersThanSlotsInTodaysFormatThrows()
	{
		// today's format with 15 members, and the type has 3 slots
		AssertAllThrow<VcCustomerV1, InvalidDataException>([0x8F, 0x0E], CustomerV1, "VcCustomerV1");
	}

	[Fact]
	public void TruncatedAndOversizedDataThrows()
	{
		// a small size is trusted, and the members run out of data
		AssertAllThrow<VcCustomerV1, EndOfStreamException>(Hex("C50E"), CustomerV1);

		// a size of 100 million is checked against the data left, when the reader knows it
		AssertAllThrow<VcCustomerV1, InvalidDataException>(Hex("0180C2D72F00"), CustomerV1, seekableOnly: true);
	}

	[Fact]
	public void MembersReadPastTheEndOfTheObjectThrow()
	{
		// the size says 2 bytes, but Name is a 5 byte string
		AssertAllThrow<VcCustomerV1, InvalidDataException>(Hex("C20E856162636465"), CustomerV1, "VcCustomerV1");
	}

	[Fact]
	public void RemovedClassInTodaysFormatCanNotBeSkippedByItsSize()
	{
		// BoisSkip.Contract can only skip versioned data: the removed address was written as a member count
		var data = Hex("830E40" + "00" + "82" + "80" + "80");
		AssertAllThrow<VcCustomerV3, InvalidDataException>(data, CustomerV3, "BoisSkip.Contract");
	}

	[Fact]
	public void ReservedSlotsAreSkippedWithoutAllocating()
	{
		var data = Check(AllTypes(), AllV1);
		Gen<VcAllV2> gen = AllV2;

		for (var i = 0; i < 3; i++)
		{
			gen.ReadArray(data);
			gen.ReadSpan(data);
		}

		var before = GC.GetAllocatedBytesForCurrentThread();
		var result = gen.ReadArray(data);
		var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

		// only the new object: nothing for the 36 skipped values, which hold strings, arrays, lists and objects
		Assert.Equal(777, result.Tail);
		Assert.True(allocated <= 32, $"Reading allocated {allocated} bytes.");
	}

	/// <summary>A stream whose Nth write call throws.</summary>
	private sealed class ThrowingStream(Stream inner, int failAtWrite, Exception error) : Stream
	{
		private int _writes;

		public override bool CanRead => false;
		public override bool CanSeek => false;
		public override bool CanWrite => true;
		public override long Length => throw new NotSupportedException();
		public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
		public override void Flush() => inner.Flush();
		public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
		public override void SetLength(long value) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count)
		{
			if (++_writes == failAtWrite)
				throw error;
			inner.Write(buffer, offset, count);
		}
	}

	[Fact]
	public void AFailedStreamWriteGivesTheWriterBack()
	{
		var small = new VcCustomerV1 { Id = 1, Name = "Ann", Address = Address() };
		var big = new VcPlainOuter { Id = 1, Items = Enumerable.Range(0, 3000).Select(i => Address(i.ToString())).ToList() };

		// the small object is held until the end, so its only write is the last flush. The big one writes some
		// bytes first, because each item ends before the next starts
		AssertWriterIsReused(Runtime.Serialize, small, failAtWrite: 1);
		AssertWriterIsReused(Runtime.Serialize, big, failAtWrite: 2);
		AssertWriterIsReused((value, stream) => Runtime.Serialize(value, value.GetType(), stream), small, failAtWrite: 1);
		AssertWriterIsReused((value, stream) => Runtime.Serialize(value, value.GetType(), stream), big, failAtWrite: 2);
		AssertWriterIsReused(Scenarios.WriteCustomerV1, small, failAtWrite: 1);
		AssertWriterIsReused(Scenarios.WritePlainOuter, big, failAtWrite: 2);
	}

	private static void AssertWriterIsReused<T>(Action<T, Stream> write, T value, int failAtWrite)
	{
		static long Allocated(Action action)
		{
			var before = GC.GetAllocatedBytesForCurrentThread();
			action();
			return GC.GetAllocatedBytesForCurrentThread() - before;
		}

		// a preallocated stream, so only the writer can allocate
		var output = new MemoryStream(new byte[256 * 1024]);
		void WriteNormally()
		{
			output.SetLength(0);
			write(value, output);
		}

		for (var i = 0; i < 3; i++)
			WriteNormally();
		var expected = output.ToArray();
		var normal = Allocated(WriteNormally);

		var error = new IOException("the stream failed");
		var partial = new MemoryStream();
		var thrown = Record.Exception(() => write(value, new ThrowingStream(partial, failAtWrite, error)));
		// the overload with a type writes by reflection, which wraps what the members throw
		Assert.Same(error, thrown is TargetInvocationException ? thrown.InnerException : thrown);
		Assert.Equal(failAtWrite > 1, partial.Length > 0);

		var afterFailure = Allocated(WriteNormally);
		Assert.Equal(expected, output.ToArray());
		// a new writer would allocate its 8 KB cache
		Assert.True(afterFailure <= normal, $"The write after the failure allocated {afterFailure} bytes, a normal write {normal}.");
	}

	/// <summary>A caller's reader that can't tell its position.</summary>
	private sealed class NoPositionReader(byte[] data) : BufferReaderBase
	{
		private readonly BinaryBufferReader _inner = new(data);

		public override int Offset => _inner.Offset;
		public override int Length => _inner.Length;
		public override int Position { get => throw new NotSupportedException("No position."); set => throw new NotSupportedException("No position."); }
		public override int Remaining => throw new NotSupportedException("No position.");
		public override byte[] ReadBytes(int count) => _inner.ReadBytes(count);
		public override int Read(byte[] buffer, int index, int count) => _inner.Read(buffer, index, count);
		public override ReadOnlySpan<byte> ReadSpan(int count) => _inner.ReadSpan(count);
		public override ReadOnlyMemory<byte> ReadMemory(int count) => _inner.ReadMemory(count);
		protected override byte InternalReadByte() => _inner.ReadByte();
		protected override ReadOnlySpan<byte> InternalReadSpan(int count) => _inner.ReadSpan(count);
	}

	[Fact]
	public void ReaderWithoutAPositionIsRejected()
	{
		var data = Check(new VcCustomerV1 { Id = 7 }, CustomerV1);
		var ex = Assert.Throws<NotSupportedException>(() => Scenarios.ReadCustomerV1(new NoPositionReader(data)));
		Assert.Contains("VcCustomerV1", ex.Message);
		Assert.Contains("position", ex.Message);
		Assert.Equal("No position.", ex.InnerException?.Message);
	}

	#endregion

	#region Generated code

	private static (IReadOnlyList<Diagnostic> Diagnostics, string Source, Compilation Output) RunGenerator(string types, string methods)
	{
		var source = $$"""
			using Salar.Bois.CodeGen;
			using System;
			using System.Collections.Generic;
			using System.IO;
			namespace Sample;

			{{types}}

			public static partial class Bois
			{
			{{methods}}
			}
			""";
		var compilation = CSharpCompilation.Create("VersionedCodeGenSample" + Guid.NewGuid().ToString("N"),
			[CSharpSyntaxTree.ParseText(source, CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest))],
			Test_CodeGenGenerator.GetMetadataReferences(),
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

		GeneratorDriver driver = CSharpGeneratorDriver.Create(new BoisSourceGenerator());
		driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);
		return (diagnostics, string.Concat(driver.GetRunResult().GeneratedTrees.Select(static x => x.GetText().ToString())), output);
	}

	private static void AssertCompiles((IReadOnlyList<Diagnostic> Diagnostics, string Source, Compilation Output) run)
	{
		var errors = run.Diagnostics.Concat(run.Output.GetDiagnostics()).Where(static x => x.Severity == DiagnosticSeverity.Error).ToArray();
		Assert.True(errors.Length == 0, string.Join(Environment.NewLine, errors.Select(static x => x.ToString())) + Environment.NewLine + run.Source);
	}

	[Fact]
	public void NestedInlineMembersWithTheSameNameCompile()
	{
		// each type is used once, so each is read inline, and the inline locals were named after the member
		var run = RunGenerator("""
			public class A { public B X { get; set; } public List<int> Items { get; set; } }
			public class B { public C X { get; set; } public List<int> Items { get; set; } }
			public class C { public int Value { get; set; } public List<int> Items { get; set; } }
			""", """
			[BoisReader] public static partial A? Read(Stream source);
			[BoisWriter] public static partial void Write(A? model, Stream output);
			""");

		AssertCompiles(run);
	}

	private const string VersionedTypes = """
		[BoisContract(Versioned = true)]
		[BoisReserved(2, typeof(string))]
		public class Item
		{
			[BoisMember(1)]
			public int Id { get; set; }
			[BoisMember(3)]
			public Item? Child { get; set; }
		}

		public class Plain { public int Id { get; set; } public List<int>? Items { get; set; } }
		""";

	[Fact]
	public void StreamsUseTheVersionedWriterAndReaderOnlyForVersionedRoots()
	{
		var run = RunGenerator(VersionedTypes, """
			[BoisReader] public static partial Item? ReadItem(Stream source);
			[BoisWriter] public static partial void WriteItem(Item? model, Stream output);
			[BoisReader] public static partial Plain? ReadPlain(Stream source);
			[BoisWriter] public static partial void WritePlain(Plain? model, Stream output);
			""");
		AssertCompiles(run);

		// the versioned root gets the writer and reader that support it, the normal one keeps what it always had
		var source = run.Source;
		Assert.Equal(1, Occurrences(source, "BoisVersioned.RentStreamWriter(output)"));
		Assert.Equal(1, Occurrences(source, "BoisVersioned.ReturnStreamWriter(writer);"));
		Assert.Equal(1, Occurrences(source, "BoisVersioned.DiscardStreamWriter(writer);"));
		Assert.Equal(1, Occurrences(source, "static void Write_Ref_WriteItem(BufferWriterBase writer"));
		Assert.Equal(1, Occurrences(source, "BoisVersioned.CreateStreamReader(source)"));

		// the writer and reader types are internal to Salar.Bois.CodeGen, so the generated code never names them
		Assert.DoesNotContain("BoisBufferWriter", source);
		Assert.DoesNotContain("BoisStreamReader", source);
		Assert.Equal(1, Occurrences(source, "new StreamBufferWriter(output)"));
		Assert.Equal(1, Occurrences(source, "new StreamBufferReader(source)"));
		Assert.DoesNotContain("Write_Ref_WritePlain", source);
	}

	private static int Occurrences(string text, string part) => text.Split([part], StringSplitOptions.None).Length - 1;

	[Fact]
	public void TheSlotListIsACommentAboveTheGeneratedCode()
	{
		var run = RunGenerator(VersionedTypes, """
			[BoisReader] public static partial Item? ReadItem(byte[] source);
			[BoisWriter] public static partial void WriteItem(Item? model, byte[] output, int position, int length);
			""");
		AssertCompiles(run);

		Assert.Contains("// Item (versioned)", run.Source);
		Assert.Contains("// 1: Id int", run.Source);
		Assert.Contains("// 2: reserved string", run.Source);
		Assert.Contains("// 3: Child Item", run.Source);
	}

	[Fact]
	public void HierarchySlotListIsGroupedByClass()
	{
		var run = RunGenerator("""
			[BoisContract(Versioned = true)]
			public class Empty
			{
			}

			[BoisContract(Versioned = true)]
			public class Entity : Empty
			{
				[BoisMember(1)]
				public int Id { get; set; }
			}

			[BoisContract(Versioned = true)]
			public class Customer : Entity
			{
				[BoisMember(1)]
				public string? Name { get; set; }
			}
			""", """
			[BoisReader] public static partial Customer? ReadCustomer(byte[] source);
			[BoisWriter] public static partial void WriteCustomer(Customer? model, byte[] output, int position, int length);
			""");
		AssertCompiles(run);

		// the empty level has no goto, so it has no unused label
		Assert.DoesNotContain(run.Output.GetDiagnostics(), static x => x.Id == "CS0164");
		var lines = string.Join("|", run.Source.Split('\n').Select(static x => x.Trim()).Where(static x => x.StartsWith("//", StringComparison.Ordinal)));
		Assert.Contains("// Customer (versioned)|// Empty:|// Entity:|// 1: Id int|// Customer:|// 1: Name string", lines);
	}

	[Fact]
	public void ReservedSlotsOfUnsupportedTypesAreErrors()
	{
		var run = RunGenerator("""
			[BoisContract(Versioned = true)]
			[BoisReserved(1, typeof(System.Data.DataTable))]
			public class WithTable
			{
				[BoisMember(2)]
				public int Id { get; set; }
			}

			[BoisContract(Versioned = true)]
			[BoisReserved(1, typeof(System.Collections.Immutable.ImmutableArray<int>))]
			public class WithStructCollection
			{
				[BoisMember(2)]
				public int Id { get; set; }
			}
			""", """
			[BoisWriter] public static partial void WriteTable(WithTable? model, Stream output);
			[BoisWriter] public static partial void WriteStructCollection(WithStructCollection? model, Stream output);
			""");

		var messages = run.Diagnostics.Where(static x => x.Id == "BOISGEN002").Select(static x => x.GetMessage()).ToArray();
		Assert.Contains(messages, static x => x.Contains("DataTable"));
		Assert.Contains(messages, static x => x.Contains("ImmutableArray<int>") && x.Contains("struct collection"));
	}

	[Fact]
	public void MethodsOfAnInvalidVersionedTypeReportOnlyTheBrokenRules()
	{
		var run = RunGenerator("""
			[BoisContract(Versioned = true)]
			public class Broken
			{
				[BoisMember(1)]
				public int Id { get; set; }
				public string? InitOnly { get; init; }
			}

			public class Outer { public Broken? Inner { get; set; } }
			""", """
			[BoisReader] public static partial Broken? ReadBroken(Stream source);
			[BoisWriter] public static partial void WriteBroken(Broken? model, byte[] output, int position, int length);
			[BoisReader] public static partial Outer? ReadOuter(byte[] source);
			[BoisWriter] public static partial void WriteOuter(Outer? model, Stream output);
			""");

		// one error for the rule, nothing for the methods that use the type
		var diagnostic = Assert.Single(run.Diagnostics);
		Assert.Equal("BOISGEN003", diagnostic.Id);
		Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
		Assert.Equal(
			"Member 'InitOnly' needs a slot: add [BoisMember(slot)] with a slot of 1 or higher, or [BoisMember(false)] to exclude it.",
			diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture));

		// each method is a stub that throws, and the generated code compiles: the build fails through the BOISGEN003 error
		Assert.Empty(run.Output.GetDiagnostics().Where(static x => x.Severity == DiagnosticSeverity.Error));
		Assert.Equal(4, Occurrences(run.Source,
			"throw new global::System.NotSupportedException(\"Type 'Broken' is not a valid versioned contract. See the BOISGEN003 errors.\");"));
		Assert.DoesNotContain("BoisVersioned", run.Source);
	}

	#endregion
}

/// <summary>
/// <see cref="CodeGen.BoisCodeGen.MaxVersionedObjectLength"/> is static, so this doesn't run in parallel with other tests.
/// </summary>
[Collection("UntrustedLimitSettings")]
public class Test_VersionedCodeGenLimit
{
	private sealed class NonSeekableStream(Stream inner) : Stream
	{
		public override bool CanRead => true;
		public override bool CanSeek => false;
		public override bool CanWrite => false;
		public override long Length => throw new NotSupportedException();
		public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
		public override void Flush() { }
		public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
		public override void SetLength(long value) => throw new NotSupportedException();
		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
	}

	[Fact]
	public void SizeAboveTheLimitIsRejectedBeforeSkipping()
	{
		var old = CodeGen.BoisCodeGen.MaxVersionedObjectLength;
		try
		{
			CodeGen.BoisCodeGen.MaxVersionedObjectLength = 1000;

			// 0x01 then the varint of 100,000: the data left is unknown on a non-seekable stream
			var data = new byte[] { 0x01, 0xA0, 0x8D, 0x06, 0x0E };
			var ex = Assert.Throws<InvalidDataException>(() => Scenarios.ReadOrder(new NonSeekableStream(new MemoryStream(data))));
			Assert.Contains(nameof(CodeGen.BoisCodeGen.MaxVersionedObjectLength), ex.Message);

			ex = Assert.Throws<InvalidDataException>(() => Scenarios.ReadOrder(data));
			Assert.Contains(nameof(CodeGen.BoisCodeGen.MaxVersionedObjectLength), ex.Message);
		}
		finally
		{
			CodeGen.BoisCodeGen.MaxVersionedObjectLength = old;
		}
	}
}
