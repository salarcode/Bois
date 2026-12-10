using Salar.BinaryBuffers;
using System.IO;
#if !BOIS_CODEGEN
using System.Collections.Generic;
#endif

/*
 * Salar BOIS (Binary Object Indexed Serialization)
 * by Salar Khalilzadeh
 *
 * https://github.com/salarcode/Bois
 * Mozilla Public License v2
 */
namespace Salar.Bois.Serializers;

// Shared by both packages. Used only by lists, sets and arrays whose items, and dictionaries whose keys or values, are a
// nullable struct that is not a basic type (Point?, not int? or DateTime?). Other collections never call into this file.

/// <summary>
/// The count prefix of a collection of nullable structs that has at least one item with a value. Then each item follows:
/// <c>0x40</c> for null, or <c>0x00</c> then the struct.
/// <list type="bullet">
/// <item><c>0xC0 | n</c>: count n, 0 to 63.</item>
/// <item><c>0x01</c> then a varint: a bigger count.</item>
/// </list>
/// When the collection is empty or every item is null, today's count prefix is written (<c>0x80 | n</c>, or
/// <c>0x00</c> then a varint) and no item bytes (a dictionary still writes its keys), which is also what older versions
/// wrote for these collections.
/// </summary>
internal static class NullableItemsFormat
{
    internal const byte ShortCountFlag = 0b1100_0000;
    internal const byte ShortCountMask = 0b0011_1111;
    internal const byte LongCountFlag = 0x01;
    internal const int MaxShortCount = 63;

    private const byte OldShortCountFlag = 0b1000_0000;

    /// <summary>
    /// Writes the count of a collection that has at least one item with a value.
    /// </summary>
    internal static void WriteCount<TWriter>(ref TWriter writer, uint count)
        where TWriter : IBufferWriter
#if NET9_0_OR_GREATER
            , allows ref struct
#endif
    {
        if (count <= MaxShortCount)
        {
            writer.Write((byte)(ShortCountFlag | count));
            return;
        }

        writer.Write(LongCountFlag);
        NumericSerializers.WriteVarInt(ref writer, count);
    }

    /// <summary>
    /// Reads the count of a collection of nullable structs. Null for a null collection. <paramref name="hasItems"/> tells
    /// whether item bytes follow: false for data with today's count prefix, whose items are all null.
    /// </summary>
    internal static uint? ReadCount<TReader>(ref TReader reader, out bool hasItems)
        where TReader : IBufferReader
#if NET9_0_OR_GREATER
            , allows ref struct
#endif
    {
        var first = reader.ReadByte();
        if (first >= ShortCountFlag)
        {
            hasItems = true;
            return (uint)(first & ShortCountMask);
        }

        if (first >= OldShortCountFlag)
        {
            hasItems = false;
            return (uint)(first & ShortCountMask);
        }

        if (first == NumericSerializers.FlagIsNull)
        {
            hasItems = false;
            return null;
        }

        if (first == NumericSerializers.FlagNone || first == LongCountFlag)
        {
            hasItems = first == LongCountFlag;
            return NumericSerializers.ReadVarUInt32(ref reader);
        }

        throw new InvalidDataException($"Invalid data for a collection of nullable structs: the count prefix 0x{first:X2} is not a valid value.");
    }

    /// <summary>
    /// Writes the count of a dictionary whose keys are a nullable struct. Its keys always have a value, so any entry
    /// means the format above; an empty dictionary writes today's count.
    /// </summary>
    internal static void WriteKeyedCount<TWriter>(ref TWriter writer, uint count)
        where TWriter : IBufferWriter
#if NET9_0_OR_GREATER
            , allows ref struct
#endif
    {
        if (count == 0)
        {
            NumericSerializers.WriteUIntNullableMemberCount(ref writer, 0);
            return;
        }

        WriteCount(ref writer, count);
    }

    /// <summary>
    /// Reads the count of a dictionary whose keys are a nullable struct. Null for a null dictionary. Every key and
    /// value follows. Throws for entries in today's format: older versions didn't save these keys.
    /// </summary>
    internal static uint? ReadKeyedCount<TReader>(ref TReader reader)
        where TReader : IBufferReader
#if NET9_0_OR_GREATER
            , allows ref struct
#endif
    {
        var count = ReadCount(ref reader, out var hasItems);
        if (count > 0 && !hasItems)
            throw new InvalidDataException(
                $"Invalid data for a dictionary with nullable struct keys: it has {count} entries but no keys. " +
                "Older versions didn't save keys of a nullable struct type, so this data can't be read.");
        return count;
    }

    /// <summary>
    /// Reads the byte before a nullable struct key: a key can't be null.
    /// </summary>
    internal static void ReadKeyPrefix<TReader>(ref TReader reader)
        where TReader : IBufferReader
#if NET9_0_OR_GREATER
            , allows ref struct
#endif
    {
        if (reader.ReadByte() == NumericSerializers.FlagIsNull)
            throw new InvalidDataException("Invalid data for a dictionary with nullable struct keys: a dictionary key can't be null.");
    }
}

#if !BOIS_CODEGEN
/// <summary>
/// Tells whether a collection of nullable structs has an item with a value, which decides its format. Called by the
/// runtime serializer's generated code; the source generator writes the loop inline.
/// </summary>
internal static class NullableItemsScan
{
    internal static bool AnyHasValueInArray<T>(T?[] items) where T : struct
    {
        foreach (var item in items)
        {
            if (item.HasValue)
                return true;
        }
        return false;
    }

    internal static bool AnyHasValueInList<T>(List<T?> items) where T : struct
    {
        foreach (var item in items)
        {
            if (item.HasValue)
                return true;
        }
        return false;
    }

    internal static bool AnyHasValue<T>(IEnumerable<T?> items) where T : struct
    {
        foreach (var item in items)
        {
            if (item.HasValue)
                return true;
        }
        return false;
    }

    internal static bool AnyValueHasValueInDictionary<TKey, T>(Dictionary<TKey, T?> items) where T : struct
    {
        foreach (var item in items)
        {
            if (item.Value.HasValue)
                return true;
        }
        return false;
    }

    internal static bool AnyValueHasValue<TKey, T>(IEnumerable<KeyValuePair<TKey, T?>> items) where T : struct
    {
        foreach (var item in items)
        {
            if (item.Value.HasValue)
                return true;
        }
        return false;
    }
}
#endif
