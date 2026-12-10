using System.Collections.Generic;
using System.IO;
using G = Salar.Bois.CodeGen;
using R = Salar.Bois;

#nullable disable

namespace Salar.Bois.NetFx.Tests.CodeGenFixtures;

// Lists, sets, arrays and dictionary values whose items are a nullable struct that is not a basic type.

/// <summary>A struct with a property.</summary>
public struct NsPropPoint
{
	public int X { get; set; }

	public NsPropPoint(int x) => X = x;
}

/// <summary>A struct with a field.</summary>
public struct NsFieldPoint
{
	public int X;

	public NsFieldPoint(int x) => X = x;
}

[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public struct NsVersionedPoint
{
	[R.BoisMember(1), G.BoisMember(1)]
	public int X { get; set; }
}

public sealed class NsHolder
{
	public List<NsPropPoint?> Items { get; set; }
}

[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class NsVersionedV1
{
	[R.BoisMember(1), G.BoisMember(1)]
	public int Id { get; set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public List<NsPropPoint?> Items { get; set; }

	[R.BoisMember(3), G.BoisMember(3)]
	public Dictionary<int, NsFieldPoint?> Map { get; set; }

	[R.BoisMember(4), G.BoisMember(4)]
	public NsVersionedPoint?[] Points { get; set; }

	[R.BoisMember(5), G.BoisMember(5)]
	public int Tail { get; set; }
}

/// <summary><see cref="NsVersionedV1"/> with the collections removed, each reserved by its type.</summary>
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
[R.BoisReserved(2, typeof(List<NsPropPoint?>)), G.BoisReserved(2, typeof(List<NsPropPoint?>))]
[R.BoisReserved(3, typeof(Dictionary<int, NsFieldPoint?>)), G.BoisReserved(3, typeof(Dictionary<int, NsFieldPoint?>))]
[R.BoisReserved(4, typeof(NsVersionedPoint?[])), G.BoisReserved(4, typeof(NsVersionedPoint?[]))]
public class NsVersionedV2
{
	[R.BoisMember(1), G.BoisMember(1)]
	public int Id { get; set; }

	[R.BoisMember(5), G.BoisMember(5)]
	public int Tail { get; set; }
}

/// <summary>The same members as <see cref="NsVersionedV1"/> in the same order, before it became versioned.</summary>
public class NsLegacyV1
{
	public int Id { get; set; }
	public List<NsPropPoint?> Items { get; set; }
	public Dictionary<int, NsFieldPoint?> Map { get; set; }
	public NsVersionedPoint?[] Points { get; set; }
	public int Tail { get; set; }
}

public sealed class NsKeyHolder
{
	public Dictionary<NsPropPoint?, int> Map { get; set; }
}

[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
public class NsKeyedV1
{
	[R.BoisMember(1), G.BoisMember(1)]
	public int Id { get; set; }

	[R.BoisMember(2), G.BoisMember(2)]
	public Dictionary<NsVersionedPoint?, int> ByPoint { get; set; }

	[R.BoisMember(3), G.BoisMember(3)]
	public Dictionary<NsPropPoint?, NsFieldPoint?> Map { get; set; }

	[R.BoisMember(4), G.BoisMember(4)]
	public int Tail { get; set; }
}

/// <summary><see cref="NsKeyedV1"/> with the dictionaries removed, each reserved by its type.</summary>
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
[R.BoisReserved(2, typeof(Dictionary<NsVersionedPoint?, int>)), G.BoisReserved(2, typeof(Dictionary<NsVersionedPoint?, int>))]
[R.BoisReserved(3, typeof(Dictionary<NsPropPoint?, NsFieldPoint?>)), G.BoisReserved(3, typeof(Dictionary<NsPropPoint?, NsFieldPoint?>))]
public class NsKeyedV2
{
	[R.BoisMember(1), G.BoisMember(1)]
	public int Id { get; set; }

	[R.BoisMember(4), G.BoisMember(4)]
	public int Tail { get; set; }
}

/// <summary><see cref="NsKeyedV1"/> with only the first dictionary reserved, as <c>Dictionary&lt;NsPropPoint?, int&gt;</c>.</summary>
[R.BoisContract(Versioned = true), G.BoisContract(Versioned = true)]
[R.BoisReserved(2, typeof(Dictionary<NsPropPoint?, int>)), G.BoisReserved(2, typeof(Dictionary<NsPropPoint?, int>))]
public class NsKeyedReserved
{
	[R.BoisMember(1), G.BoisMember(1)]
	public int Id { get; set; }
}

public static partial class NullableStructItemsBois
{
	[G.BoisWriter] public static partial void WritePropKeys(Dictionary<NsPropPoint?, int> model, Stream output);
	[G.BoisReader] public static partial Dictionary<NsPropPoint?, int> ReadPropKeys(Stream source);

	[G.BoisWriter] public static partial void WriteFieldKeys(Dictionary<NsFieldPoint?, int> model, Stream output);
	[G.BoisReader] public static partial Dictionary<NsFieldPoint?, int> ReadFieldKeys(Stream source);

	[G.BoisWriter] public static partial void WritePropKeysAndValues(Dictionary<NsPropPoint?, NsPropPoint?> model, Stream output);
	[G.BoisReader] public static partial Dictionary<NsPropPoint?, NsPropPoint?> ReadPropKeysAndValues(Stream source);

	[G.BoisWriter] public static partial void WriteFieldKeysAndValues(Dictionary<NsFieldPoint?, NsFieldPoint?> model, Stream output);
	[G.BoisReader] public static partial Dictionary<NsFieldPoint?, NsFieldPoint?> ReadFieldKeysAndValues(Stream source);

	[G.BoisWriter] public static partial void WriteVersionedKeys(Dictionary<NsVersionedPoint?, int> model, Stream output);
	[G.BoisReader] public static partial Dictionary<NsVersionedPoint?, int> ReadVersionedKeys(Stream source);

	[G.BoisWriter] public static partial void WriteKeyHolder(NsKeyHolder model, Stream output);
	[G.BoisReader] public static partial NsKeyHolder ReadKeyHolder(Stream source);

	[G.BoisWriter] public static partial void WriteKeyedV1(NsKeyedV1 model, Stream output);
	[G.BoisReader] public static partial NsKeyedV1 ReadKeyedV1(Stream source);

	[G.BoisWriter] public static partial void WriteKeyedV2(NsKeyedV2 model, Stream output);
	[G.BoisReader] public static partial NsKeyedV2 ReadKeyedV2(Stream source);

	[G.BoisWriter] public static partial void WriteKeyedReserved(NsKeyedReserved model, Stream output);
	[G.BoisReader] public static partial NsKeyedReserved ReadKeyedReserved(Stream source);

	[G.BoisWriter] public static partial void WritePropList(List<NsPropPoint?> model, Stream output);
	[G.BoisReader] public static partial List<NsPropPoint?> ReadPropList(Stream source);

	[G.BoisWriter] public static partial void WriteFieldList(List<NsFieldPoint?> model, Stream output);
	[G.BoisReader] public static partial List<NsFieldPoint?> ReadFieldList(Stream source);

	[G.BoisWriter] public static partial void WritePropArray(NsPropPoint?[] model, Stream output);
	[G.BoisReader] public static partial NsPropPoint?[] ReadPropArray(Stream source);

	[G.BoisWriter] public static partial void WriteFieldArray(NsFieldPoint?[] model, Stream output);
	[G.BoisReader] public static partial NsFieldPoint?[] ReadFieldArray(Stream source);

	[G.BoisWriter] public static partial void WritePropSet(HashSet<NsPropPoint?> model, Stream output);
	[G.BoisReader] public static partial HashSet<NsPropPoint?> ReadPropSet(Stream source);

	[G.BoisWriter] public static partial void WritePropDictionary(Dictionary<int, NsPropPoint?> model, Stream output);
	[G.BoisReader] public static partial Dictionary<int, NsPropPoint?> ReadPropDictionary(Stream source);

	[G.BoisWriter] public static partial void WriteFieldDictionary(Dictionary<int, NsFieldPoint?> model, Stream output);
	[G.BoisReader] public static partial Dictionary<int, NsFieldPoint?> ReadFieldDictionary(Stream source);

	[G.BoisWriter] public static partial void WriteVersionedPointList(List<NsVersionedPoint?> model, Stream output);
	[G.BoisReader] public static partial List<NsVersionedPoint?> ReadVersionedPointList(Stream source);

	[G.BoisWriter] public static partial void WriteHolder(NsHolder model, Stream output);
	[G.BoisReader] public static partial NsHolder ReadHolder(Stream source);

	[G.BoisWriter] public static partial void WriteVersionedV1(NsVersionedV1 model, Stream output);
	[G.BoisReader] public static partial NsVersionedV1 ReadVersionedV1(Stream source);

	[G.BoisWriter] public static partial void WriteVersionedV2(NsVersionedV2 model, Stream output);
	[G.BoisReader] public static partial NsVersionedV2 ReadVersionedV2(Stream source);

	[G.BoisWriter] public static partial void WriteLegacyV1(NsLegacyV1 model, Stream output);
	[G.BoisReader] public static partial NsLegacyV1 ReadLegacyV1(Stream source);
}
