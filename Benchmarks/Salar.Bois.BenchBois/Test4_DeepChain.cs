using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Columns;
using System.IO;

namespace Salar.Bois.BenchBois;

/// <summary>
/// A linked list where every node alone is bigger than 63 bytes. Versioned, each node needs the long size prefix, and
/// its bytes, with every node after it, move once when it ends. So a list N deep copies about N times its size.
/// <see cref="Test4_DeepNodeVersioned"/> is the same data, versioned.
/// </summary>
public class Test4_DeepNode
{
	public int Id { get; set; }
	public string Text { get; set; } = "";
	public Test4_DeepNode? Next { get; set; }

	public static Test4_DeepNode Create(int depth)
	{
		Test4_DeepNode? head = null;
		for (var i = depth; i > 0; i--)
			head = new Test4_DeepNode { Id = i, Text = new string((char)('a' + i % 26), 70), Next = head };
		return head!;
	}
}

[BoisContract(Versioned = true), CodeGen.BoisContract(Versioned = true)]
public class Test4_DeepNodeVersioned
{
	[BoisMember(1), CodeGen.BoisMember(1)]
	public int Id { get; set; }

	[BoisMember(2), CodeGen.BoisMember(2)]
	public string Text { get; set; } = "";

	[BoisMember(3), CodeGen.BoisMember(3)]
	public Test4_DeepNodeVersioned? Next { get; set; }

	public static Test4_DeepNodeVersioned Create(int depth)
	{
		Test4_DeepNodeVersioned? head = null;
		for (var i = depth; i > 0; i--)
			head = new Test4_DeepNodeVersioned { Id = i, Text = new string((char)('a' + i % 26), 70), Next = head };
		return head!;
	}
}

public static partial class CodeGenBois_DeepNode
{
	[CodeGen.BoisReader]
	public static partial Test4_DeepNode? Read(Stream source);

	[CodeGen.BoisWriter]
	public static partial void Write(Test4_DeepNode? model, Stream output);

	[CodeGen.BoisReader]
	public static partial Test4_DeepNode? Read(byte[] buffer);

	[CodeGen.BoisWriter]
	public static partial void Write(Test4_DeepNode? model, byte[] output, int position, int length);
}

public static partial class CodeGenBois_DeepNodeVersioned
{
	[CodeGen.BoisReader]
	public static partial Test4_DeepNodeVersioned? Read(Stream source);

	[CodeGen.BoisWriter]
	public static partial void Write(Test4_DeepNodeVersioned? model, Stream output);

	[CodeGen.BoisReader]
	public static partial Test4_DeepNodeVersioned? Read(byte[] buffer);

	[CodeGen.BoisWriter]
	public static partial void Write(Test4_DeepNodeVersioned? model, byte[] output, int position, int length);
}

/// <summary>
/// Deep nesting: one call per operation (no inner loop), normal vs versioned, runtime serializer vs generator,
/// stream vs byte[].
/// </summary>
[HideColumns(Column.Namespace)]
[GroupBenchmarksBy(BenchmarkDotNet.Configs.BenchmarkLogicalGroupRule.ByCategory, BenchmarkDotNet.Configs.BenchmarkLogicalGroupRule.ByParams)]
public class BoisDeepChainBenchmark : System.IDisposable
{
	private readonly BoisSerializer _bois = new BoisSerializer();
	private readonly MemoryStream _stream = new MemoryStream();
	private readonly byte[] _buffer = new byte[1024 * 1024];

	private Test4_DeepNode _normal = null!;
	private Test4_DeepNodeVersioned _versioned = null!;

	private byte[] _normalBois = null!;
	private byte[] _versionedBois = null!;
	private byte[] _normalCodeGen = null!;
	private byte[] _versionedCodeGen = null!;

	// read streams are created once, so Deserialize allocates only the nodes
	private MemoryStream _normalBoisStream = null!;
	private MemoryStream _versionedBoisStream = null!;
	private MemoryStream _normalCodeGenStream = null!;
	private MemoryStream _versionedCodeGenStream = null!;

	[Params(10, 100, 1000)]
	public int Depth { get; set; }

	[GlobalSetup]
	public void GlobalSetup()
	{
		_normal = Test4_DeepNode.Create(Depth);
		_versioned = Test4_DeepNodeVersioned.Create(Depth);

		_normalBois = ToArray(s => _bois.Serialize(_normal, s));
		_versionedBois = ToArray(s => _bois.Serialize(_versioned, s));
		_normalCodeGen = ToArray(s => CodeGenBois_DeepNode.Write(_normal, s));
		_versionedCodeGen = ToArray(s => CodeGenBois_DeepNodeVersioned.Write(_versioned, s));

		_normalBoisStream = new MemoryStream(_normalBois, false);
		_versionedBoisStream = new MemoryStream(_versionedBois, false);
		_normalCodeGenStream = new MemoryStream(_normalCodeGen, false);
		_versionedCodeGenStream = new MemoryStream(_versionedCodeGen, false);

		// every path must read back the whole list
		Check(CountNormal(Bois_Stream_Deser_Normal()), CountNormal(Bois_Array_Deser_Normal()),
			CountNormal(CodeGen_Stream_Deser_Normal()), CountNormal(CodeGen_Array_Deser_Normal()),
			CountVersioned(Bois_Stream_Deser_Versioned()), CountVersioned(Bois_Array_Deser_Versioned()),
			CountVersioned(CodeGen_Stream_Deser_Versioned()), CountVersioned(CodeGen_Array_Deser_Versioned()));
	}

	private void Check(params int[] counts)
	{
		foreach (var count in counts)
			if (count != Depth)
				throw new System.InvalidOperationException($"Read {count} nodes, expected {Depth}");
	}

	private static int CountNormal(Test4_DeepNode? node)
	{
		var count = 0;
		for (; node != null; node = node.Next)
			if (node.Text.Length == 70) count++;
		return count;
	}

	private static int CountVersioned(Test4_DeepNodeVersioned? node)
	{
		var count = 0;
		for (; node != null; node = node.Next)
			if (node.Text.Length == 70) count++;
		return count;
	}

	// BenchmarkDotNet needs the class unsealed, so this is the full dispose pattern
	[GlobalCleanup]
	public void Dispose()
	{
		Dispose(true);
		System.GC.SuppressFinalize(this);
	}

	protected virtual void Dispose(bool disposing)
	{
		if (!disposing)
			return;
		_stream.Dispose();
		_normalBoisStream?.Dispose();
		_versionedBoisStream?.Dispose();
		_normalCodeGenStream?.Dispose();
		_versionedCodeGenStream?.Dispose();
	}

	private static byte[] ToArray(System.Action<Stream> write)
	{
		using var ms = new MemoryStream();
		write(ms);
		return ms.ToArray();
	}

	// ---- runtime serializer, stream ----

	[Benchmark, BenchmarkCategory("Bois.Stream", "Serialize")]
	public void Bois_Stream_Ser_Normal()
	{
		_stream.Position = 0;
		_bois.Serialize(_normal, _stream);
	}

	[Benchmark, BenchmarkCategory("Bois.Stream", "Serialize")]
	public void Bois_Stream_Ser_Versioned()
	{
		_stream.Position = 0;
		_bois.Serialize(_versioned, _stream);
	}

	[Benchmark, BenchmarkCategory("Bois.Stream", "Deserialize")]
	public Test4_DeepNode Bois_Stream_Deser_Normal()
	{
		_normalBoisStream.Position = 0;
		return _bois.Deserialize<Test4_DeepNode>(_normalBoisStream);
	}

	[Benchmark, BenchmarkCategory("Bois.Stream", "Deserialize")]
	public Test4_DeepNodeVersioned Bois_Stream_Deser_Versioned()
	{
		_versionedBoisStream.Position = 0;
		return _bois.Deserialize<Test4_DeepNodeVersioned>(_versionedBoisStream);
	}

	// ---- runtime serializer, byte[] ----

	[Benchmark, BenchmarkCategory("Bois.Array", "Serialize")]
	public void Bois_Array_Ser_Normal() => _bois.Serialize(_normal, _buffer, 0, _buffer.Length);

	[Benchmark, BenchmarkCategory("Bois.Array", "Serialize")]
	public void Bois_Array_Ser_Versioned() => _bois.Serialize(_versioned, _buffer, 0, _buffer.Length);

	[Benchmark, BenchmarkCategory("Bois.Array", "Deserialize")]
	public Test4_DeepNode Bois_Array_Deser_Normal()
		=> _bois.Deserialize<Test4_DeepNode>(_normalBois, 0, _normalBois.Length);

	[Benchmark, BenchmarkCategory("Bois.Array", "Deserialize")]
	public Test4_DeepNodeVersioned Bois_Array_Deser_Versioned()
		=> _bois.Deserialize<Test4_DeepNodeVersioned>(_versionedBois, 0, _versionedBois.Length);

	// ---- generator, stream ----

	[Benchmark, BenchmarkCategory("CodeGen.Stream", "Serialize")]
	public void CodeGen_Stream_Ser_Normal()
	{
		_stream.Position = 0;
		CodeGenBois_DeepNode.Write(_normal, _stream);
	}

	[Benchmark, BenchmarkCategory("CodeGen.Stream", "Serialize")]
	public void CodeGen_Stream_Ser_Versioned()
	{
		_stream.Position = 0;
		CodeGenBois_DeepNodeVersioned.Write(_versioned, _stream);
	}

	[Benchmark, BenchmarkCategory("CodeGen.Stream", "Deserialize")]
	public Test4_DeepNode? CodeGen_Stream_Deser_Normal()
	{
		_normalCodeGenStream.Position = 0;
		return CodeGenBois_DeepNode.Read(_normalCodeGenStream);
	}

	[Benchmark, BenchmarkCategory("CodeGen.Stream", "Deserialize")]
	public Test4_DeepNodeVersioned? CodeGen_Stream_Deser_Versioned()
	{
		_versionedCodeGenStream.Position = 0;
		return CodeGenBois_DeepNodeVersioned.Read(_versionedCodeGenStream);
	}

	// ---- generator, byte[] ----

	[Benchmark, BenchmarkCategory("CodeGen.Array", "Serialize")]
	public void CodeGen_Array_Ser_Normal() => CodeGenBois_DeepNode.Write(_normal, _buffer, 0, _buffer.Length);

	[Benchmark, BenchmarkCategory("CodeGen.Array", "Serialize")]
	public void CodeGen_Array_Ser_Versioned() => CodeGenBois_DeepNodeVersioned.Write(_versioned, _buffer, 0, _buffer.Length);

	[Benchmark, BenchmarkCategory("CodeGen.Array", "Deserialize")]
	public Test4_DeepNode? CodeGen_Array_Deser_Normal() => CodeGenBois_DeepNode.Read(_normalCodeGen);

	[Benchmark, BenchmarkCategory("CodeGen.Array", "Deserialize")]
	public Test4_DeepNodeVersioned? CodeGen_Array_Deser_Versioned() => CodeGenBois_DeepNodeVersioned.Read(_versionedCodeGen);
}
