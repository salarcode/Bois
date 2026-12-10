using Salar.Bois.NetFx.Tests.CodeGenFixtures;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

// the dictionaries with nullable struct keys are what these tests are about
#pragma warning disable CS8714

namespace Salar.Bois.NetFx.Tests.Tests;

/// <summary>
/// Lists, sets, arrays and dictionary values of a nullable struct that is not a basic type. When an item has a value the
/// count is <c>0xC0 | n</c> (or <c>0x01</c> then a varint), then each item is <c>0x40</c> or <c>0x00</c> and the struct.
/// Otherwise the bytes are what older versions wrote: the count and no items.
/// </summary>
public class Test_NullableStructItems
{
	private static readonly NsPropPoint?[] PropItems = [new NsPropPoint(5), null];

	[Fact]
	public void ListWithAValueUsesTheNewFormat()
	{
		AssertBoth(new List<NsPropPoint?>(PropItems), "C2000A40",
			NullableStructItemsBois.WritePropList, NullableStructItemsBois.ReadPropList);
		AssertBoth(new List<NsFieldPoint?> { new NsFieldPoint(5), null }, "C2000A40",
			NullableStructItemsBois.WriteFieldList, NullableStructItemsBois.ReadFieldList);
	}

	[Fact]
	public void ListWithoutValuesWritesTodaysBytes()
	{
		AssertBoth(new List<NsPropPoint?> { null, null }, "82",
			NullableStructItemsBois.WritePropList, NullableStructItemsBois.ReadPropList);
		AssertBoth(new List<NsPropPoint?>(), "80",
			NullableStructItemsBois.WritePropList, NullableStructItemsBois.ReadPropList);

		AssertBoth(new NsPropPoint?[2], "82",
			NullableStructItemsBois.WritePropArray, NullableStructItemsBois.ReadPropArray);
		AssertBoth(new HashSet<NsPropPoint?> { null }, "81",
			NullableStructItemsBois.WritePropSet, NullableStructItemsBois.ReadPropSet);

		// a dictionary whose values are all null still writes its keys
		AssertBoth(new Dictionary<int, NsPropPoint?> { [1] = null, [2] = null }, "820204",
			NullableStructItemsBois.WritePropDictionary, NullableStructItemsBois.ReadPropDictionary);

		// a null list: the runtime serializer doesn't take a null root, so it is checked as a member
		AssertBoth(new NsHolder(), "8140", NullableStructItemsBois.WriteHolder, NullableStructItemsBois.ReadHolder);
		Assert.Equal("40", Convert.ToHexString(SerializeCodeGen<List<NsPropPoint?>>(null!, NullableStructItemsBois.WritePropList)));
		Assert.Null(ReadRuntime<List<NsPropPoint?>>("40"));
		Assert.Null(NullableStructItemsBois.ReadPropList(Stream("40")));
	}

	[Fact]
	public void ArraySetAndDictionaryWithAValueUseTheNewFormat()
	{
		AssertBoth(PropItems.ToArray(), "C2000A40",
			NullableStructItemsBois.WritePropArray, NullableStructItemsBois.ReadPropArray);
		AssertBoth(new NsFieldPoint?[] { new NsFieldPoint(5), null }, "C2000A40",
			NullableStructItemsBois.WriteFieldArray, NullableStructItemsBois.ReadFieldArray);
		AssertBoth(new HashSet<NsPropPoint?>(PropItems), "C2000A40",
			NullableStructItemsBois.WritePropSet, NullableStructItemsBois.ReadPropSet);
		AssertBoth(new Dictionary<int, NsPropPoint?> { [1] = new NsPropPoint(5), [2] = null }, "C202000A0440",
			NullableStructItemsBois.WritePropDictionary, NullableStructItemsBois.ReadPropDictionary);
		AssertBoth(new Dictionary<int, NsFieldPoint?> { [1] = new NsFieldPoint(5), [2] = null }, "C202000A0440",
			NullableStructItemsBois.WriteFieldDictionary, NullableStructItemsBois.ReadFieldDictionary);
	}

	[Fact]
	public void OldDataIsReadAsNullItems()
	{
		var twoNulls = new List<NsPropPoint?> { null, null };
		AssertReads("82", twoNulls, NullableStructItemsBois.ReadPropList);
		AssertReads("82", twoNulls.ToArray(), NullableStructItemsBois.ReadPropArray);
		AssertReads("82", new HashSet<NsPropPoint?> { null }, NullableStructItemsBois.ReadPropSet);
		AssertReads("820204", new Dictionary<int, NsPropPoint?> { [1] = null, [2] = null }, NullableStructItemsBois.ReadPropDictionary);
		AssertReads("820204", new Dictionary<int, NsFieldPoint?> { [1] = null, [2] = null }, NullableStructItemsBois.ReadFieldDictionary);

		// a count over 63 in today's format
		AssertReads("0040", Enumerable.Repeat<NsPropPoint?>(null, 64).ToList(), NullableStructItemsBois.ReadPropList);
	}

	[Fact]
	public void CountOver63UsesTheLongPrefix()
	{
		var items = new List<NsPropPoint?> { new NsPropPoint(1) };
		items.AddRange(Enumerable.Repeat<NsPropPoint?>(null, 63));
		AssertBoth(items, "0140" + "0002" + string.Concat(Enumerable.Repeat("40", 63)),
			NullableStructItemsBois.WritePropList, NullableStructItemsBois.ReadPropList);

		var array = Enumerable.Repeat<NsFieldPoint?>(null, 200).ToArray();
		array[199] = new NsFieldPoint(2);
		AssertBoth(array, "01C801" + string.Concat(Enumerable.Repeat("40", 199)) + "0004",
			NullableStructItemsBois.WriteFieldArray, NullableStructItemsBois.ReadFieldArray);
	}

	[Fact]
	public void VersionedStructItems()
	{
		AssertBoth(new List<NsVersionedPoint?> { new NsVersionedPoint { X = 3 }, null }, "C200C10640",
			NullableStructItemsBois.WriteVersionedPointList, NullableStructItemsBois.ReadVersionedPointList);
		AssertReads("82", new List<NsVersionedPoint?> { null, null }, NullableStructItemsBois.ReadVersionedPointList);
	}

	[Fact]
	public void ClassMember()
	{
		AssertBoth(new NsHolder { Items = new List<NsPropPoint?>(PropItems) }, "81C2000A40",
			NullableStructItemsBois.WriteHolder, NullableStructItemsBois.ReadHolder);
		AssertBoth(new NsHolder { Items = [null, null] }, "8182",
			NullableStructItemsBois.WriteHolder, NullableStructItemsBois.ReadHolder);
		AssertReads("8182", new NsHolder { Items = [null, null] }, NullableStructItemsBois.ReadHolder);
	}

	[Fact]
	public void VersionedClassMembersAndReservedSlots()
	{
		var v1 = new NsVersionedV1
		{
			Id = 1,
			Items = new List<NsPropPoint?>(PropItems),
			Map = new Dictionary<int, NsFieldPoint?> { [1] = new NsFieldPoint(7) },
			Points = [new NsVersionedPoint { X = 3 }, null],
			Tail = 9,
		};
		const string v1Hex = "CF02C2000A40C102000EC200C1064012";
		AssertBoth(v1, v1Hex, NullableStructItemsBois.WriteVersionedV1, NullableStructItemsBois.ReadVersionedV1);

		// the removed collections are skipped by their types
		AssertReads(v1Hex, new NsVersionedV2 { Id = 1, Tail = 9 }, NullableStructItemsBois.ReadVersionedV2);

		// data written before the type became versioned: the slots are skipped one by one
		var legacy = new NsLegacyV1 { Id = 1, Items = v1.Items, Map = v1.Map, Points = v1.Points, Tail = 9 };
		const string legacyHex = "8502C2000A40C102000EC200C1064012";
		AssertBoth(legacy, legacyHex, NullableStructItemsBois.WriteLegacyV1, NullableStructItemsBois.ReadLegacyV1);
		AssertReads(legacyHex, v1, NullableStructItemsBois.ReadVersionedV1);
		AssertReads(legacyHex, new NsVersionedV2 { Id = 1, Tail = 9 }, NullableStructItemsBois.ReadVersionedV2);

		// and with every item null, today's bytes: no item bytes to skip
		const string oldHex = "8502828102" + "81" + "12";
		var oldV1 = new NsVersionedV1
		{
			Id = 1,
			Items = [null, null],
			Map = new Dictionary<int, NsFieldPoint?> { [1] = null },
			Points = [null],
			Tail = 9,
		};
		AssertReads(oldHex, oldV1, NullableStructItemsBois.ReadVersionedV1);
		AssertReads(oldHex, new NsVersionedV2 { Id = 1, Tail = 9 }, NullableStructItemsBois.ReadVersionedV2);
		AssertBoth(oldV1, "C602828102" + "81" + "12", NullableStructItemsBois.WriteVersionedV1, NullableStructItemsBois.ReadVersionedV1);
		AssertReads("C602828102" + "81" + "12", new NsVersionedV2 { Id = 1, Tail = 9 }, NullableStructItemsBois.ReadVersionedV2);
	}

	[Fact]
	public void NullableStructKeysAlwaysUseTheNewFormat()
	{
		AssertBoth(new Dictionary<NsPropPoint?, int> { [new NsPropPoint(5)] = 1 }, "C1000A02",
			NullableStructItemsBois.WritePropKeys, NullableStructItemsBois.ReadPropKeys);
		AssertBoth(new Dictionary<NsFieldPoint?, int> { [new NsFieldPoint(5)] = 1 }, "C1000A02",
			NullableStructItemsBois.WriteFieldKeys, NullableStructItemsBois.ReadFieldKeys);

		// keys and values: one prefix, then each key, then its value as a nullable item
		AssertBoth(new Dictionary<NsPropPoint?, NsPropPoint?> { [new NsPropPoint(5)] = null, [new NsPropPoint(6)] = new NsPropPoint(7) }, "C2000A40000C000E",
			NullableStructItemsBois.WritePropKeysAndValues, NullableStructItemsBois.ReadPropKeysAndValues);
		AssertBoth(new Dictionary<NsFieldPoint?, NsFieldPoint?> { [new NsFieldPoint(5)] = null, [new NsFieldPoint(6)] = new NsFieldPoint(7) }, "C2000A40000C000E",
			NullableStructItemsBois.WriteFieldKeysAndValues, NullableStructItemsBois.ReadFieldKeysAndValues);

		// a versioned struct key
		AssertBoth(new Dictionary<NsVersionedPoint?, int> { [new NsVersionedPoint { X = 3 }] = 1 }, "C100C10602",
			NullableStructItemsBois.WriteVersionedKeys, NullableStructItemsBois.ReadVersionedKeys);

		// a count over 63
		var many = Enumerable.Range(0, 64).ToDictionary(static x => (NsPropPoint?)new NsPropPoint(x), static x => x);
		AssertBoth(many, "0140" + string.Concat(Enumerable.Range(0, 64).Select(static x => $"00{x * 2:X2}{x * 2:X2}")),
			NullableStructItemsBois.WritePropKeys, NullableStructItemsBois.ReadPropKeys);
	}

	[Fact]
	public void EmptyAndNullDictionariesWithNullableStructKeys()
	{
		AssertBoth(new Dictionary<NsPropPoint?, int>(), "80",
			NullableStructItemsBois.WritePropKeys, NullableStructItemsBois.ReadPropKeys);
		AssertBoth(new Dictionary<NsPropPoint?, NsPropPoint?>(), "80",
			NullableStructItemsBois.WritePropKeysAndValues, NullableStructItemsBois.ReadPropKeysAndValues);
		AssertBoth(new NsKeyHolder(), "8140", NullableStructItemsBois.WriteKeyHolder, NullableStructItemsBois.ReadKeyHolder);
		AssertBoth(new NsKeyHolder { Map = new Dictionary<NsPropPoint?, int> { [new NsPropPoint(5)] = 1 } }, "81C1000A02",
			NullableStructItemsBois.WriteKeyHolder, NullableStructItemsBois.ReadKeyHolder);
	}

	[Fact]
	public void NullableStructKeysRejectOldDataAndNullKeys()
	{
		// older versions saved the count but not the keys
		AssertCorrupt("8102", NullableStructItemsBois.ReadPropKeys, "no keys");
		AssertCorrupt("8102", NullableStructItemsBois.ReadPropKeysAndValues, "no keys");
		AssertCorrupt("C1400A02", NullableStructItemsBois.ReadPropKeys, "key can't be null");
		AssertCorrupt("C14040", NullableStructItemsBois.ReadPropKeysAndValues, "key can't be null");
		AssertCorrupt("05", NullableStructItemsBois.ReadPropKeys, "count prefix");
	}

	[Fact]
	public void NullableStructKeysInVersionedClassesAndReservedSlots()
	{
		var v1 = new NsKeyedV1
		{
			Id = 1,
			ByPoint = new Dictionary<NsVersionedPoint?, int> { [new NsVersionedPoint { X = 3 }] = 1 },
			Map = new Dictionary<NsPropPoint?, NsFieldPoint?> { [new NsPropPoint(5)] = new NsFieldPoint(7) },
			Tail = 9,
		};
		const string v1Hex = "CC02C100C10602C1000A000E12";
		AssertBoth(v1, v1Hex, NullableStructItemsBois.WriteKeyedV1, NullableStructItemsBois.ReadKeyedV1);
		AssertReads(v1Hex, new NsKeyedV2 { Id = 1, Tail = 9 }, NullableStructItemsBois.ReadKeyedV2);

		// empty dictionaries: today's count
		var empty = new NsKeyedV1 { Id = 1, ByPoint = [], Map = [], Tail = 9 };
		AssertBoth(empty, "C402808012", NullableStructItemsBois.WriteKeyedV1, NullableStructItemsBois.ReadKeyedV1);
		AssertReads("C402808012", new NsKeyedV2 { Id = 1, Tail = 9 }, NullableStructItemsBois.ReadKeyedV2);

		// a reserved slot of Dictionary<NsPropPoint?, int>
		AssertReads("C502C1000A02", new NsKeyedReserved { Id = 1 }, NullableStructItemsBois.ReadKeyedReserved);
		AssertReads("C20280", new NsKeyedReserved { Id = 1 }, NullableStructItemsBois.ReadKeyedReserved);
		AssertReads("C20240", new NsKeyedReserved { Id = 1 }, NullableStructItemsBois.ReadKeyedReserved);
		AssertCorrupt("C3028102", NullableStructItemsBois.ReadKeyedReserved, "no keys");
	}

	[Theory]
	[InlineData("05")]
	[InlineData("3F")]
	[InlineData("41")]
	[InlineData("7F")]
	public void CorruptCountPrefixIsRejected(string hex)
	{
		AssertCorrupt(hex, NullableStructItemsBois.ReadPropList);
		AssertCorrupt(hex, NullableStructItemsBois.ReadPropArray);
		AssertCorrupt(hex, NullableStructItemsBois.ReadPropSet);
		AssertCorrupt(hex, NullableStructItemsBois.ReadPropDictionary);
	}

	private static void AssertCorrupt<T>(string hex, Func<Stream, T> readCodeGen, string message = "count prefix")
	{
		var runtime = Assert.Throws<InvalidDataException>(() => ReadRuntime<T>(hex));
		Assert.Contains(message, runtime.Message, StringComparison.Ordinal);
		var generated = Assert.Throws<InvalidDataException>(() => readCodeGen(Stream(hex)));
		Assert.Contains(message, generated.Message, StringComparison.Ordinal);
	}

	/// <summary>Both serializers write <paramref name="hex"/>, and each reads its own and the other's bytes back.</summary>
	private static void AssertBoth<T>(T value, string hex, Action<T, Stream> writeCodeGen, Func<Stream, T> readCodeGen)
	{
		Assert.Equal(hex, Convert.ToHexString(SerializeRuntime(value)));
		Assert.Equal(hex, Convert.ToHexString(SerializeCodeGen(value, writeCodeGen)));
		AssertReads(hex, value, readCodeGen);
	}

	/// <summary>Both serializers read <paramref name="hex"/> as <paramref name="expected"/>.</summary>
	private static void AssertReads<T>(string hex, T expected, Func<Stream, T> readCodeGen)
	{
		Assert.Equivalent(expected, ReadRuntime<T>(hex), strict: true);
		Assert.Equivalent(expected, readCodeGen(Stream(hex)), strict: true);
	}

	private static byte[] SerializeRuntime<T>(T value)
	{
		using var stream = new MemoryStream();
		new BoisSerializer { Encoding = Encoding.UTF8 }.Serialize(value, stream);
		return stream.ToArray();
	}

	private static byte[] SerializeCodeGen<T>(T value, Action<T, Stream> write)
	{
		using var stream = new MemoryStream();
		write(value, stream);
		return stream.ToArray();
	}

	private static T ReadRuntime<T>(string hex)
		=> new BoisSerializer { Encoding = Encoding.UTF8 }.Deserialize<T>(Stream(hex));

	private static MemoryStream Stream(string hex) => new(Convert.FromHexString(hex));
}
