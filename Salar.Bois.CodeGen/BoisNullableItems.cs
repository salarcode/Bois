#nullable enable
using Salar.BinaryBuffers;
using Salar.Bois.Serializers;
using System.ComponentModel;
using System.Runtime.CompilerServices;

/*
 * Salar BOIS (Binary Object Indexed Serialization)
 * by Salar Khalilzadeh
 *
 * https://github.com/salarcode/Bois
 * Mozilla Public License v2
 */
namespace Salar.Bois.CodeGen;

/// <summary>
/// Called by generated code to write and read the count of lists, sets and arrays whose items, and dictionaries whose
/// values, are a nullable struct that is not a basic type.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class BoisNullableItems
{
	/// <summary>
	/// Writes the count of a collection that has at least one item with a value. Each item follows: <c>0x40</c> for
	/// null, or <c>0x00</c> then the struct.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void WriteCount<TWriter>(ref TWriter writer, uint count)
		where TWriter : IBufferWriter
#if NET9_0_OR_GREATER
			, allows ref struct
#endif
	{
		NullableItemsFormat.WriteCount(ref writer, count);
	}

	/// <summary>
	/// Reads the count. Null for a null collection. <paramref name="hasItems"/> is false when no item bytes follow, for
	/// data whose items are all null.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static uint? ReadCount<TReader>(ref TReader reader, out bool hasItems)
		where TReader : IBufferReader
#if NET9_0_OR_GREATER
			, allows ref struct
#endif
	{
		return NullableItemsFormat.ReadCount(ref reader, out hasItems);
	}

	/// <summary>
	/// Writes the count of a dictionary whose keys are a nullable struct.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void WriteKeyedCount<TWriter>(ref TWriter writer, uint count)
		where TWriter : IBufferWriter
#if NET9_0_OR_GREATER
			, allows ref struct
#endif
	{
		NullableItemsFormat.WriteKeyedCount(ref writer, count);
	}

	/// <summary>
	/// Reads the count of a dictionary whose keys are a nullable struct. Null for a null dictionary.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static uint? ReadKeyedCount<TReader>(ref TReader reader)
		where TReader : IBufferReader
#if NET9_0_OR_GREATER
			, allows ref struct
#endif
	{
		return NullableItemsFormat.ReadKeyedCount(ref reader);
	}

	/// <summary>
	/// Reads the byte before a nullable struct key, which can't be null.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void ReadKeyPrefix<TReader>(ref TReader reader)
		where TReader : IBufferReader
#if NET9_0_OR_GREATER
			, allows ref struct
#endif
	{
		NullableItemsFormat.ReadKeyPrefix(ref reader);
	}
}
