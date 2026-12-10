#nullable enable
using Salar.BinaryBuffers;
using Salar.Bois.Serializers;
using System;
using System.ComponentModel;
using System.IO;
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
/// Called by generated code to write and read versioned types (<c>[BoisContract(Versioned = true)]</c>).
/// </summary>
/// <remarks>
/// The direct overloads for <see cref="BoisBufferWriter"/> and <see cref="BinaryBufferWriter"/> are picked by C# when
/// the writer's type is known where the generated code is compiled, so they skip the generic code's type checks.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class BoisVersioned
{
	/// <summary>The prefix was <c>0x40</c>: the object is null.</summary>
	public const int PrefixNull = VersionedReader.PrefixNull;

	/// <summary>The prefix was a member count: the object was written in today's format, before its type became versioned.</summary>
	public const int PrefixMemberCount = VersionedReader.PrefixMemberCount;

	/// <summary>The prefix was a byte size: the object was written as versioned.</summary>
	public const int PrefixSize = VersionedReader.PrefixSize;

	#region Writing

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static int Begin<TWriter>(ref TWriter writer)
		where TWriter : IBufferWriter
#if NET9_0_OR_GREATER
			, allows ref struct
#endif
	{
		return VersionedWriter.Begin(ref writer);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void End<TWriter>(ref TWriter writer, int start)
		where TWriter : IBufferWriter
#if NET9_0_OR_GREATER
			, allows ref struct
#endif
	{
		VersionedWriter.End(ref writer, start);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static int Begin(ref BoisBufferWriter writer) => VersionedWriter.Begin(writer);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void End(ref BoisBufferWriter writer, int start) => VersionedWriter.End(writer, start);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static int Begin(ref BinaryBufferWriter writer) => VersionedWriter.Begin(writer);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void End(ref BinaryBufferWriter writer, int start) => VersionedWriter.End(writer, start);

	/// <summary>
	/// The writer for a stream output when the data has versioned types. It holds the bytes until each object's size is
	/// filled in. Give it back with <see cref="ReturnWriter"/>, which also writes the rest to the stream.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static BoisBufferWriter RentWriter(Stream output) => BoisBufferWriter.Rent(output);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void ReturnWriter(BoisBufferWriter writer) => writer.Return();

	/// <summary>
	/// Gives the writer back without writing the rest to the stream, for when the write failed.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void DiscardWriter(BoisBufferWriter writer) => writer.Discard();

	#endregion

	#region Reading

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static int ReadPrefix<TReader>(ref TReader reader, int slotCount, bool allowNull, string typeName, out int value)
		where TReader : IBufferReader
#if NET9_0_OR_GREATER
			, allows ref struct
#endif
	{
		return VersionedReader.ReadPrefix(ref reader, slotCount, allowNull, typeName, out value);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void SkipTo<TReader>(ref TReader reader, long end, string typeName)
		where TReader : IBufferReader
#if NET9_0_OR_GREATER
			, allows ref struct
#endif
	{
		VersionedReader.SkipTo(ref reader, end, typeName);
	}

	/// <summary>
	/// Reads the size prefix of a versioned base class's block and returns the position where the block ends.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static long ReadBlockEnd<TReader>(ref TReader reader, string typeName)
		where TReader : IBufferReader
#if NET9_0_OR_GREATER
			, allows ref struct
#endif
	{
		return VersionedReader.ReadBlockEnd(ref reader, typeName);
	}

	/// <summary>
	/// Fails with a clear message when the caller's reader can't tell its position, which versioned types need. Its own
	/// method, so the generated code has no exception handling.
	/// </summary>
	[MethodImpl(MethodImplOptions.NoInlining)]
	public static void CheckPosition(BufferReaderBase reader, string typeName)
	{
		try
		{
			_ = reader.Position;
		}
		catch (Exception ex) when (ex is NotSupportedException || ex is NotImplementedException)
		{
			throw VersionedReader.NoPosition(ex, typeName);
		}
	}

	/// <summary>
	/// Skips a string, byte array, Uri or Version without creating it.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void SkipBytes<TReader>(ref TReader reader)
		where TReader : IBufferReader
#if NET9_0_OR_GREATER
			, allows ref struct
#endif
	{
		VersionedReader.SkipBytes(ref reader);
	}

	/// <summary>
	/// Skips a list, set or array whose items are all <paramref name="itemSize"/> bytes, in one jump.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void SkipFixedItems<TReader>(ref TReader reader, int itemSize)
		where TReader : IBufferReader
#if NET9_0_OR_GREATER
			, allows ref struct
#endif
	{
		VersionedReader.SkipFixedItems(ref reader, itemSize);
	}

	/// <summary>
	/// Skips a versioned object or null by jumping over its size. Returns -1 when done, or the member count when the
	/// object was written in today's format, which the caller must skip slot by slot.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static int SkipVersioned<TReader>(ref TReader reader, int slotCount, bool allowNull, string typeName)
		where TReader : IBufferReader
#if NET9_0_OR_GREATER
			, allows ref struct
#endif
	{
		return VersionedReader.SkipVersioned(ref reader, slotCount, allowNull, typeName);
	}

	/// <summary>
	/// Skips a removed versioned class, <c>BoisSkip.Contract</c>.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void SkipContract<TReader>(ref TReader reader)
		where TReader : IBufferReader
#if NET9_0_OR_GREATER
			, allows ref struct
#endif
	{
		VersionedReader.SkipContract(ref reader);
	}

	#endregion
}
