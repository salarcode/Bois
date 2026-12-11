using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using G = Salar.Bois.CodeGen;
using R = Salar.Bois;

#nullable disable

namespace Salar.Bois.NetFx.Tests.CodeGenFixtures;

// Every versioned type carries both attribute sets, so the runtime serializer and the source generator work on exactly
// the same type. Bois stores no type names, so writing with one class and reading with another acts like two app versions.

#region Fixtures

public enum VcSmallEnum : byte { None, One, Two }

public enum VcIntEnum { None, Big = 100_000 }

public struct VcPlainStruct
{
	public int A { get; set; }
	public int B { get; set; }
}

public class VcPlainClass
{
	public string Name { get; set; }
	public int Value { get; set; }
}

[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcAddress
{
	[R.BoisMember(1), G.BoisMember(1)]
	public string City { get; set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public string Street { get; set; }
}

[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public struct VcPoint
{
	[R.BoisMember(1), G.BoisMember(1)]
	public int X { get; set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public int Y { get; set; }
}

[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcCustomerV1
{
	[R.BoisMember(1), G.BoisMember(1)]
	public int Id { get; set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public string Name { get; set; }

	[R.BoisMember(3), G.BoisMember(3)]
	public VcAddress Address { get; set; }
}

/// <summary>V1 with Email and Tags added, which keep their constructor values when the data doesn't have them.</summary>
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcCustomerV2
{
	[R.BoisMember(1), G.BoisMember(1)]
	public int Id { get; set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public string Name { get; set; }

	[R.BoisMember(3), G.BoisMember(3)]
	public VcAddress Address { get; set; }

	[R.BoisMember(4), G.BoisMember(4)]
	public string Email { get; set; } = "ctor-email";

	[R.BoisMember(5), G.BoisMember(5)]
	public List<string> Tags { get; set; } = ["ctor-tag"];
}

/// <summary>V2 with Name, Address and Tags removed. Tags was the last slot, so slot 5 is not written.</summary>
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
[R.BoisReserved(2, typeof(string)), G.BoisReserved(2, typeof(string))]
[R.BoisReserved(3, typeof(R.BoisSkip.Contract)), G.BoisReserved(3, typeof(G.BoisSkip.Contract))]
[R.BoisReserved(5, typeof(List<string>)), G.BoisReserved(5, typeof(List<string>))]
public class VcCustomerV3
{
	[R.BoisMember(1), G.BoisMember(1)]
	public int Id { get; set; }

	[R.BoisMember(4), G.BoisMember(4)]
	public string Email { get; set; } = "ctor-email";
}

/// <summary>V1 with the address reserved by its type, so it is skipped by the type's own slots when it is in today's format.</summary>
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
[R.BoisReserved(2, typeof(string)), G.BoisReserved(2, typeof(string))]
[R.BoisReserved(3, typeof(VcAddress)), G.BoisReserved(3, typeof(VcAddress))]
public class VcCustomerV3Typed
{
	[R.BoisMember(1), G.BoisMember(1)]
	public int Id { get; set; }

	[R.BoisMember(4), G.BoisMember(4)]
	public string Email { get; set; } = "ctor-email";
}

/// <summary>The same members as <see cref="VcCustomerV1"/> in the same order, before it became versioned.</summary>
public class VcLegacyCustomer
{
	public int Id { get; set; }
	public string Name { get; set; }
	public VcLegacyAddress Address { get; set; }
}

public class VcLegacyAddress
{
	public string City { get; set; }
	public string Street { get; set; }
}

/// <summary>A normal class holding versioned objects, and <see cref="VcPlainOuterOld"/> is how it looked before.</summary>
public class VcPlainOuter
{
	public int Id { get; set; }
	public VcAddress Address { get; set; }
	public List<VcAddress> Items { get; set; }
}

public class VcPlainOuterOld
{
	public int Id { get; set; }
	public VcLegacyAddress Address { get; set; }
	public List<VcLegacyAddress> Items { get; set; }
}

[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
[R.BoisReserved(2, typeof(string)), G.BoisReserved(2, typeof(string))]
[R.BoisReserved(4, typeof(R.BoisSkip.Contract)), G.BoisReserved(4, typeof(G.BoisSkip.Contract))]
public class VcOrder
{
	[R.BoisMember(1), G.BoisMember(1)]
	public int Id { get; set; }

	[R.BoisMember(3), G.BoisMember(3)]
	public decimal? Discount { get; set; }

	[R.BoisMember(5), G.BoisMember(5)]
	public List<VcAddress> Lines { get; set; }

	[R.BoisMember(false), G.BoisMember(false)]
	public string DisplayText { get; set; }
}

// each of these types is used once, so it is read inline, and they all have members of the same names
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcDeep
{
	[R.BoisMember(1), G.BoisMember(1)]
	public VcLevel1 Child { get; set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public List<int> Items { get; set; }
}

[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcLevel1
{
	[R.BoisMember(1), G.BoisMember(1)]
	public VcLevel2 Child { get; set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public List<int> Items { get; set; }
}

[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcLevel2
{
	[R.BoisMember(1), G.BoisMember(1)]
	public int Value { get; set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public List<int> Items { get; set; }
}

/// <summary>The address is used once, so it is read inline.</summary>
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcNestOnce
{
	[R.BoisMember(1), G.BoisMember(1)]
	public VcAddress Home { get; set; }
}

/// <summary>The address is used twice, so it is read by a function.</summary>
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcNestTwice
{
	[R.BoisMember(1), G.BoisMember(1)]
	public VcAddress Home { get; set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public VcAddress Work { get; set; }
}

/// <summary>A versioned class holding normal classes and structs.</summary>
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcHolder
{
	[R.BoisMember(1), G.BoisMember(1)]
	public VcPlainClass Plain { get; set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public VcPlainStruct Struct { get; set; }

	[R.BoisMember(3), G.BoisMember(3)]
	public List<VcPlainClass> List { get; set; }
}

[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcItemV1
{
	[R.BoisMember(1), G.BoisMember(1)]
	public int Value { get; set; }
}

[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcItemV2
{
	[R.BoisMember(1), G.BoisMember(1)]
	public int Value { get; set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public string Note { get; set; } = "ctor-note";
}

[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcBagV1
{
	[R.BoisMember(1), G.BoisMember(1)]
	public List<VcItemV1> Items { get; set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public Dictionary<string, VcItemV1> ByName { get; set; }

	[R.BoisMember(3), G.BoisMember(3)]
	public VcItemV1[] Array { get; set; }
}

[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcBagV2
{
	[R.BoisMember(1), G.BoisMember(1)]
	public List<VcItemV2> Items { get; set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public Dictionary<string, VcItemV2> ByName { get; set; }

	[R.BoisMember(3), G.BoisMember(3)]
	public VcItemV2[] Array { get; set; }
}

[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcShape
{
	[R.BoisMember(1), G.BoisMember(1)]
	public VcPoint Center { get; set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public List<VcPoint> Points { get; set; }
}

/// <summary>A nullable versioned struct between two other slots.</summary>
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcCornerV1
{
	[R.BoisMember(1), G.BoisMember(1)]
	public int Id { get; set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public VcPoint? Corner { get; set; }

	[R.BoisMember(3), G.BoisMember(3)]
	public int Tail { get; set; }
}

/// <summary><see cref="VcCornerV1"/> with the nullable versioned struct removed.</summary>
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
[R.BoisReserved(2, typeof(VcPoint?)), G.BoisReserved(2, typeof(VcPoint?))]
public class VcCornerV2
{
	[R.BoisMember(1), G.BoisMember(1)]
	public int Id { get; set; }

	[R.BoisMember(3), G.BoisMember(3)]
	public int Tail { get; set; }
}

/// <summary>Contains itself once, and can be bigger than 63 bytes, so it has the long prefix.</summary>
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcNode
{
	[R.BoisMember(1), G.BoisMember(1)]
	public string Text { get; set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public VcNode Next { get; set; }
}

// types that contain themselves, once or through each other, which would be inlined forever
public class VcSelf
{
	public int Value { get; set; }
	public VcSelf Next { get; set; }
}

public class VcPingA
{
	public VcPingB B { get; set; }
}

public class VcPingB
{
	public VcPingA A { get; set; }
	public int Value { get; set; }
}

[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcVPingA
{
	[R.BoisMember(1), G.BoisMember(1)]
	public VcVPingB B { get; set; }
}

[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcVPingB
{
	[R.BoisMember(1), G.BoisMember(1)]
	public VcVPingA A { get; set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public int Value { get; set; }
}

// each versioned class in a hierarchy numbers its own slots from 1, and is written as its own block
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
[R.BoisReserved(2, typeof(Guid?)), G.BoisReserved(2, typeof(Guid?))]
public class VcBase
{
	[R.BoisMember(1), G.BoisMember(1)]
	public int BaseValue { get; set; }
}

[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcDerived : VcBase
{
	[R.BoisMember(1), G.BoisMember(1)]
	public string Name { get; set; }
}

/// <summary><see cref="VcDerived"/> before its classes became versioned. Today's member order is Name, then BaseValue.</summary>
public class VcLegacyBase
{
	public int BaseValue { get; set; }
}

public class VcLegacyDerived : VcLegacyBase
{
	public string Name { get; set; }
}

/// <summary>A versioned holder of hierarchy objects, written before they became versioned.</summary>
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcLegacyDerivedHolder
{
	[R.BoisMember(1), G.BoisMember(1)]
	public List<VcLegacyDerived> Items { get; set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public int Tail { get; set; }
}

/// <summary><see cref="VcLegacyDerivedHolder"/> after the items became versioned.</summary>
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcDerivedHolder
{
	[R.BoisMember(1), G.BoisMember(1)]
	public List<VcDerived> Items { get; set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public int Tail { get; set; }
}

/// <summary><see cref="VcDerivedHolder"/> with the items removed, so they are skipped by their type.</summary>
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
[R.BoisReserved(1, typeof(List<VcDerived>)), G.BoisReserved(1, typeof(List<VcDerived>))]
public class VcDerivedHolderRemoved
{
	[R.BoisMember(2), G.BoisMember(2)]
	public int Tail { get; set; }
}

/// <summary>Three versioned levels, with a class that is not versioned and has no serialized members between them.</summary>
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcChainA
{
	[R.BoisMember(1), G.BoisMember(1)]
	public int A { get; set; }
}

[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcChainB : VcChainA
{
	[R.BoisMember(1), G.BoisMember(1)]
	public string B { get; set; }
}

public class VcChainMiddle : VcChainB
{
	[R.BoisMember(false), G.BoisMember(false)]
	public string Ignored { get; set; }

	public int Computed => Ignored?.Length ?? 0;
}

[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcChainC : VcChainMiddle
{
	[R.BoisMember(1), G.BoisMember(1)]
	public int C { get; set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public string Note { get; set; }
}

/// <summary>A versioned base with no members yet. It writes an empty block.</summary>
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcEmptyBase
{
}

[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcOnEmptyBase : VcEmptyBase
{
	[R.BoisMember(1), G.BoisMember(1)]
	public int Value { get; set; }
}

/// <summary>An override belongs to the class that first declares the member.</summary>
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcVirtualBase
{
	[R.BoisMember(1), G.BoisMember(1)]
	public virtual string Name { get; set; }
}

[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcOverride : VcVirtualBase
{
	[R.BoisMember(1), G.BoisMember(1)]
	public int Extra { get; set; }

	public override string Name { get; set; }
}

/// <summary>
/// A derived member hides a base member of the same name and type with <c>new</c>. Each class's slot is the member
/// declared on that class, so the base slot is the hidden base member.
/// </summary>
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcHideBase
{
	[R.BoisMember(1), G.BoisMember(1)]
	public int Value { get; set; }
}

[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcHideDerived : VcHideBase
{
	[R.BoisMember(1), G.BoisMember(1)]
	public new int Value { get; set; }
}

/// <summary>Hidden fields, where the derived field has a different type.</summary>
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcHideFieldBase
{
	[R.BoisMember(1), G.BoisMember(1)]
	public int Value;
}

[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcHideFieldDerived : VcHideFieldBase
{
	[R.BoisMember(1), G.BoisMember(1)]
	public new string Value;
}

/// <summary>A generic base with a property and a field, both hidden by members of other types.</summary>
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcHideGenericBase<T>
{
	[R.BoisMember(1), G.BoisMember(1)]
	public T Value { get; set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public int Count;
}

[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcHideGenericDerived : VcHideGenericBase<string>
{
	[R.BoisMember(1), G.BoisMember(1)]
	public new int Value { get; set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public new string Count;
}

/// <summary>Every kind of value, in slots 1 to 36, then a tail slot.</summary>
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcAllV1
{
	[R.BoisMember(1), G.BoisMember(1)]
	public int Int { get; set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public long? NullableLong { get; set; }

	[R.BoisMember(3), G.BoisMember(3)]
	public string String { get; set; }

	[R.BoisMember(4), G.BoisMember(4)]
	public byte[] Bytes { get; set; }

	[R.BoisMember(5), G.BoisMember(5)]
	public decimal Decimal { get; set; }

	[R.BoisMember(6), G.BoisMember(6)]
	public double? NullableDouble { get; set; }

	[R.BoisMember(7), G.BoisMember(7)]
	public float Float { get; set; }

	[R.BoisMember(8), G.BoisMember(8)]
	public bool Bool { get; set; }

	[R.BoisMember(9), G.BoisMember(9)]
	public char Char { get; set; }

	[R.BoisMember(10), G.BoisMember(10)]
	public Guid Guid { get; set; }

	[R.BoisMember(11), G.BoisMember(11)]
	public Guid? NullableGuid { get; set; }

	[R.BoisMember(12), G.BoisMember(12)]
	public DateTime DateTime { get; set; }

	[R.BoisMember(13), G.BoisMember(13)]
	public DateTimeOffset? NullableDateTimeOffset { get; set; }

	[R.BoisMember(14), G.BoisMember(14)]
	public TimeSpan TimeSpan { get; set; }

	[R.BoisMember(15), G.BoisMember(15)]
	public VcSmallEnum SmallEnum { get; set; }

	[R.BoisMember(16), G.BoisMember(16)]
	public VcIntEnum? NullableIntEnum { get; set; }

	[R.BoisMember(17), G.BoisMember(17)]
	public List<int> IntList { get; set; }

	[R.BoisMember(18), G.BoisMember(18)]
	public List<string> StringList { get; set; }

	[R.BoisMember(19), G.BoisMember(19)]
	public int[] IntArray { get; set; }

	[R.BoisMember(20), G.BoisMember(20)]
	public Dictionary<string, int> Dictionary { get; set; }

	[R.BoisMember(21), G.BoisMember(21)]
	public VcAddress Versioned { get; set; }

	[R.BoisMember(22), G.BoisMember(22)]
	public VcPoint VersionedStruct { get; set; }

	[R.BoisMember(23), G.BoisMember(23)]
	public VcPlainStruct PlainStruct { get; set; }

	[R.BoisMember(24), G.BoisMember(24)]
	public VcPlainClass PlainClass { get; set; }

	[R.BoisMember(25), G.BoisMember(25)]
	public List<VcPlainClass> PlainClassList { get; set; }

	[R.BoisMember(26), G.BoisMember(26)]
	public Uri Uri { get; set; }

	[R.BoisMember(27), G.BoisMember(27)]
	public DateOnly DateOnly { get; set; }

	[R.BoisMember(28), G.BoisMember(28)]
	public short Short { get; set; }

	[R.BoisMember(29), G.BoisMember(29)]
	public ulong ULong { get; set; }

	[R.BoisMember(30), G.BoisMember(30)]
	public sbyte SByte { get; set; }

	[R.BoisMember(31), G.BoisMember(31)]
	public byte Byte { get; set; }

	[R.BoisMember(32), G.BoisMember(32)]
	public List<bool> BoolList { get; set; }

	[R.BoisMember(33), G.BoisMember(33)]
	public NameValueCollection Headers { get; set; }

	[R.BoisMember(34), G.BoisMember(34)]
	public List<VcAddress> VersionedList { get; set; }

	[R.BoisMember(35), G.BoisMember(35)]
	public Dictionary<string, VcAddress> VersionedDictionary { get; set; }

	[R.BoisMember(36), G.BoisMember(36)]
	public VcAddress RemovedClass { get; set; }

	[R.BoisMember(37), G.BoisMember(37)]
	public int Tail { get; set; }
}

/// <summary><see cref="VcAllV1"/> with every member but the tail removed, each reserved by its type.</summary>
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
[R.BoisReserved(1, typeof(int)), G.BoisReserved(1, typeof(int))]
[R.BoisReserved(2, typeof(long?)), G.BoisReserved(2, typeof(long?))]
[R.BoisReserved(3, typeof(string)), G.BoisReserved(3, typeof(string))]
[R.BoisReserved(4, typeof(byte[])), G.BoisReserved(4, typeof(byte[]))]
[R.BoisReserved(5, typeof(decimal)), G.BoisReserved(5, typeof(decimal))]
[R.BoisReserved(6, typeof(double?)), G.BoisReserved(6, typeof(double?))]
[R.BoisReserved(7, typeof(float)), G.BoisReserved(7, typeof(float))]
[R.BoisReserved(8, typeof(bool)), G.BoisReserved(8, typeof(bool))]
[R.BoisReserved(9, typeof(char)), G.BoisReserved(9, typeof(char))]
[R.BoisReserved(10, typeof(Guid)), G.BoisReserved(10, typeof(Guid))]
[R.BoisReserved(11, typeof(Guid?)), G.BoisReserved(11, typeof(Guid?))]
[R.BoisReserved(12, typeof(DateTime)), G.BoisReserved(12, typeof(DateTime))]
[R.BoisReserved(13, typeof(DateTimeOffset?)), G.BoisReserved(13, typeof(DateTimeOffset?))]
[R.BoisReserved(14, typeof(TimeSpan)), G.BoisReserved(14, typeof(TimeSpan))]
[R.BoisReserved(15, typeof(VcSmallEnum)), G.BoisReserved(15, typeof(VcSmallEnum))]
[R.BoisReserved(16, typeof(VcIntEnum?)), G.BoisReserved(16, typeof(VcIntEnum?))]
[R.BoisReserved(17, typeof(List<int>)), G.BoisReserved(17, typeof(List<int>))]
[R.BoisReserved(18, typeof(List<string>)), G.BoisReserved(18, typeof(List<string>))]
[R.BoisReserved(19, typeof(int[])), G.BoisReserved(19, typeof(int[]))]
[R.BoisReserved(20, typeof(Dictionary<string, int>)), G.BoisReserved(20, typeof(Dictionary<string, int>))]
[R.BoisReserved(21, typeof(VcAddress)), G.BoisReserved(21, typeof(VcAddress))]
[R.BoisReserved(22, typeof(VcPoint)), G.BoisReserved(22, typeof(VcPoint))]
[R.BoisReserved(23, typeof(VcPlainStruct)), G.BoisReserved(23, typeof(VcPlainStruct))]
[R.BoisReserved(24, typeof(VcPlainClass)), G.BoisReserved(24, typeof(VcPlainClass))]
[R.BoisReserved(25, typeof(List<VcPlainClass>)), G.BoisReserved(25, typeof(List<VcPlainClass>))]
[R.BoisReserved(26, typeof(Uri)), G.BoisReserved(26, typeof(Uri))]
[R.BoisReserved(27, typeof(DateOnly)), G.BoisReserved(27, typeof(DateOnly))]
[R.BoisReserved(28, typeof(short)), G.BoisReserved(28, typeof(short))]
[R.BoisReserved(29, typeof(ulong)), G.BoisReserved(29, typeof(ulong))]
[R.BoisReserved(30, typeof(sbyte)), G.BoisReserved(30, typeof(sbyte))]
[R.BoisReserved(31, typeof(byte)), G.BoisReserved(31, typeof(byte))]
[R.BoisReserved(32, typeof(List<bool>)), G.BoisReserved(32, typeof(List<bool>))]
[R.BoisReserved(33, typeof(NameValueCollection)), G.BoisReserved(33, typeof(NameValueCollection))]
[R.BoisReserved(34, typeof(List<VcAddress>)), G.BoisReserved(34, typeof(List<VcAddress>))]
[R.BoisReserved(35, typeof(Dictionary<string, VcAddress>)), G.BoisReserved(35, typeof(Dictionary<string, VcAddress>))]
[R.BoisReserved(36, typeof(R.BoisSkip.Contract)), G.BoisReserved(36, typeof(G.BoisSkip.Contract))]
public class VcAllV2
{
	[R.BoisMember(37), G.BoisMember(37)]
	public int Tail { get; set; }
}

/// <summary>
/// Numbered members with init-only, private and protected setters, and a readonly field. They are written like any
/// other member. The excluded ones are not written.
/// </summary>
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcAccess
{
	public VcAccess()
	{
	}

	public VcAccess(string privateSet, string protectedSet, int readOnly, bool setExcluded = false)
	{
		PrivateSet = privateSet;
		ProtectedSet = protectedSet;
		ReadOnlyField = readOnly;
		if (setExcluded)
		{
			ExcludedPrivateSet = privateSet;
			ExcludedReadOnly = readOnly;
		}
	}

	[R.BoisMember(1), G.BoisMember(1)]
	public int Id { get; set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public string InitOnly { get; init; }

	[R.BoisMember(3), G.BoisMember(3)]
	public string PrivateSet { get; private set; }

	[R.BoisMember(4), G.BoisMember(4)]
	public string ProtectedSet { get; protected set; }

	[R.BoisMember(5), G.BoisMember(5)]
	public readonly int ReadOnlyField;

	[R.BoisMember(false), G.BoisMember(false)]
	public string ExcludedInit { get; init; }

	[R.BoisMember(false), G.BoisMember(false)]
	public string ExcludedPrivateSet { get; private set; }

	[R.BoisMember(false), G.BoisMember(false)]
	public readonly int ExcludedReadOnly;

	public int Computed => Id + 1;
}

/// <summary><see cref="VcAccess"/> with public setters and no excluded members, so it writes the same bytes.</summary>
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcAccessMirror
{
	[R.BoisMember(1), G.BoisMember(1)]
	public int Id { get; set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public string InitOnly { get; set; }

	[R.BoisMember(3), G.BoisMember(3)]
	public string PrivateSet { get; set; }

	[R.BoisMember(4), G.BoisMember(4)]
	public string ProtectedSet { get; set; }

	[R.BoisMember(5), G.BoisMember(5)]
	public int ReadOnlyField;
}

/// <summary>The same kinds of members in a versioned base class.</summary>
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcAccessBase
{
	public VcAccessBase()
	{
	}

	public VcAccessBase(string privateSet, int readOnly, bool setExcluded)
	{
		PrivateSet = privateSet;
		ReadOnlyField = readOnly;
		if (setExcluded)
			ExcludedPrivateSet = privateSet;
	}

	[R.BoisMember(1), G.BoisMember(1)]
	public string InitOnly { get; init; }

	[R.BoisMember(2), G.BoisMember(2)]
	public string PrivateSet { get; private set; }

	[R.BoisMember(3), G.BoisMember(3)]
	public string ProtectedSet { get; protected set; }

	[R.BoisMember(4), G.BoisMember(4)]
	public readonly int ReadOnlyField;

	[R.BoisMember(false), G.BoisMember(false)]
	public string ExcludedPrivateSet { get; private set; }
}

[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcAccessDerived : VcAccessBase
{
	public VcAccessDerived()
	{
	}

	public VcAccessDerived(string privateSet, string protectedSet, int readOnly, string ownPrivateSet, bool setExcluded = false)
		: base(privateSet, readOnly, setExcluded)
	{
		ProtectedSet = protectedSet;
		OwnPrivateSet = ownPrivateSet;
	}

	[R.BoisMember(1), G.BoisMember(1)]
	public string OwnPrivateSet { get; private set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public int Id { get; set; }
}

/// <summary>Numbered init-only, private-set and readonly members in a versioned struct.</summary>
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public struct VcAccessStruct
{
	public VcAccessStruct(string privateSet, int readOnly)
	{
		PrivateSet = privateSet;
		ReadOnlyField = readOnly;
	}

	[R.BoisMember(1), G.BoisMember(1)]
	public int Id { get; set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public string InitOnly { get; init; }

	[R.BoisMember(3), G.BoisMember(3)]
	public string PrivateSet { get; private set; }

	[R.BoisMember(4), G.BoisMember(4)]
	public readonly int ReadOnlyField;

	[R.BoisMember(false), G.BoisMember(false)]
	public string ExcludedInit { get; init; }
}

/// <summary><see cref="VcAccessStruct"/> with public setters and no excluded member, so it writes the same bytes.</summary>
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public struct VcAccessStructMirror
{
	[R.BoisMember(1), G.BoisMember(1)]
	public int Id { get; set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public string InitOnly { get; set; }

	[R.BoisMember(3), G.BoisMember(3)]
	public string PrivateSet { get; set; }

	[R.BoisMember(4), G.BoisMember(4)]
	public int ReadOnlyField;
}

/// <summary>A versioned class holding <see cref="VcAccessStruct"/>, so the struct is written from a member.</summary>
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class VcAccessStructHolder
{
	[R.BoisMember(1), G.BoisMember(1)]
	public VcAccessStruct Value { get; set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public List<VcAccessStruct> Items { get; set; }
}

#endregion

/// <summary>
/// The generated readers and writers: a stream, a byte array and a span for each root type.
/// </summary>
public static partial class VersionedScenariosBois
{
	[G.BoisWriter] public static partial void WriteCustomerV1(VcCustomerV1 model, Stream output);
	[G.BoisWriter] public static partial void WriteCustomerV1(VcCustomerV1 model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteCustomerV1(VcCustomerV1 model, Span<byte> output);
	[G.BoisReader] public static partial VcCustomerV1 ReadCustomerV1(Stream source);
	[G.BoisReader] public static partial VcCustomerV1 ReadCustomerV1(byte[] buffer);
	[G.BoisReader] public static partial VcCustomerV1 ReadCustomerV1(ReadOnlySpan<byte> source);
	[G.BoisReader] public static partial VcCustomerV1 ReadCustomerV1(Salar.BinaryBuffers.BufferReaderBase reader);

	[G.BoisWriter] public static partial void WriteCustomerV2(VcCustomerV2 model, Stream output);
	[G.BoisWriter] public static partial void WriteCustomerV2(VcCustomerV2 model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteCustomerV2(VcCustomerV2 model, Span<byte> output);
	[G.BoisReader] public static partial VcCustomerV2 ReadCustomerV2(Stream source);
	[G.BoisReader] public static partial VcCustomerV2 ReadCustomerV2(byte[] buffer);
	[G.BoisReader] public static partial VcCustomerV2 ReadCustomerV2(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteCustomerV3(VcCustomerV3 model, Stream output);
	[G.BoisWriter] public static partial void WriteCustomerV3(VcCustomerV3 model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteCustomerV3(VcCustomerV3 model, Span<byte> output);
	[G.BoisReader] public static partial VcCustomerV3 ReadCustomerV3(Stream source);
	[G.BoisReader] public static partial VcCustomerV3 ReadCustomerV3(byte[] buffer);
	[G.BoisReader] public static partial VcCustomerV3 ReadCustomerV3(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteCustomerV3Typed(VcCustomerV3Typed model, Stream output);
	[G.BoisWriter] public static partial void WriteCustomerV3Typed(VcCustomerV3Typed model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteCustomerV3Typed(VcCustomerV3Typed model, Span<byte> output);
	[G.BoisReader] public static partial VcCustomerV3Typed ReadCustomerV3Typed(Stream source);
	[G.BoisReader] public static partial VcCustomerV3Typed ReadCustomerV3Typed(byte[] buffer);
	[G.BoisReader] public static partial VcCustomerV3Typed ReadCustomerV3Typed(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteAddresses(List<VcAddress> model, Stream output);
	[G.BoisWriter] public static partial void WriteAddresses(List<VcAddress> model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteAddresses(List<VcAddress> model, Span<byte> output);
	[G.BoisReader] public static partial List<VcAddress> ReadAddresses(Stream source);
	[G.BoisReader] public static partial List<VcAddress> ReadAddresses(byte[] buffer);
	[G.BoisReader] public static partial List<VcAddress> ReadAddresses(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteLegacyCustomer(VcLegacyCustomer model, Stream output);
	[G.BoisWriter] public static partial void WriteLegacyCustomer(VcLegacyCustomer model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteLegacyCustomer(VcLegacyCustomer model, Span<byte> output);
	[G.BoisReader] public static partial VcLegacyCustomer ReadLegacyCustomer(Stream source);
	[G.BoisReader] public static partial VcLegacyCustomer ReadLegacyCustomer(byte[] buffer);
	[G.BoisReader] public static partial VcLegacyCustomer ReadLegacyCustomer(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WritePlainOuter(VcPlainOuter model, Stream output);
	[G.BoisWriter] public static partial void WritePlainOuter(VcPlainOuter model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WritePlainOuter(VcPlainOuter model, Span<byte> output);
	[G.BoisReader] public static partial VcPlainOuter ReadPlainOuter(Stream source);
	[G.BoisReader] public static partial VcPlainOuter ReadPlainOuter(byte[] buffer);
	[G.BoisReader] public static partial VcPlainOuter ReadPlainOuter(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WritePlainOuterOld(VcPlainOuterOld model, Stream output);
	[G.BoisWriter] public static partial void WritePlainOuterOld(VcPlainOuterOld model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WritePlainOuterOld(VcPlainOuterOld model, Span<byte> output);
	[G.BoisReader] public static partial VcPlainOuterOld ReadPlainOuterOld(Stream source);
	[G.BoisReader] public static partial VcPlainOuterOld ReadPlainOuterOld(byte[] buffer);
	[G.BoisReader] public static partial VcPlainOuterOld ReadPlainOuterOld(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteOrder(VcOrder model, Stream output);
	[G.BoisWriter] public static partial void WriteOrder(VcOrder model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteOrder(VcOrder model, Span<byte> output);
	[G.BoisReader] public static partial VcOrder ReadOrder(Stream source);
	[G.BoisReader] public static partial VcOrder ReadOrder(byte[] buffer);
	[G.BoisReader] public static partial VcOrder ReadOrder(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteDeep(VcDeep model, Stream output);
	[G.BoisWriter] public static partial void WriteDeep(VcDeep model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteDeep(VcDeep model, Span<byte> output);
	[G.BoisReader] public static partial VcDeep ReadDeep(Stream source);
	[G.BoisReader] public static partial VcDeep ReadDeep(byte[] buffer);
	[G.BoisReader] public static partial VcDeep ReadDeep(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteNestOnce(VcNestOnce model, Stream output);
	[G.BoisWriter] public static partial void WriteNestOnce(VcNestOnce model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteNestOnce(VcNestOnce model, Span<byte> output);
	[G.BoisReader] public static partial VcNestOnce ReadNestOnce(Stream source);
	[G.BoisReader] public static partial VcNestOnce ReadNestOnce(byte[] buffer);
	[G.BoisReader] public static partial VcNestOnce ReadNestOnce(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteNestTwice(VcNestTwice model, Stream output);
	[G.BoisWriter] public static partial void WriteNestTwice(VcNestTwice model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteNestTwice(VcNestTwice model, Span<byte> output);
	[G.BoisReader] public static partial VcNestTwice ReadNestTwice(Stream source);
	[G.BoisReader] public static partial VcNestTwice ReadNestTwice(byte[] buffer);
	[G.BoisReader] public static partial VcNestTwice ReadNestTwice(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteHolder(VcHolder model, Stream output);
	[G.BoisWriter] public static partial void WriteHolder(VcHolder model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteHolder(VcHolder model, Span<byte> output);
	[G.BoisReader] public static partial VcHolder ReadHolder(Stream source);
	[G.BoisReader] public static partial VcHolder ReadHolder(byte[] buffer);
	[G.BoisReader] public static partial VcHolder ReadHolder(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteBagV1(VcBagV1 model, Stream output);
	[G.BoisWriter] public static partial void WriteBagV1(VcBagV1 model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteBagV1(VcBagV1 model, Span<byte> output);
	[G.BoisReader] public static partial VcBagV1 ReadBagV1(Stream source);
	[G.BoisReader] public static partial VcBagV1 ReadBagV1(byte[] buffer);
	[G.BoisReader] public static partial VcBagV1 ReadBagV1(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteBagV2(VcBagV2 model, Stream output);
	[G.BoisWriter] public static partial void WriteBagV2(VcBagV2 model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteBagV2(VcBagV2 model, Span<byte> output);
	[G.BoisReader] public static partial VcBagV2 ReadBagV2(Stream source);
	[G.BoisReader] public static partial VcBagV2 ReadBagV2(byte[] buffer);
	[G.BoisReader] public static partial VcBagV2 ReadBagV2(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WritePoint(VcPoint model, Stream output);
	[G.BoisWriter] public static partial void WritePoint(VcPoint model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WritePoint(VcPoint model, Span<byte> output);
	[G.BoisReader] public static partial VcPoint ReadPoint(Stream source);
	[G.BoisReader] public static partial VcPoint ReadPoint(byte[] buffer);
	[G.BoisReader] public static partial VcPoint ReadPoint(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteShape(VcShape model, Stream output);
	[G.BoisWriter] public static partial void WriteShape(VcShape model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteShape(VcShape model, Span<byte> output);
	[G.BoisReader] public static partial VcShape ReadShape(Stream source);
	[G.BoisReader] public static partial VcShape ReadShape(byte[] buffer);
	[G.BoisReader] public static partial VcShape ReadShape(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteCornerV1(VcCornerV1 model, Stream output);
	[G.BoisWriter] public static partial void WriteCornerV1(VcCornerV1 model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteCornerV1(VcCornerV1 model, Span<byte> output);
	[G.BoisReader] public static partial VcCornerV1 ReadCornerV1(Stream source);
	[G.BoisReader] public static partial VcCornerV1 ReadCornerV1(byte[] buffer);
	[G.BoisReader] public static partial VcCornerV1 ReadCornerV1(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteCornerV2(VcCornerV2 model, Stream output);
	[G.BoisWriter] public static partial void WriteCornerV2(VcCornerV2 model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteCornerV2(VcCornerV2 model, Span<byte> output);
	[G.BoisReader] public static partial VcCornerV2 ReadCornerV2(Stream source);
	[G.BoisReader] public static partial VcCornerV2 ReadCornerV2(byte[] buffer);
	[G.BoisReader] public static partial VcCornerV2 ReadCornerV2(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteNode(VcNode model, Stream output);
	[G.BoisWriter] public static partial void WriteNode(VcNode model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteNode(VcNode model, Span<byte> output);
	[G.BoisReader] public static partial VcNode ReadNode(Stream source);
	[G.BoisReader] public static partial VcNode ReadNode(byte[] buffer);
	[G.BoisReader] public static partial VcNode ReadNode(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteSelf(VcSelf model, Stream output);
	[G.BoisWriter] public static partial void WriteSelf(VcSelf model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteSelf(VcSelf model, Span<byte> output);
	[G.BoisReader] public static partial VcSelf ReadSelf(Stream source);
	[G.BoisReader] public static partial VcSelf ReadSelf(byte[] buffer);
	[G.BoisReader] public static partial VcSelf ReadSelf(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WritePing(VcPingA model, Stream output);
	[G.BoisWriter] public static partial void WritePing(VcPingA model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WritePing(VcPingA model, Span<byte> output);
	[G.BoisReader] public static partial VcPingA ReadPing(Stream source);
	[G.BoisReader] public static partial VcPingA ReadPing(byte[] buffer);
	[G.BoisReader] public static partial VcPingA ReadPing(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteVPing(VcVPingA model, Stream output);
	[G.BoisWriter] public static partial void WriteVPing(VcVPingA model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteVPing(VcVPingA model, Span<byte> output);
	[G.BoisReader] public static partial VcVPingA ReadVPing(Stream source);
	[G.BoisReader] public static partial VcVPingA ReadVPing(byte[] buffer);
	[G.BoisReader] public static partial VcVPingA ReadVPing(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteDerived(VcDerived model, Stream output);
	[G.BoisWriter] public static partial void WriteDerived(VcDerived model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteDerived(VcDerived model, Span<byte> output);
	[G.BoisReader] public static partial VcDerived ReadDerived(Stream source);
	[G.BoisReader] public static partial VcDerived ReadDerived(byte[] buffer);
	[G.BoisReader] public static partial VcDerived ReadDerived(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteLegacyDerived(VcLegacyDerived model, Stream output);
	[G.BoisWriter] public static partial void WriteLegacyDerived(VcLegacyDerived model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteLegacyDerived(VcLegacyDerived model, Span<byte> output);
	[G.BoisReader] public static partial VcLegacyDerived ReadLegacyDerived(Stream source);
	[G.BoisReader] public static partial VcLegacyDerived ReadLegacyDerived(byte[] buffer);
	[G.BoisReader] public static partial VcLegacyDerived ReadLegacyDerived(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteLegacyDerivedHolder(VcLegacyDerivedHolder model, Stream output);
	[G.BoisWriter] public static partial void WriteLegacyDerivedHolder(VcLegacyDerivedHolder model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteLegacyDerivedHolder(VcLegacyDerivedHolder model, Span<byte> output);
	[G.BoisReader] public static partial VcLegacyDerivedHolder ReadLegacyDerivedHolder(Stream source);
	[G.BoisReader] public static partial VcLegacyDerivedHolder ReadLegacyDerivedHolder(byte[] buffer);
	[G.BoisReader] public static partial VcLegacyDerivedHolder ReadLegacyDerivedHolder(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteDerivedHolder(VcDerivedHolder model, Stream output);
	[G.BoisWriter] public static partial void WriteDerivedHolder(VcDerivedHolder model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteDerivedHolder(VcDerivedHolder model, Span<byte> output);
	[G.BoisReader] public static partial VcDerivedHolder ReadDerivedHolder(Stream source);
	[G.BoisReader] public static partial VcDerivedHolder ReadDerivedHolder(byte[] buffer);
	[G.BoisReader] public static partial VcDerivedHolder ReadDerivedHolder(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteDerivedHolderRemoved(VcDerivedHolderRemoved model, Stream output);
	[G.BoisWriter] public static partial void WriteDerivedHolderRemoved(VcDerivedHolderRemoved model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteDerivedHolderRemoved(VcDerivedHolderRemoved model, Span<byte> output);
	[G.BoisReader] public static partial VcDerivedHolderRemoved ReadDerivedHolderRemoved(Stream source);
	[G.BoisReader] public static partial VcDerivedHolderRemoved ReadDerivedHolderRemoved(byte[] buffer);
	[G.BoisReader] public static partial VcDerivedHolderRemoved ReadDerivedHolderRemoved(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteChainC(VcChainC model, Stream output);
	[G.BoisWriter] public static partial void WriteChainC(VcChainC model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteChainC(VcChainC model, Span<byte> output);
	[G.BoisReader] public static partial VcChainC ReadChainC(Stream source);
	[G.BoisReader] public static partial VcChainC ReadChainC(byte[] buffer);
	[G.BoisReader] public static partial VcChainC ReadChainC(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteChainB(VcChainB model, Stream output);
	[G.BoisWriter] public static partial void WriteChainB(VcChainB model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteChainB(VcChainB model, Span<byte> output);
	[G.BoisReader] public static partial VcChainB ReadChainB(Stream source);
	[G.BoisReader] public static partial VcChainB ReadChainB(byte[] buffer);
	[G.BoisReader] public static partial VcChainB ReadChainB(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteOnEmptyBase(VcOnEmptyBase model, Stream output);
	[G.BoisWriter] public static partial void WriteOnEmptyBase(VcOnEmptyBase model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteOnEmptyBase(VcOnEmptyBase model, Span<byte> output);
	[G.BoisReader] public static partial VcOnEmptyBase ReadOnEmptyBase(Stream source);
	[G.BoisReader] public static partial VcOnEmptyBase ReadOnEmptyBase(byte[] buffer);
	[G.BoisReader] public static partial VcOnEmptyBase ReadOnEmptyBase(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteOverride(VcOverride model, Stream output);
	[G.BoisWriter] public static partial void WriteOverride(VcOverride model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteOverride(VcOverride model, Span<byte> output);
	[G.BoisReader] public static partial VcOverride ReadOverride(Stream source);
	[G.BoisReader] public static partial VcOverride ReadOverride(byte[] buffer);
	[G.BoisReader] public static partial VcOverride ReadOverride(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteHideDerived(VcHideDerived model, Stream output);
	[G.BoisWriter] public static partial void WriteHideDerived(VcHideDerived model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteHideDerived(VcHideDerived model, Span<byte> output);
	[G.BoisReader] public static partial VcHideDerived ReadHideDerived(Stream source);
	[G.BoisReader] public static partial VcHideDerived ReadHideDerived(byte[] buffer);
	[G.BoisReader] public static partial VcHideDerived ReadHideDerived(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteHideFieldDerived(VcHideFieldDerived model, Stream output);
	[G.BoisWriter] public static partial void WriteHideFieldDerived(VcHideFieldDerived model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteHideFieldDerived(VcHideFieldDerived model, Span<byte> output);
	[G.BoisReader] public static partial VcHideFieldDerived ReadHideFieldDerived(Stream source);
	[G.BoisReader] public static partial VcHideFieldDerived ReadHideFieldDerived(byte[] buffer);
	[G.BoisReader] public static partial VcHideFieldDerived ReadHideFieldDerived(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteHideGenericDerived(VcHideGenericDerived model, Stream output);
	[G.BoisWriter] public static partial void WriteHideGenericDerived(VcHideGenericDerived model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteHideGenericDerived(VcHideGenericDerived model, Span<byte> output);
	[G.BoisReader] public static partial VcHideGenericDerived ReadHideGenericDerived(Stream source);
	[G.BoisReader] public static partial VcHideGenericDerived ReadHideGenericDerived(byte[] buffer);
	[G.BoisReader] public static partial VcHideGenericDerived ReadHideGenericDerived(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteAllV1(VcAllV1 model, Stream output);
	[G.BoisWriter] public static partial void WriteAllV1(VcAllV1 model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteAllV1(VcAllV1 model, Span<byte> output);
	[G.BoisReader] public static partial VcAllV1 ReadAllV1(Stream source);
	[G.BoisReader] public static partial VcAllV1 ReadAllV1(byte[] buffer);
	[G.BoisReader] public static partial VcAllV1 ReadAllV1(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteAllV2(VcAllV2 model, Stream output);
	[G.BoisWriter] public static partial void WriteAllV2(VcAllV2 model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteAllV2(VcAllV2 model, Span<byte> output);
	[G.BoisReader] public static partial VcAllV2 ReadAllV2(Stream source);
	[G.BoisReader] public static partial VcAllV2 ReadAllV2(byte[] buffer);
	[G.BoisReader] public static partial VcAllV2 ReadAllV2(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteAccess(VcAccess model, Stream output);
	[G.BoisWriter] public static partial void WriteAccess(VcAccess model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteAccess(VcAccess model, Span<byte> output);
	[G.BoisReader] public static partial VcAccess ReadAccess(Stream source);
	[G.BoisReader] public static partial VcAccess ReadAccess(byte[] buffer);
	[G.BoisReader] public static partial VcAccess ReadAccess(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteAccessMirror(VcAccessMirror model, Stream output);
	[G.BoisWriter] public static partial void WriteAccessMirror(VcAccessMirror model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteAccessMirror(VcAccessMirror model, Span<byte> output);
	[G.BoisReader] public static partial VcAccessMirror ReadAccessMirror(Stream source);
	[G.BoisReader] public static partial VcAccessMirror ReadAccessMirror(byte[] buffer);
	[G.BoisReader] public static partial VcAccessMirror ReadAccessMirror(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteAccessDerived(VcAccessDerived model, Stream output);
	[G.BoisWriter] public static partial void WriteAccessDerived(VcAccessDerived model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteAccessDerived(VcAccessDerived model, Span<byte> output);
	[G.BoisReader] public static partial VcAccessDerived ReadAccessDerived(Stream source);
	[G.BoisReader] public static partial VcAccessDerived ReadAccessDerived(byte[] buffer);
	[G.BoisReader] public static partial VcAccessDerived ReadAccessDerived(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteAccessStruct(VcAccessStruct model, Stream output);
	[G.BoisWriter] public static partial void WriteAccessStruct(VcAccessStruct model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteAccessStruct(VcAccessStruct model, Span<byte> output);
	[G.BoisReader] public static partial VcAccessStruct ReadAccessStruct(Stream source);
	[G.BoisReader] public static partial VcAccessStruct ReadAccessStruct(byte[] buffer);
	[G.BoisReader] public static partial VcAccessStruct ReadAccessStruct(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteAccessStructMirror(VcAccessStructMirror model, Stream output);
	[G.BoisWriter] public static partial void WriteAccessStructMirror(VcAccessStructMirror model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteAccessStructMirror(VcAccessStructMirror model, Span<byte> output);
	[G.BoisReader] public static partial VcAccessStructMirror ReadAccessStructMirror(Stream source);
	[G.BoisReader] public static partial VcAccessStructMirror ReadAccessStructMirror(byte[] buffer);
	[G.BoisReader] public static partial VcAccessStructMirror ReadAccessStructMirror(ReadOnlySpan<byte> source);

	[G.BoisWriter] public static partial void WriteAccessStructHolder(VcAccessStructHolder model, Stream output);
	[G.BoisWriter] public static partial void WriteAccessStructHolder(VcAccessStructHolder model, byte[] output, int position, int length);
	[G.BoisWriter] public static partial void WriteAccessStructHolder(VcAccessStructHolder model, Span<byte> output);
	[G.BoisReader] public static partial VcAccessStructHolder ReadAccessStructHolder(Stream source);
	[G.BoisReader] public static partial VcAccessStructHolder ReadAccessStructHolder(byte[] buffer);
	[G.BoisReader] public static partial VcAccessStructHolder ReadAccessStructHolder(ReadOnlySpan<byte> source);
}
