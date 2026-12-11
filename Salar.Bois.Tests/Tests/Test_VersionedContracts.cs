using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Salar.Bois.Generator;
using Salar.Bois.NetFx.Tests.CodeGenFixtures;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Xunit;

namespace Salar.Bois.NetFx.Tests.Tests;

[BoisContract(Versioned = true)]
[BoisReserved(2, typeof(string))]
[BoisReserved(4, typeof(BoisSkip.Contract))]
public class VersionedOrder
{
    [BoisMember(1)]
    public int Id { get; set; }
    [BoisMember(3)]
    public decimal? Discount { get; set; }
    [BoisMember(5)]
    public List<VersionedOrderLine>? Lines { get; set; }
    [BoisMember(false)]
    public string? DisplayText { get; set; }
    public int LineCount => Lines?.Count ?? 0;
}

[BoisContract(Versioned = true)]
public class VersionedOrderLine
{
    [BoisMember(1)]
    public string? Name { get; set; }
}

[BoisContract(Versioned = true)]
[BoisReserved(2, typeof(Guid?))]
public class VersionedBase
{
    [BoisMember(1)]
    public int BaseValue { get; set; }
}

[BoisContract(Versioned = true)]
public class VersionedDerived : VersionedBase
{
    [BoisMember(1)]
    public int DerivedValue;
    [BoisMember(2)]
    public Dictionary<string, int[]>? Values { get; set; }
}

public class PlainOnVersionedBase : VersionedBase
{
    public string? Own { get; set; }
}

[BoisContract(Versioned = true)]
public struct VersionedStruct
{
    [BoisMember(1)]
    public int X { get; set; }
}

public class Test_VersionedContracts
{
    [Fact]
    public void DescribeListsTheSlots()
    {
        Assert.Equal(
            "VersionedOrder (versioned)\n" +
            "1: Id int\n" +
            "2: reserved string\n" +
            "3: Discount decimal?\n" +
            "4: reserved BoisSkip.Contract\n" +
            "5: Lines List<VersionedOrderLine>",
            BoisContractInfo.Describe(typeof(VersionedOrder)));
    }

    [Fact]
    public void DescribeReadsBaseClassesAndFields()
    {
        Assert.Equal(
            "VersionedDerived (versioned)\n" +
            "VersionedBase:\n" +
            "1: BaseValue int\n" +
            "2: reserved Guid?\n" +
            "VersionedDerived:\n" +
            "1: DerivedValue int\n" +
            "2: Values Dictionary<string, int[]>",
            BoisContractInfo.Describe(typeof(VersionedDerived)));

        // a versioned base on its own keeps the plain list
        Assert.Equal("VersionedBase (versioned)\n1: BaseValue int\n2: reserved Guid?", BoisContractInfo.Describe(typeof(VersionedBase)));

        // a class that is not versioned, with a versioned base, keeps today's member order: its own members first
        Assert.Equal("PlainOnVersionedBase (not versioned)\n1: Own string\n2: BaseValue int",
            BoisContractInfo.Describe(typeof(PlainOnVersionedBase)));

        Assert.Equal("VersionedStruct (versioned)\n1: X int", BoisContractInfo.Describe(typeof(VersionedStruct)));
    }

    [Fact]
    public void DescribeListsTheCurrentOrderOfOtherTypes()
    {
        // [BoisMember(index)] is an ordering hint here
        Assert.Equal(
            "ContractScenario (not versioned)\n" +
            "1: First int\n" +
            "2: Second int\n" +
            "3: Third int",
            BoisContractInfo.Describe(typeof(ContractScenario)));
    }

    [Fact]
    public void DescribeRejectsTypesWithoutMembers()
    {
        Assert.Throws<ArgumentException>(() => BoisContractInfo.Describe(typeof(int)));
        Assert.Throws<ArgumentException>(() => BoisContractInfo.Describe(typeof(List<int>)));
        Assert.Throws<ArgumentNullException>(() => BoisContractInfo.Describe(null!));
    }

    /// <summary>
    /// Every rule, checked with the same source in both serializers.
    /// </summary>
    private const string InvalidTypes = """
		[BoisContract(Versioned = true)]
		public class Gap
		{
			[BoisMember(1)]
			public int A { get; set; }
			[BoisMember(3)]
			public int C { get; set; }
		}

		[BoisContract(Versioned = true)]
		[BoisReserved(2, typeof(int))]
		public class DuplicateSlots
		{
			[BoisMember(1)]
			public int A { get; set; }
			[BoisMember(1)]
			public int B { get; set; }
			[BoisMember(2)]
			public int C { get; set; }
		}

		[BoisContract(Versioned = true)]
		[BoisReserved(1, typeof(int))]
		[BoisReserved(1, typeof(string))]
		public class DuplicateReservations
		{
			[BoisMember(2)]
			public int A { get; set; }
		}

		[BoisContract(Versioned = true)]
		public class MissingSlots
		{
			public int NoAttribute { get; set; }
			[BoisMember]
			public int NoIndex { get; set; }
			[BoisMember(0)]
			public int Zero { get; set; }
			[BoisMember(1)]
			public int A { get; set; }
			[BoisMember(false)]
			public int Excluded { get; set; }
			public int Computed => 1;
		}

		public class UnmarkedBase
		{
			public int BaseValue { get; set; }
		}

		[BoisContract(Versioned = true)]
		public class UnmarkedBaseChild : UnmarkedBase
		{
			[BoisMember(1)]
			public int A { get; set; }
		}

		[BoisContract(Versioned = true)]
		public class GapBase
		{
			[BoisMember(1)]
			public int A { get; set; }
			[BoisMember(3)]
			public int C { get; set; }
		}

		[BoisContract(Versioned = true)]
		public class GapBaseChild : GapBase
		{
			[BoisMember(1)]
			public int D { get; set; }
			[BoisMember(1)]
			public int E { get; set; }
		}

		[BoisContract(Versioned = true)]
		[BoisReserved(2, null)]
		[BoisReserved(3, typeof(object))]
		[BoisReserved(0, typeof(int))]
		public class BadReservations
		{
			[BoisMember(1)]
			public int A { get; set; }
		}

		[BoisReserved(1, typeof(int))]
		public class ReservedNotVersioned
		{
			public int A { get; set; }
		}

		[BoisContract(Versioned = true)]
		public class NotWritable
		{
			[BoisMember(1)]
			public int PrivateSet { get; private set; }
			[BoisMember(2)]
			public readonly int ReadOnlyField;
			[BoisMember(3)]
			public int InitOnly { get; init; }
			[BoisMember(4)]
			public int Getter => 1;
		}

		[BoisContract(Versioned = true)]
		[BoisReserved(1, typeof(int))]
		public class NoMembers
		{
		}

		[BoisContract(Versioned = true)]
		public class VInit
		{
			[BoisMember(1)]
			public int Id { get; set; }
			public string? InitOnly { get; init; }
			public string? PrivSet { get; private set; }
			public string? ProtSet { get; protected set; }
			public readonly int ReadOnlyField;
			public int Computed => 1;
		}

		[BoisContract(Versioned = true)]
		public class VInitBase
		{
			[BoisMember(1)]
			public int Id { get; set; }
			public string? InitOnly { get; init; }
			public string? PrivSet { get; private set; }
		}

		[BoisContract(Versioned = true)]
		public class VInitBaseChild : VInitBase
		{
			[BoisMember(1)]
			public int Own { get; set; }
		}

		[BoisContract(Versioned = true)]
		public struct VInitStruct
		{
			[BoisMember(1)]
			public int Id { get; set; }
			public string? InitOnly { get; init; }
			public readonly int ReadOnlyField;
		}

		public class UnmarkedInitBase
		{
			public readonly int ReadOnlyField;
			public string? PrivSet { get; private set; }
			public int Computed => 1;
		}

		[BoisContract(Versioned = true)]
		public class UnmarkedInitBaseChild : UnmarkedInitBase
		{
			[BoisMember(1)]
			public int A { get; set; }
		}
		""";

    private static readonly string[] InvalidTypeNames =
    [
        "Gap", "DuplicateSlots", "DuplicateReservations", "MissingSlots", "UnmarkedBaseChild", "GapBaseChild",
        "BadReservations", "ReservedNotVersioned", "NotWritable", "NoMembers", "VInit", "VInitBaseChild", "VInitStruct",
        "UnmarkedInitBaseChild",
    ];

    private static readonly Dictionary<string, string[]> ExpectedProblems = new()
    {
        ["Gap"] =
        [
            "Slot 2 is missing. If a member was removed, add [BoisReserved(2, typeof(<removed member's type>))].",
        ],
        ["DuplicateSlots"] =
        [
            "Slot 1 is used by both member 'A' and member 'B'. Each slot can be used once.",
            "Slot 2 is used by both member 'C' and a reservation. Each slot can be used once; never reuse a reserved slot.",
        ],
        ["DuplicateReservations"] =
        [
            "Slot 1 is used by both a reservation and a reservation. Each slot can be used once; never reuse a reserved slot.",
        ],
        ["MissingSlots"] =
        [
            "Member 'NoAttribute' needs a slot: add [BoisMember(slot)] with a slot of 1 or higher, or [BoisMember(false)] to exclude it.",
            "Member 'NoIndex' needs a slot: add [BoisMember(slot)] with a slot of 1 or higher, or [BoisMember(false)] to exclude it.",
            "Member 'Zero' needs a slot: add [BoisMember(slot)] with a slot of 1 or higher, or [BoisMember(false)] to exclude it.",
        ],
        ["UnmarkedBaseChild"] =
        [
            "Base class 'UnmarkedBase' is not versioned but has serialized members: BaseValue. " +
            "Add [BoisContract(Versioned = true)] to it, or exclude the members with [BoisMember(false)].",
        ],
        ["GapBaseChild"] =
        [
            "In 'GapBase': Slot 2 is missing. If a member was removed, add [BoisReserved(2, typeof(<removed member's type>))].",
            "In 'GapBaseChild': Slot 1 is used by both member 'D' and member 'E'. Each slot can be used once.",
        ],
        ["BadReservations"] =
        [
            "Reserved slot 2 needs the removed member's type, e.g. [BoisReserved(2, typeof(string))].",
            "Reserved slot 3 has type 'object', which can't be serialized. Use the removed member's exact type, or typeof(BoisSkip.Contract).",
            "Reserved slot 0 is invalid. Slots start at 1.",
        ],
        ["ReservedNotVersioned"] =
        [
            "Type 'ReservedNotVersioned' has [BoisReserved] but is not versioned. Add [BoisContract(Versioned = true)] or remove [BoisReserved].",
        ],
        ["NotWritable"] =
        [
            // private, init-only and readonly members are written; only a property with no setter can't be
            "Member 'Getter' in slot 4 can't be written because it has no setter. Add a setter (it can be private or init), or remove [BoisMember].",
        ],
        ["VInit"] =
        [
            "Member 'InitOnly' needs a slot: add [BoisMember(slot)] with a slot of 1 or higher, or [BoisMember(false)] to exclude it.",
            "Member 'PrivSet' needs a slot: add [BoisMember(slot)] with a slot of 1 or higher, or [BoisMember(false)] to exclude it.",
            "Member 'ProtSet' needs a slot: add [BoisMember(slot)] with a slot of 1 or higher, or [BoisMember(false)] to exclude it.",
            "Member 'ReadOnlyField' needs a slot: add [BoisMember(slot)] with a slot of 1 or higher, or [BoisMember(false)] to exclude it.",
        ],
        ["VInitBaseChild"] =
        [
            "In 'VInitBase': Member 'InitOnly' needs a slot: add [BoisMember(slot)] with a slot of 1 or higher, or [BoisMember(false)] to exclude it.",
            "In 'VInitBase': Member 'PrivSet' needs a slot: add [BoisMember(slot)] with a slot of 1 or higher, or [BoisMember(false)] to exclude it.",
        ],
        ["VInitStruct"] =
        [
            "Member 'InitOnly' needs a slot: add [BoisMember(slot)] with a slot of 1 or higher, or [BoisMember(false)] to exclude it.",
            "Member 'ReadOnlyField' needs a slot: add [BoisMember(slot)] with a slot of 1 or higher, or [BoisMember(false)] to exclude it.",
        ],
        ["UnmarkedInitBaseChild"] =
        [
            "Base class 'UnmarkedInitBase' is not versioned but has serialized members: ReadOnlyField, PrivSet. " +
            "Add [BoisContract(Versioned = true)] to it, or exclude the members with [BoisMember(false)].",
        ],
        ["NoMembers"] =
        [
            "Type 'NoMembers' needs at least one member with [BoisMember(slot)].",
        ],
    };

    [Fact]
    public void RuntimeSerializerRejectsInvalidTypes()
    {
        var assembly = CompileForRuntime(InvalidTypes);
        var serializer = new BoisSerializer();

        foreach (var name in InvalidTypeNames)
        {
            var type = assembly.GetType("VersionedSample." + name, throwOnError: true)!;

            // the problems are reported at first use, by serializing, deserializing or describing
            var describe = Assert.Throws<InvalidTypeException>(() => BoisContractInfo.Describe(type));
            var serialize = Assert.Throws<InvalidTypeException>(() => serializer.Serialize(Activator.CreateInstance(type)!, type, new MemoryStream()));
            var deserialize = Assert.Throws<InvalidTypeException>(() => serializer.Deserialize(new MemoryStream([0x80]), type));
            Assert.Equal(describe.Message, serialize.Message);
            Assert.Equal(describe.Message, deserialize.Message);

            var problems = describe.Message.Contains('\n')
                ? describe.Message.Split('\n').Skip(1).Select(static x => x.TrimEnd('\r').Substring(2)).ToArray()
                : [describe.Message];
            Assert.True(ExpectedProblems[name].OrderBy(static x => x).SequenceEqual(problems.OrderBy(static x => x)),
                $"{name}:{Environment.NewLine}{describe.Message}");
        }
    }

    [Fact]
    public void SourceGeneratorReportsTheSameProblems()
    {
        // a struct root can't be nullable
        var methods = string.Concat(InvalidTypeNames.Select(static name => (Name: name, Type: name == "VInitStruct" ? name : name + "?")).Select(static x => $$"""

				[BoisReader] public static partial {{x.Type}} Read{{x.Name}}(Stream source);
				[BoisWriter] public static partial void Write{{x.Name}}({{x.Type}} model, Stream output);
				[BoisWriter] public static partial void WriteAgain{{x.Name}}({{x.Type}} model, Stream output);
			"""));
        var diagnostics = RunGenerator(InvalidTypes, methods);

        var versionedDiagnostics = diagnostics.Where(static x => x.Id == "BOISGEN003").ToArray();
        Assert.All(versionedDiagnostics, static x => Assert.Equal(DiagnosticSeverity.Error, x.Severity));
        Assert.All(versionedDiagnostics, static x => Assert.NotEqual(Location.None, x.Location));

        // each problem once, even though each type is used by three methods
        var actual = versionedDiagnostics.Select(static x => x.GetMessage()).OrderBy(static x => x).ToArray();
        var expected = ExpectedProblems.Values.SelectMany(static x => x).OrderBy(static x => x).ToArray();
        Assert.Equal(expected, actual);

        // the methods that use these types report nothing more: the BOISGEN003 errors fail the build
        Assert.DoesNotContain(diagnostics, static x => x.Id == "BOISGEN002");
    }

    [Fact]
    public void SourceGeneratorAcceptsValidVersionedTypes()
    {
        const string types = """
			[BoisContract(Versioned = true)]
			[BoisReserved(2, typeof(string))]
			[BoisReserved(4, typeof(BoisSkip.Contract))]
			public class Order
			{
				[BoisMember(1)]
				public int Id { get; set; }
				[BoisMember(3)]
				public decimal? Discount { get; set; }
				[BoisMember(5)]
				public List<Line>? Lines { get; set; }
				[BoisMember(false)]
				public string? DisplayText { get; set; }
				public int LineCount => Lines?.Count ?? 0;
			}

			[BoisContract(Versioned = true)]
			public class Line
			{
				[BoisMember(1)]
				public string? Name { get; set; }
			}
			""";
        const string methods = """
			[BoisReader] public static partial Order? ReadOrder(Stream source);
			[BoisWriter] public static partial void WriteOrder(Order? model, Stream output);
			""";

        var diagnostics = RunGenerator(types, methods);
        Assert.DoesNotContain(diagnostics, static x => x.Severity == DiagnosticSeverity.Error);
    }

    private const string NestedInGenericTypes = """
		public class Outer<T>
		{
			[BoisContract(Versioned = true)]
			public class VInner
			{
				[BoisMember(1)]
				public T Value { get; set; } = default!;
				[BoisMember(2)]
				public List<T>? Items { get; set; }
			}

			public class Mid
			{
				[BoisContract(Versioned = true)]
				public class VDeep
				{
					[BoisMember(1)]
					public T Value { get; set; } = default!;
				}
			}

			[BoisContract(Versioned = true)]
			public class VGeneric<U>
			{
				[BoisMember(1)]
				public U Own { get; set; } = default!;
				[BoisMember(2)]
				public Mid.VDeep? Deep { get; set; }
			}

			public class MidGeneric<U>
			{
				[BoisContract(Versioned = true)]
				public class VDeepest<V>
				{
					[BoisMember(1)]
					public Dictionary<U, V>? Map { get; set; }
					[BoisMember(2)]
					public VInner? Inner { get; set; }
				}
			}

			[BoisContract(Versioned = true)]
			public class VEmpty
			{
			}
		}
		""";

    [Fact]
    public void DescribeNamesTypesNestedInGenericTypesLikeTheSourceGenerator()
    {
        var expected = new Dictionary<string, string>
        {
            ["Outer<string>.VInner"] = "Outer<string>.VInner (versioned)\n1: Value string\n2: Items List<string>",
            ["Outer<int>.Mid.VDeep"] = "Outer<int>.Mid.VDeep (versioned)\n1: Value int",
            ["Outer<int>.VGeneric<string>"] = "Outer<int>.VGeneric<string> (versioned)\n1: Own string\n2: Deep Outer<int>.Mid.VDeep",
            ["Outer<string>.MidGeneric<int>.VDeepest<long>"] =
                "Outer<string>.MidGeneric<int>.VDeepest<long> (versioned)\n1: Map Dictionary<int, long>\n2: Inner Outer<string>.VInner",
        };

        // the runtime serializer
        var assembly = CompileForRuntime(NestedInGenericTypes);
        Type Closed(string definition, params Type[] arguments) => assembly.GetType("VersionedSample." + definition, throwOnError: true)!.MakeGenericType(arguments);
        var types = new Dictionary<string, Type>
        {
            ["Outer<string>.VInner"] = Closed("Outer`1+VInner", typeof(string)),
            ["Outer<int>.Mid.VDeep"] = Closed("Outer`1+Mid+VDeep", typeof(int)),
            ["Outer<int>.VGeneric<string>"] = Closed("Outer`1+VGeneric`1", typeof(int), typeof(string)),
            ["Outer<string>.MidGeneric<int>.VDeepest<long>"] = Closed("Outer`1+MidGeneric`1+VDeepest`1", typeof(string), typeof(int), typeof(long)),
        };
        foreach (var (name, type) in types)
            Assert.Equal(expected[name], BoisContractInfo.Describe(type));

        // the name in error messages too
        var empty = Assert.Throws<InvalidTypeException>(() => BoisContractInfo.Describe(Closed("Outer`1+VEmpty", typeof(string))));
        Assert.Equal(
            "Type 'Outer<string>.VEmpty' is not a valid versioned contract:" + Environment.NewLine +
            "- Type 'Outer<string>.VEmpty' needs at least one member with [BoisMember(slot)].",
            empty.Message);

        // the source generator's slot comments and errors
        var methods = string.Concat(expected.Keys.Append("Outer<string>.VEmpty").Select(static (name, i) => $$"""

				[BoisWriter] public static partial void Write{{i}}({{name}}? model, byte[] output, int position, int length);
			"""));
        var (diagnostics, source) = RunGeneratorWithSource(NestedInGenericTypes, methods);
        var comments = string.Join("\n", source.Split('\n')
            .Select(static x => x.Trim())
            .Where(static x => x.StartsWith("// ", StringComparison.Ordinal))
            .Select(static x => x.Substring(3)));
        foreach (var describe in expected.Values)
            Assert.Contains(describe, comments);
        var error = Assert.Single(diagnostics, static x => x.Id == "BOISGEN003");
        Assert.Equal("Type 'Outer<string>.VEmpty' needs at least one member with [BoisMember(slot)].", error.GetMessage(System.Globalization.CultureInfo.InvariantCulture));
    }

    private static string Source(string usingNamespace, string types, string methods = "")
        => $$"""
			using {{usingNamespace}};
			using System;
			using System.Collections.Generic;
			using System.IO;

			namespace VersionedSample;

			{{types}}

			public static partial class VersionedSampleBois
			{
			{{methods}}
			}
			""";

    private static Assembly CompileForRuntime(string types)
    {
        var references = Test_CodeGenGenerator.GetMetadataReferences()
            .Append(MetadataReference.CreateFromFile(typeof(BoisSerializer).Assembly.Location));
        var compilation = CSharpCompilation.Create(
            "VersionedSampleRuntime" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(Source("Salar.Bois", types), CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest))],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        using var stream = new MemoryStream();
        var result = compilation.Emit(stream);
        Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
        return Assembly.Load(stream.ToArray());
    }

    private static IReadOnlyList<Diagnostic> RunGenerator(string types, string methods)
        => RunGeneratorWithSource(types, methods).Diagnostics;

    private static (IReadOnlyList<Diagnostic> Diagnostics, string Source) RunGeneratorWithSource(string types, string methods)
    {
        var compilation = CSharpCompilation.Create(
            "VersionedSampleGenerator",
            [CSharpSyntaxTree.ParseText(Source("Salar.Bois.CodeGen", types, methods), CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest))],
            Test_CodeGenGenerator.GetMetadataReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        GeneratorDriver driver = CSharpGeneratorDriver.Create(new BoisSourceGenerator());
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out _, out var diagnostics);
        return (diagnostics, string.Concat(driver.GetRunResult().GeneratedTrees.Select(static x => x.GetText().ToString())));
    }
}
