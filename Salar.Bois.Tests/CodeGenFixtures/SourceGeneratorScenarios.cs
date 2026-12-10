using Salar.BinaryBuffers;
using Salar.Bois;
using Salar.Bois.CodeGen;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Data;
using System.Drawing;
using System.IO;
using System.Text;

namespace Salar.Bois.NetFx.Tests.CodeGenFixtures;

public enum ScenarioStatus
{
	Unknown,
	Active,
	Archived,
}

public struct ScenarioStruct
{
	public int X { get; set; }
	public int Y { get; set; }
}

public sealed class EmptyScenario
{
}

/// <summary>
/// A struct without members takes no space in the data.
/// </summary>
public struct EmptyStructScenario
{
}

public sealed class PrimitiveScenario
{
	public string Text { get; set; } = string.Empty;
	public string? NullableText { get; set; }
	public bool BoolValue { get; set; }
	public bool? NullableBool { get; set; }
	public char CharValue { get; set; }
	public char? NullableChar { get; set; }
	public short Int16Value { get; set; }
	public short? NullableInt16 { get; set; }
	public int Int32Value { get; set; }
	public int? NullableInt32 { get; set; }
	public long Int64Value { get; set; }
	public long? NullableInt64 { get; set; }
	public ushort UInt16Value { get; set; }
	public ushort? NullableUInt16 { get; set; }
	public uint UInt32Value { get; set; }
	public uint? NullableUInt32 { get; set; }
	public ulong UInt64Value { get; set; }
	public ulong? NullableUInt64 { get; set; }
	public float SingleValue { get; set; }
	public float? NullableSingle { get; set; }
	public double DoubleValue { get; set; }
	public double? NullableDouble { get; set; }
	public decimal DecimalValue { get; set; }
	public decimal? NullableDecimal { get; set; }
	public byte ByteValue { get; set; }
	public byte? NullableByte { get; set; }
	public sbyte SByteValue { get; set; }
	public sbyte? NullableSByte { get; set; }
	public DateTime DateTimeValue { get; set; }
	public DateTime? NullableDateTime { get; set; }
	public DateTimeOffset DateTimeOffsetValue { get; set; }
	public DateTimeOffset? NullableDateTimeOffset { get; set; }
	public DateOnly DateOnlyValue { get; set; }
	public DateOnly? NullableDateOnly { get; set; }
	public TimeOnly TimeOnlyValue { get; set; }
	public TimeOnly? NullableTimeOnly { get; set; }
	public TimeSpan TimeSpanValue { get; set; }
	public TimeSpan? NullableTimeSpan { get; set; }
	public Guid GuidValue { get; set; }
	public Guid? NullableGuid { get; set; }
	public Color ColorValue { get; set; }
	public Color? NullableColor { get; set; }
	public Uri UriValue { get; set; } = new("https://example.com/");
	public Version VersionValue { get; set; } = new(1, 0);
	public ScenarioStatus Status { get; set; }
	public ScenarioStatus? NullableStatus { get; set; }
	public byte[] Bytes { get; set; } = [];
	public int[] KnownTypeArray { get; set; } = [];
}

public sealed class CollectionScenario
{
	public List<string> Names { get; set; } = [];
	public HashSet<int> Numbers { get; set; } = [];
	public Dictionary<string, int> Scores { get; set; } = [];
	public NameValueCollection Headers { get; set; } = [];
}

public sealed class NestedScenario
{
	public PrimitiveScenario Primitive { get; set; } = new();
	public PrimitiveScenario? NullablePrimitive { get; set; }
	public ScenarioStruct Location { get; set; }
	public EmptyScenario Empty { get; set; } = new();
}

public sealed class ReusedNestedScenario
{
	public PrimitiveScenario First { get; set; } = new();
	public PrimitiveScenario Second { get; set; } = new();
	public PrimitiveScenario? Optional { get; set; }
}

public sealed class SameTypeCastingScenario
{
	public int FirstInt32 { get; set; }
	public int SecondInt32 { get; set; }
	public int? OptionalInt32 { get; set; }
	public string FirstText { get; set; } = string.Empty;
	public string SecondText { get; set; } = string.Empty;
	public string? OptionalText1 { get; set; }
	public string? OptionalText2 { get; set; }
	public ScenarioStatus FirstStatus { get; set; }
	public ScenarioStatus SecondStatus { get; set; }
	public ScenarioStatus ThirdStatus { get; set; }
	public ScenarioStatus? OptionalStatus1 { get; set; }
	public ScenarioStatus? OptionalStatus2 { get; set; }
	public ScenarioStatus? OptionalStatus3 { get; set; }
	public ScenarioStruct FirstLocation { get; set; }
	public ScenarioStruct SecondLocation { get; set; }
	public PrimitiveScenario FirstPrimitive { get; set; } = new();
	public PrimitiveScenario SecondPrimitive { get; set; } = new();
	public PrimitiveScenario? OptionalPrimitive1 { get; set; }
	public PrimitiveScenario? OptionalPrimitive2 { get; set; }
	public List<ScenarioStatus> StatusHistory1 { get; set; } = [];
	public List<ScenarioStatus> StatusHistory2 { get; set; } = [];
	public Dictionary<ScenarioStatus, PrimitiveScenario> StatusValues1 { get; set; } = [];
	public Dictionary<ScenarioStatus, PrimitiveScenario> StatusValues2 { get; set; } = [];
}

public class InheritedMemberBaseScenario
{
	public int BaseValue { get; set; }
}

public sealed class InheritedMemberScenario : InheritedMemberBaseScenario
{
	public int DerivedValue { get; set; }
}

public class IndexedInheritedMemberBaseScenario
{
	public int BaseDefaultValue { get; set; }

	[CodeGen.BoisMember(1)]
	[BoisMember(1)]
	public int BaseIndexedValue { get; set; }

	[CodeGen.BoisMember(6)]
	[BoisMember(6)]
	public int BaseLastIndexedValue { get; set; }

	[CodeGen.BoisMember(false)]
	[BoisMember(false)]
	public int ExcludedBaseValue { get; set; }
}

public sealed class IndexedInheritedMemberScenario : IndexedInheritedMemberBaseScenario
{
	[CodeGen.BoisMember(0)]
	[BoisMember(0)]
	public int DerivedIndexedValue { get; set; }

	public int DerivedDefaultValue { get; set; }

	[CodeGen.BoisMember(2)]
	[BoisMember(2)]
	public int DerivedMiddleIndexedValue { get; set; }

	public int DerivedSecondDefaultValue { get; set; }

	[CodeGen.BoisMember(4)]
	[BoisMember(4)]
	public int DerivedLateIndexedValue { get; set; }
}

public sealed class ContractScenario
{
	[CodeGen.BoisMember(0)]
	[BoisMember(0)]
	public int First { get; set; }

	[CodeGen.BoisMember(2)]
	[BoisMember(2)]
	public int Third { get; set; }

	[CodeGen.BoisMember(1)]
	[BoisMember(1)]
	public int Second { get; set; }

	[CodeGen.BoisMember(false)]
	[BoisMember(false)]
	public int Ignored { get; set; }
}

[CodeGen.BoisContract(fields: true, properties: false)]
[BoisContract(fields: true, properties: false)]
public sealed class ContractFieldsOnlyScenario
{
	public int FieldValue;
	public int IgnoredProperty { get; set; }
}

[CodeGen.BoisContract(fields: false, properties: true)]
[BoisContract(fields: false, properties: true)]
public sealed class ContractPropertiesOnlyScenario
{
	public int IgnoredField;
	public int PropertyValue { get; set; }
}

/// <summary>
/// More than 63 members, so the member count uses the long form.
/// </summary>
public sealed class ManyMembersScenario
{
	public int M00 { get; set; }
	public int M01 { get; set; }
	public int M02 { get; set; }
	public int M03 { get; set; }
	public int M04 { get; set; }
	public int M05 { get; set; }
	public int M06 { get; set; }
	public int M07 { get; set; }
	public int M08 { get; set; }
	public int M09 { get; set; }
	public int M10 { get; set; }
	public int M11 { get; set; }
	public int M12 { get; set; }
	public int M13 { get; set; }
	public int M14 { get; set; }
	public int M15 { get; set; }
	public int M16 { get; set; }
	public int M17 { get; set; }
	public int M18 { get; set; }
	public int M19 { get; set; }
	public int M20 { get; set; }
	public int M21 { get; set; }
	public int M22 { get; set; }
	public int M23 { get; set; }
	public int M24 { get; set; }
	public int M25 { get; set; }
	public int M26 { get; set; }
	public int M27 { get; set; }
	public int M28 { get; set; }
	public int M29 { get; set; }
	public int M30 { get; set; }
	public int M31 { get; set; }
	public int M32 { get; set; }
	public int M33 { get; set; }
	public int M34 { get; set; }
	public int M35 { get; set; }
	public int M36 { get; set; }
	public int M37 { get; set; }
	public int M38 { get; set; }
	public int M39 { get; set; }
	public int M40 { get; set; }
	public int M41 { get; set; }
	public int M42 { get; set; }
	public int M43 { get; set; }
	public int M44 { get; set; }
	public int M45 { get; set; }
	public int M46 { get; set; }
	public int M47 { get; set; }
	public int M48 { get; set; }
	public int M49 { get; set; }
	public int M50 { get; set; }
	public int M51 { get; set; }
	public int M52 { get; set; }
	public int M53 { get; set; }
	public int M54 { get; set; }
	public int M55 { get; set; }
	public int M56 { get; set; }
	public int M57 { get; set; }
	public int M58 { get; set; }
	public int M59 { get; set; }
	public int M60 { get; set; }
	public int M61 { get; set; }
	public int M62 { get; set; }
	public int M63 { get; set; }
}

/// <summary>A class used as an item of lists, arrays and dictionaries, where an item can be null.</summary>
public sealed class NullItemScenario
{
	public int A { get; set; }
	public string? B { get; set; }
}

public sealed class NullItemHolderScenario
{
	public List<NullItemScenario?>? Items { get; set; }
}

public static partial class SourceGeneratorScenariosBois
{
	[BoisReader]
	public static partial PrimitiveScenario? ReadPrimitiveScenario(Stream source);

	[BoisReader]
	public static partial PrimitiveScenario? ReadPrimitiveScenario(BufferReaderBase reader);

	[BoisReader]
	public static partial PrimitiveScenario? ReadPrimitiveScenario(BufferReaderBase reader, Encoding encoding);

	[BoisReader]
	public static partial PrimitiveScenario? ReadPrimitiveScenarioBinarySpanBufferReader(ref BinarySpanBufferReader reader);

	[BoisReader]
	public static partial PrimitiveScenario? ReadPrimitiveScenarioBinarySpanBufferReader(ref BinarySpanBufferReader reader, Encoding encoding);

	[BoisReader]
	public static partial PrimitiveScenario? ReadPrimitiveScenario(byte[] buffer, int position, int length);

	[BoisReader]
	public static partial PrimitiveScenario? ReadPrimitiveScenarioReadOnlySpan(ReadOnlySpan<byte> source);

	[BoisReader]
	public static partial PrimitiveScenario? ReadPrimitiveScenarioSpan(Span<byte> source);

	[BoisWriter]
	public static partial void WritePrimitiveScenario(PrimitiveScenario? model, Stream output);

	[BoisWriter]
	public static partial void WritePrimitiveScenario(PrimitiveScenario? model, BufferWriterBase writer);

	[BoisWriter]
	public static partial void WritePrimitiveScenario(BufferWriterBase writer, PrimitiveScenario? model);

	[BoisWriter]
	public static partial void WritePrimitiveScenario(PrimitiveScenario? model, BufferWriterBase writer, Encoding encoding);

	[BoisWriter]
	public static partial void WritePrimitiveScenarioBinarySpanBufferWriter(PrimitiveScenario? model, ref BinarySpanBufferWriter writer);

	[BoisWriter]
	public static partial void WritePrimitiveScenarioBinarySpanBufferWriter(ref BinarySpanBufferWriter writer, PrimitiveScenario? model);

	[BoisWriter]
	public static partial void WritePrimitiveScenarioBinarySpanBufferWriter(PrimitiveScenario? model, ref BinarySpanBufferWriter writer, Encoding encoding);

	[BoisWriter]
	public static partial void WritePrimitiveScenario(PrimitiveScenario? model, byte[] output, int position, int length);

	[BoisWriter]
	public static partial void WritePrimitiveScenario(byte[] output, int position, int length, PrimitiveScenario? model);

	[BoisWriter]
	public static partial void WritePrimitiveScenarioSpan(PrimitiveScenario? model, Span<byte> output);

	[BoisWriter]
	public static partial void WritePrimitiveScenarioSpanReversed(Span<byte> output, PrimitiveScenario? model);

	[BoisReader]
	public static partial CollectionScenario? ReadCollectionScenario(Stream source);

	[BoisWriter]
	public static partial void WriteCollectionScenario(CollectionScenario? model, Stream output);

	[BoisReader]
	public static partial NestedScenario? ReadNestedScenario(Stream source);

	[BoisWriter]
	public static partial void WriteNestedScenario(NestedScenario? model, Stream output);

	[BoisReader]
	public static partial ReusedNestedScenario? ReadReusedNestedScenario(Stream source);

	[BoisWriter]
	public static partial void WriteReusedNestedScenario(ReusedNestedScenario? model, Stream output);

	[BoisReader]
	public static partial SameTypeCastingScenario? ReadSameTypeCastingScenario(Stream source);

	[BoisWriter]
	public static partial void WriteSameTypeCastingScenario(SameTypeCastingScenario? model, Stream output);

	[BoisReader]
	public static partial InheritedMemberScenario? ReadInheritedMemberScenario(Stream source);

	[BoisWriter]
	public static partial void WriteInheritedMemberScenario(InheritedMemberScenario? model, Stream output);

	[BoisReader]
	public static partial IndexedInheritedMemberScenario? ReadIndexedInheritedMemberScenario(Stream source);

	[BoisWriter]
	public static partial void WriteIndexedInheritedMemberScenario(IndexedInheritedMemberScenario? model, Stream output);

	[BoisReader]
	public static partial ContractScenario? ReadContractScenario(Stream source);

	[BoisWriter]
	public static partial void WriteContractScenario(ContractScenario? model, Stream output);

	[BoisReader]
	public static partial ContractFieldsOnlyScenario? ReadContractFieldsOnlyScenario(Stream source);

	[BoisWriter]
	public static partial void WriteContractFieldsOnlyScenario(ContractFieldsOnlyScenario? model, Stream output);

	[BoisReader]
	public static partial ContractPropertiesOnlyScenario? ReadContractPropertiesOnlyScenario(Stream source);

	[BoisWriter]
	public static partial void WriteContractPropertiesOnlyScenario(ContractPropertiesOnlyScenario? model, Stream output);

	[BoisReader]
	public static partial EmptyScenario? ReadEmptyScenario(Stream source);

	[BoisWriter]
	public static partial void WriteEmptyScenario(EmptyScenario? model, Stream output);

	[BoisReader]
	public static partial ScenarioStruct ReadScenarioStruct(Stream source);

	[BoisWriter]
	public static partial void WriteScenarioStruct(ScenarioStruct model, Stream output);

	[BoisReader]
	public static partial List<string>? ReadStringList(Stream source);

	[BoisWriter]
	public static partial void WriteStringList(List<string>? model, Stream output);

	[BoisReader]
	public static partial Dictionary<string, int>? ReadStringIntDictionary(Stream source);

	[BoisWriter]
	public static partial void WriteStringIntDictionary(Dictionary<string, int>? model, Stream output);

	[BoisReader]
	public static partial EmptyStructScenario[]? ReadEmptyStructArray(Stream source);

	[BoisWriter]
	public static partial void WriteEmptyStructArray(EmptyStructScenario[]? model, Stream output);

	[BoisReader]
	public static partial List<EmptyStructScenario>? ReadEmptyStructList(Stream source);

	[BoisWriter]
	public static partial void WriteEmptyStructList(List<EmptyStructScenario>? model, Stream output);

	[BoisReader]
	public static partial int[]? ReadInt32Array(Stream source);

	[BoisWriter]
	public static partial void WriteInt32Array(int[]? model, Stream output);

	[BoisReader]
	public static partial byte[]? ReadByteArray(Stream source);

	[BoisWriter]
	public static partial void WriteByteArray(byte[]? model, Stream output);

	[BoisReader]
	public static partial string? ReadString(Stream source, Encoding encoding);

	[BoisWriter]
	public static partial void WriteString(string? model, Stream output, Encoding encoding);

	[BoisReader]
	public static partial ManyMembersScenario? ReadManyMembersScenario(Stream source);

	[BoisWriter]
	public static partial void WriteManyMembersScenario(ManyMembersScenario? model, Stream output);

	[BoisReader]
	public static partial List<NullItemScenario?>? ReadNullItemList(Stream source);

	[BoisWriter]
	public static partial void WriteNullItemList(List<NullItemScenario?>? model, Stream output);

	[BoisReader]
	public static partial NullItemScenario?[]? ReadNullItemArray(Stream source);

	[BoisWriter]
	public static partial void WriteNullItemArray(NullItemScenario?[]? model, Stream output);

	[BoisReader]
	public static partial NullItemHolderScenario? ReadNullItemHolder(Stream source);

	[BoisWriter]
	public static partial void WriteNullItemHolder(NullItemHolderScenario? model, Stream output);

	[BoisReader]
	public static partial Dictionary<int, NullItemScenario?>? ReadNullItemDictionary(Stream source);

	[BoisWriter]
	public static partial void WriteNullItemDictionary(Dictionary<int, NullItemScenario?>? model, Stream output);
}

// Members listed the way the runtime serializer's reflection lists them: hidden members, non-public setters,
// readonly fields and the order of base class members.

public class MemberOverrideBase
{
	public virtual int Value { get; set; }
}

public sealed class MemberOverrideScenario : MemberOverrideBase
{
	public override int Value { get; set; }
}

public class MemberNewSameTypeBase
{
	public int Value { get; set; }
}

public sealed class MemberNewSameTypeScenario : MemberNewSameTypeBase
{
	public new int Value { get; set; }
}

public class MemberNewOtherTypeBase
{
	public int Value { get; set; }
}

public sealed class MemberNewOtherTypeScenario : MemberNewOtherTypeBase
{
	public new string? Value { get; set; }
}

public class MemberNewFieldSameTypeBase
{
	public int Value;
}

public sealed class MemberNewFieldSameTypeScenario : MemberNewFieldSameTypeBase
{
	public new int Value;
}

public class MemberNewFieldOtherTypeBase
{
	public int Value;
}

public sealed class MemberNewFieldOtherTypeScenario : MemberNewFieldOtherTypeBase
{
	public new string? Value;
}

public class MemberOrderBase
{
	public int BaseField;
	public int BaseProp { get; set; }
}

public sealed class MemberOrderScenario : MemberOrderBase
{
	public int DerivedField;
	public int DerivedProp { get; set; }
}

public sealed class MemberPrivateSetterScenario
{
	public int A { get; private set; }

	public void SetA(int value) => A = value;
}

public class MemberProtectedSetterScenario
{
	public int P { get; protected set; }

	public void SetP(int value) => P = value;
}

public sealed class MemberInternalSetterScenario
{
	public int I { get; internal set; }
}

public sealed class MemberReadonlyFieldScenario
{
	public readonly int R;

	public MemberReadonlyFieldScenario()
	{
	}

	public MemberReadonlyFieldScenario(int r) => R = r;
}

public sealed class MemberInitSetterScenario
{
	public int I { get; init; }
}

public sealed class MemberPrivateGetterScenario
{
	public int W { private get; set; }

	public int PeekW() => W;
}

/// <summary>A set-only property is skipped silently; the runtime serializer can't build a writer for this type.</summary>
public sealed class MemberSetOnlyScenario
{
	private int _x;

	public int X { set { _x = value; } }
	public int Y { get; set; }

	public int PeekX() => _x;
}

public class MemberLevelA
{
	public int Value { get; set; }
}

public class MemberLevelB : MemberLevelA
{
	public new int Value { get; set; }
}

public sealed class MemberThreeLevelScenario : MemberLevelB
{
	public new int Value { get; set; }
}

public class MemberInheritedPrivateSetterBase
{
	public int A { get; private set; }

	public void SetA(int value) => A = value;
}

/// <summary>Reflection doesn't see a base class's private setter, so the runtime serializer skips <c>A</c>.</summary>
public sealed class MemberInheritedPrivateSetterScenario : MemberInheritedPrivateSetterBase
{
	public int B { get; set; }
}

public struct MemberPrivateSetterStruct
{
	public int A { get; private set; }
	public int B { get; set; }
	public int C { private get; set; }

	public void SetA(int value) => A = value;

	public readonly int PeekC() => C;
}

public struct MemberReadonlyFieldStruct
{
	public readonly int R;
	public int Other;

	public MemberReadonlyFieldStruct(int r, int other)
	{
		R = r;
		Other = other;
	}
}

public sealed class MemberGenericPrivateSetter<T>
{
	public T? Value { get; private set; }
	public readonly int R;
	public int Plain { get; set; }

	public MemberGenericPrivateSetter()
	{
	}

	public MemberGenericPrivateSetter(T value, int r)
	{
		Value = value;
		R = r;
	}
}

// Members with the same name in different types, in one generated file: each gets its own accessor.

public class MemberSameNameProtectedBase
{
	public int A { get; protected set; }

	public void SetBaseA(int value) => A = value;
}

public class MemberSameNameProtectedDerived : MemberSameNameProtectedBase
{
	public new int A { get; protected set; }

	public void SetA(int value) => A = value;
}

public sealed class MemberSameNameProtectedHolder
{
	public MemberSameNameProtectedBase? First { get; set; }
	public MemberSameNameProtectedDerived? Second { get; set; }
}

public struct MemberSameNamePrivateStruct
{
	public int A { get; private set; }

	public void SetA(int value) => A = value;
}

public struct MemberSameNameInitStruct
{
	public int A { get; init; }
}

public sealed class MemberSameNameStructHolder
{
	public MemberSameNamePrivateStruct First { get; set; }
	public MemberSameNameInitStruct Second { get; set; }
}

public sealed class MemberSameNameGenericFirst<T>
{
	public T? A { get; private set; }

	public void SetA(T value) => A = value;
}

public sealed class MemberSameNameGenericSecond<T>
{
	public T? A { get; private set; }

	public void SetA(T value) => A = value;
}

public sealed class MemberSameNameGenericHolder
{
	public MemberSameNameGenericFirst<int>? First { get; set; }
	public MemberSameNameGenericSecond<string>? Second { get; set; }
}

/// <summary>Nested objects whose members are reached through accessors, read and written inline.</summary>
public sealed class MemberNestedAccessorScenario
{
	public MemberPrivateSetterStruct Inner { get; set; }
	public MemberReadonlyFieldStruct InnerReadonly { get; set; }
	public MemberNewFieldSameTypeScenario? Hidden { get; set; }
	public MemberPrivateGetterScenario? PrivateGetter { get; private set; }

	public void SetPrivateGetter(MemberPrivateGetterScenario value) => PrivateGetter = value;
}

public static partial class MemberListScenariosBois
{
	[BoisReader]
	public static partial MemberNestedAccessorScenario? ReadNestedAccessor(Stream source);

	[BoisWriter]
	public static partial void WriteNestedAccessor(MemberNestedAccessorScenario? model, Stream output);

	[BoisReader]
	public static partial MemberSameNameProtectedHolder? ReadSameNameProtected(Stream source);

	[BoisWriter]
	public static partial void WriteSameNameProtected(MemberSameNameProtectedHolder? model, Stream output);

	[BoisReader]
	public static partial MemberSameNameStructHolder? ReadSameNameStruct(Stream source);

	[BoisWriter]
	public static partial void WriteSameNameStruct(MemberSameNameStructHolder? model, Stream output);

	[BoisReader]
	public static partial MemberSameNameGenericHolder? ReadSameNameGeneric(Stream source);

	[BoisWriter]
	public static partial void WriteSameNameGeneric(MemberSameNameGenericHolder? model, Stream output);

	[BoisReader]
	public static partial MemberOverrideScenario? ReadOverride(Stream source);

	[BoisWriter]
	public static partial void WriteOverride(MemberOverrideScenario? model, Stream output);

	[BoisReader]
	public static partial MemberNewSameTypeScenario? ReadNewSameType(Stream source);

	[BoisWriter]
	public static partial void WriteNewSameType(MemberNewSameTypeScenario? model, Stream output);

	[BoisReader]
	public static partial MemberNewOtherTypeScenario? ReadNewOtherType(Stream source);

	[BoisWriter]
	public static partial void WriteNewOtherType(MemberNewOtherTypeScenario? model, Stream output);

	[BoisReader]
	public static partial MemberNewFieldSameTypeScenario? ReadNewFieldSameType(Stream source);

	[BoisWriter]
	public static partial void WriteNewFieldSameType(MemberNewFieldSameTypeScenario? model, Stream output);

	[BoisReader]
	public static partial MemberNewFieldOtherTypeScenario? ReadNewFieldOtherType(Stream source);

	[BoisWriter]
	public static partial void WriteNewFieldOtherType(MemberNewFieldOtherTypeScenario? model, Stream output);

	[BoisReader]
	public static partial MemberOrderScenario? ReadOrder(Stream source);

	[BoisWriter]
	public static partial void WriteOrder(MemberOrderScenario? model, Stream output);

	[BoisReader]
	public static partial MemberPrivateSetterScenario? ReadPrivateSetter(Stream source);

	[BoisWriter]
	public static partial void WritePrivateSetter(MemberPrivateSetterScenario? model, Stream output);

	[BoisReader]
	public static partial MemberProtectedSetterScenario? ReadProtectedSetter(Stream source);

	[BoisWriter]
	public static partial void WriteProtectedSetter(MemberProtectedSetterScenario? model, Stream output);

	[BoisReader]
	public static partial MemberInternalSetterScenario? ReadInternalSetter(Stream source);

	[BoisWriter]
	public static partial void WriteInternalSetter(MemberInternalSetterScenario? model, Stream output);

	[BoisReader]
	public static partial MemberReadonlyFieldScenario? ReadReadonlyField(Stream source);

	[BoisWriter]
	public static partial void WriteReadonlyField(MemberReadonlyFieldScenario? model, Stream output);

	[BoisReader]
	public static partial MemberInitSetterScenario? ReadInitSetter(Stream source);

	[BoisWriter]
	public static partial void WriteInitSetter(MemberInitSetterScenario? model, Stream output);

	[BoisReader]
	public static partial MemberPrivateGetterScenario? ReadPrivateGetter(Stream source);

	[BoisWriter]
	public static partial void WritePrivateGetter(MemberPrivateGetterScenario? model, Stream output);

	[BoisReader]
	public static partial MemberSetOnlyScenario? ReadSetOnly(Stream source);

	[BoisWriter]
	public static partial void WriteSetOnly(MemberSetOnlyScenario? model, Stream output);

	[BoisReader]
	public static partial MemberThreeLevelScenario? ReadThreeLevel(Stream source);

	[BoisWriter]
	public static partial void WriteThreeLevel(MemberThreeLevelScenario? model, Stream output);

	[BoisReader]
	public static partial MemberInheritedPrivateSetterScenario? ReadInheritedPrivateSetter(Stream source);

	[BoisWriter]
	public static partial void WriteInheritedPrivateSetter(MemberInheritedPrivateSetterScenario? model, Stream output);

	[BoisReader]
	public static partial MemberPrivateSetterStruct ReadPrivateSetterStruct(Stream source);

	[BoisWriter]
	public static partial void WritePrivateSetterStruct(MemberPrivateSetterStruct model, Stream output);

	[BoisReader]
	public static partial MemberReadonlyFieldStruct ReadReadonlyFieldStruct(Stream source);

	[BoisWriter]
	public static partial void WriteReadonlyFieldStruct(MemberReadonlyFieldStruct model, Stream output);

	[BoisReader]
	public static partial MemberGenericPrivateSetter<string>? ReadGenericPrivateSetter(Stream source);

	[BoisWriter]
	public static partial void WriteGenericPrivateSetter(MemberGenericPrivateSetter<string>? model, Stream output);
}
