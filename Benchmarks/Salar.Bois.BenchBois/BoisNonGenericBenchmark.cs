using BenchmarkDotNet.Attributes;
using Salar.Bois.BenchmarksBase;
using Salar.Bois.BenchmarksObjects;

namespace Salar.Bois.BenchBois;

// the non-generic overloads are what this measures
#pragma warning disable CA2263

/// <summary>
/// The non-generic stream overloads, which take the type as a parameter.
/// </summary>
public class BoisNonGenericBenchmark<T> : BenchmarkBase<T>
	where T : class, IBenchmarkTestObject, new()
{
	private readonly BoisSerializer _serializer;

	[Params("Bois")]
	public override string TestName { get; set; } = "Bois";

	public BoisNonGenericBenchmark()
	{
		_serializer = new BoisSerializer();
	}

	[Benchmark(Description = "Serialize")]
	[BenchmarkCategory("Bois")]
	public override void Serialize()
	{
		for (int i = 0; i < IterationCount; i++)
		{
			Reset();
			_serializer.Serialize(TestObject, typeof(T), TestStream);
		}
	}

	[Benchmark(Description = "Deserialize")]
	[BenchmarkCategory("Bois")]
	public override void Deserialize()
	{
		for (int i = 0; i < IterationCount; i++)
		{
			Reset();
			_serializer.Deserialize(TestStream, typeof(T));
		}
	}
}
