using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Salar.Bois;
using Salar.Bois.Generator;
using Salar.Bois.NetFx.Tests.CodeGenFixtures;
using Salar.BinaryBuffers;
using Salar.BinaryBuffers.Compatibility;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Salar.Bois.NetFx.Tests.Tests;

public class Test_CodeGenGenerator
{
	[Fact]
	public void GeneratedSourceForRepeatedNullableEnumsCompiles()
	{
		var source = """
			using Salar.Bois;
			using System.IO;

			namespace GeneratorCompileSample;

			public enum SampleStatus
			{
				Unknown,
				Active,
				Archived,
			}

			public sealed class RepeatedEnumModel
			{
				public SampleStatus FirstStatus { get; set; }
				public SampleStatus SecondStatus { get; set; }
				public SampleStatus? OptionalStatus1 { get; set; }
				public SampleStatus? OptionalStatus2 { get; set; }
				public SampleStatus? OptionalStatus3 { get; set; }
			}

			public static partial class RepeatedEnumModelBois
			{
				[global::Salar.Bois.CodeGen.BoisReaderAttribute]
				public static partial RepeatedEnumModel? Read(Stream source);

				[global::Salar.Bois.CodeGen.BoisWriterAttribute]
				public static partial void Write(RepeatedEnumModel? model, Stream output);
			}
			""";

		var syntaxTree = CSharpSyntaxTree.ParseText(source, CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest));
		var compilation = CSharpCompilation.Create(
			"GeneratorCompileSample",
			[syntaxTree],
			GetMetadataReferences(),
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

		GeneratorDriver driver = CSharpGeneratorDriver.Create(new BoisSourceGenerator());
		driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var generatorDiagnostics);
		var runResult = driver.GetRunResult();

		Assert.Empty(generatorDiagnostics.Where(static x => x.Severity == DiagnosticSeverity.Error));
		Assert.DoesNotContain("enumValue", string.Concat(runResult.GeneratedTrees.Select(static x => x.GetText().ToString())));
		Assert.Empty(outputCompilation.GetDiagnostics().Where(static x => x.Severity == DiagnosticSeverity.Error));
	}

	[Fact]
	public void GeneratedSourceForMethodsNestedInStructAndRecordContainersCompiles()
	{
		var source = """
			using System.IO;

			namespace GeneratorCompileSample;

			public partial struct StructContainer
			{
				public static partial class Serializer
				{
					[global::Salar.Bois.CodeGen.BoisReaderAttribute]
					public static partial int Read(Stream source);
				}
			}

			public partial record RecordContainer
			{
				public static partial class Serializer
				{
					[global::Salar.Bois.CodeGen.BoisReaderAttribute]
					public static partial int Read(Stream source);
				}
			}

			public partial record struct RecordStructContainer
			{
				public static partial class Serializer
				{
					[global::Salar.Bois.CodeGen.BoisReaderAttribute]
					public static partial int Read(Stream source);
				}
			}
			""";

		var compilation = CSharpCompilation.Create(
			"GeneratorCompileSample",
			[CSharpSyntaxTree.ParseText(source, CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest))],
			GetMetadataReferences(),
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

		GeneratorDriver driver = CSharpGeneratorDriver.Create(new BoisSourceGenerator());
		driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var generatorDiagnostics);
		var generatedSource = string.Concat(driver.GetRunResult().GeneratedTrees.Select(static x => x.GetText().ToString()));

		Assert.Empty(generatorDiagnostics.Where(static x => x.Severity == DiagnosticSeverity.Error));
		Assert.Contains("partial struct StructContainer", generatedSource);
		Assert.Contains("partial record RecordContainer", generatedSource);
		Assert.Contains("partial record struct RecordStructContainer", generatedSource);
		Assert.Empty(outputCompilation.GetDiagnostics().Where(static x => x.Severity == DiagnosticSeverity.Error));
	}

	[Fact]
	public void GeneratedReaderAndWriterRoundTripRepeatedSameTypeValues()
	{
		var init = new CodeGenSameTypeRuntimeModel
		{
			FirstInt32 = 10,
			SecondInt32 = 20,
			OptionalInt32 = 30,
			FirstText = "first",
			SecondText = "second",
			OptionalText1 = "optional-1",
			OptionalText2 = null,
			FirstStatus = CodeGenRuntimeStatus.Active,
			SecondStatus = CodeGenRuntimeStatus.Archived,
			ThirdStatus = CodeGenRuntimeStatus.Unknown,
			OptionalStatus1 = CodeGenRuntimeStatus.Active,
			OptionalStatus2 = null,
			OptionalStatus3 = CodeGenRuntimeStatus.Archived,
			FirstNested = new CodeGenNestedRuntimeModel { Id = 1, Name = "one" },
			SecondNested = new CodeGenNestedRuntimeModel { Id = 2, Name = "two" },
			StatusHistory1 = [CodeGenRuntimeStatus.Unknown, CodeGenRuntimeStatus.Active],
			StatusHistory2 = [CodeGenRuntimeStatus.Archived, CodeGenRuntimeStatus.Active],
			StatusValues1 =
			{
				[CodeGenRuntimeStatus.Active] = new CodeGenNestedRuntimeModel { Id = 3, Name = "three" },
			},
			StatusValues2 =
			{
				[CodeGenRuntimeStatus.Archived] = new CodeGenNestedRuntimeModel { Id = 4, Name = "four" },
			},
		};

		using var stream = new MemoryStream();

		CodeGenSameTypeRuntimeModelBois.Write(init, stream);
		stream.Position = 0;
		var final = CodeGenSameTypeRuntimeModelBois.Read(stream);

		Assert.NotNull(final);
		Assert.Equal(init.FirstInt32, final.FirstInt32);
		Assert.Equal(init.SecondInt32, final.SecondInt32);
		Assert.Equal(init.OptionalInt32, final.OptionalInt32);
		Assert.Equal(init.FirstText, final.FirstText);
		Assert.Equal(init.SecondText, final.SecondText);
		Assert.Equal(init.OptionalText1, final.OptionalText1);
		Assert.Equal(init.OptionalText2, final.OptionalText2);
		Assert.Equal(init.FirstStatus, final.FirstStatus);
		Assert.Equal(init.SecondStatus, final.SecondStatus);
		Assert.Equal(init.ThirdStatus, final.ThirdStatus);
		Assert.Equal(init.OptionalStatus1, final.OptionalStatus1);
		Assert.Equal(init.OptionalStatus2, final.OptionalStatus2);
		Assert.Equal(init.OptionalStatus3, final.OptionalStatus3);
		AssertNested(init.FirstNested, final.FirstNested);
		AssertNested(init.SecondNested, final.SecondNested);
		Assert.Equal(init.StatusHistory1, final.StatusHistory1);
		Assert.Equal(init.StatusHistory2, final.StatusHistory2);
		AssertNested(init.StatusValues1[CodeGenRuntimeStatus.Active], final.StatusValues1[CodeGenRuntimeStatus.Active]);
		AssertNested(init.StatusValues2[CodeGenRuntimeStatus.Archived], final.StatusValues2[CodeGenRuntimeStatus.Archived]);
	}

	[Fact]
	public void MovedCompanyModelGeneratedMethodsRoundTripSupportedMembers()
	{
		var init = new CompanyModel
		{
			Id = Guid.Parse("3f67f0a3-6ef2-4649-8e6c-f41d1922b668"),
			Name = "Salar Code",
			Address = "Unit Test Street",
			Phone = "+1-555-0100",
			Founded = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
			Revenue = 123456.789m,
			IsActive = true,
		};
		init.AddEmployee("Alice");
		init.AddEmployee("Bob");

		var streamFinal = RoundTrip(init, CompanyModelBois.WriteCompanyModel, CompanyModelBois.ReadCompanyModel);
		AssertCompanySupportedMembers(init, streamFinal);

		var writerBuffer = new byte[4096];
		var writer = new BinaryBufferWriter(writerBuffer, 13, writerBuffer.Length - 13);
		CompanyModelBois.WriteCompanyModel(init, writer, Encoding.UTF8);
		var readerFinal = CompanyModelBois.ReadCompanyModel(new BinaryBufferReader(writerBuffer, 13, writerBuffer.Length - 13), Encoding.UTF8);
		AssertCompanySupportedMembers(init, readerFinal);

		var buffer = new byte[4096];
		CompanyModelBois.WriteCompanyModel(init, buffer, 11, buffer.Length - 11);
		var bufferFinal = CompanyModelBois.ReadCompanyModel(buffer, 11, buffer.Length - 11);
		AssertCompanySupportedMembers(init, bufferFinal);

		var wholeBuffer = new byte[4096];
		CompanyModelBois.WriteCompanyModel(init, wholeBuffer, 0, wholeBuffer.Length);
		var wholeBufferFinal = CompanyModelBois.ReadCompanyModel(wholeBuffer);
		AssertCompanySupportedMembers(init, wholeBufferFinal);

		var segmentBuffer = new byte[4096];
		CompanyModelBois.WriteCompanyModel(init, segmentBuffer, 17, segmentBuffer.Length - 17);
		var segment = new ArraySegment<byte>(segmentBuffer, 17, segmentBuffer.Length - 17);
		var segmentFinal = CompanyModelBois.ReadCompanyModel(segment);
		AssertCompanySupportedMembers(init, segmentFinal);

		var segmentInFinal = CompanyModelBois.ReadCompanyModelIn(in segment);
		AssertCompanySupportedMembers(init, segmentInFinal);

		var nestedFinal = RoundTrip(init, Holding.CompanyModelSerializer.WriteCompanyModel, Holding.CompanyModelSerializer.ReadCompanyModel);
		AssertCompanySupportedMembers(init, nestedFinal);
	}

	[Fact]
	public void MovedSourceGeneratorScenariosRoundTripPrimitiveAndNestedVariations()
	{
		var primitive = CreatePrimitiveScenario();
		var primitiveFinal = RoundTrip(primitive, SourceGeneratorScenariosBois.WritePrimitiveScenario, SourceGeneratorScenariosBois.ReadPrimitiveScenario);
		AssertPrimitiveScenario(primitive, primitiveFinal);

		var collection = new CollectionScenario
		{
			Names = ["one", "two"],
			Numbers = [1, 2, 3],
			Scores = { ["first"] = 10, ["second"] = 20 },
		};
		collection.Headers.Add("x-one", "1");
		collection.Headers.Add("x-two", "2");
		var collectionFinal = RoundTrip(collection, SourceGeneratorScenariosBois.WriteCollectionScenario, SourceGeneratorScenariosBois.ReadCollectionScenario);
		AssertCollectionScenario(collection, collectionFinal);

		var nested = new NestedScenario
		{
			Primitive = primitive,
			NullablePrimitive = CreatePrimitiveScenario("nullable"),
			Location = new ScenarioStruct { X = 7, Y = 9 },
			Empty = new EmptyScenario(),
		};
		var nestedFinal = RoundTrip(nested, SourceGeneratorScenariosBois.WriteNestedScenario, SourceGeneratorScenariosBois.ReadNestedScenario);
		AssertNestedScenario(nested, nestedFinal);

		var reused = new ReusedNestedScenario
		{
			First = CreatePrimitiveScenario("first"),
			Second = CreatePrimitiveScenario("second"),
			Optional = CreatePrimitiveScenario("optional"),
		};
		var reusedFinal = RoundTrip(reused, SourceGeneratorScenariosBois.WriteReusedNestedScenario, SourceGeneratorScenariosBois.ReadReusedNestedScenario);
		AssertPrimitiveScenario(reused.First, reusedFinal!.First);
		AssertPrimitiveScenario(reused.Second, reusedFinal.Second);
		AssertPrimitiveScenario(reused.Optional, reusedFinal.Optional);
	}

	[Fact]
	public void GeneratedSpanMethodsRoundTripPrimitiveScenario()
	{
		var expected = CreatePrimitiveScenario();
		var buffer = new byte[4096];

		SourceGeneratorScenariosBois.WritePrimitiveScenarioSpan(expected, buffer);
		AssertPrimitiveScenario(expected, SourceGeneratorScenariosBois.ReadPrimitiveScenarioReadOnlySpan(buffer));

		Array.Clear(buffer);
		SourceGeneratorScenariosBois.WritePrimitiveScenarioSpanReversed(buffer, expected);
		AssertPrimitiveScenario(expected, SourceGeneratorScenariosBois.ReadPrimitiveScenarioSpan(buffer));

		Array.Clear(buffer);
		var spanWriter = new BinarySpanBufferWriter(buffer);
		SourceGeneratorScenariosBois.WritePrimitiveScenarioBinarySpanBufferWriter(expected, ref spanWriter);
		var spanReader = new BinarySpanBufferReader(buffer);
		AssertPrimitiveScenario(expected, SourceGeneratorScenariosBois.ReadPrimitiveScenarioBinarySpanBufferReader(ref spanReader));

		Array.Clear(buffer);
		var spanWriterReversed = new BinarySpanBufferWriter(buffer);
		SourceGeneratorScenariosBois.WritePrimitiveScenarioBinarySpanBufferWriter(ref spanWriterReversed, expected);
		var spanReaderWithEncoding = new BinarySpanBufferReader(buffer);
		AssertPrimitiveScenario(expected, SourceGeneratorScenariosBois.ReadPrimitiveScenarioBinarySpanBufferReader(ref spanReaderWithEncoding, Encoding.UTF8));
	}

	[Fact]
	public void MovedSourceGeneratorScenariosRoundTripSameTypeAndRootKnownTypes()
	{
		var sameType = new SameTypeCastingScenario
		{
			FirstInt32 = 1,
			SecondInt32 = 2,
			OptionalInt32 = 3,
			FirstText = "first",
			SecondText = "second",
			OptionalText1 = "optional-1",
			OptionalText2 = null,
			FirstStatus = ScenarioStatus.Active,
			SecondStatus = ScenarioStatus.Archived,
			ThirdStatus = ScenarioStatus.Unknown,
			OptionalStatus1 = ScenarioStatus.Active,
			OptionalStatus2 = null,
			OptionalStatus3 = ScenarioStatus.Archived,
			FirstLocation = new ScenarioStruct { X = 10, Y = 11 },
			SecondLocation = new ScenarioStruct { X = 20, Y = 21 },
			FirstPrimitive = CreatePrimitiveScenario("first-primitive"),
			SecondPrimitive = CreatePrimitiveScenario("second-primitive"),
			OptionalPrimitive1 = CreatePrimitiveScenario("optional-primitive-1"),
			OptionalPrimitive2 = null,
			StatusHistory1 = [ScenarioStatus.Unknown, ScenarioStatus.Active],
			StatusHistory2 = [ScenarioStatus.Archived, ScenarioStatus.Active],
			StatusValues1 = { [ScenarioStatus.Active] = CreatePrimitiveScenario("active") },
			StatusValues2 = { [ScenarioStatus.Archived] = CreatePrimitiveScenario("archived") },
		};
		var sameTypeFinal = RoundTrip(sameType, SourceGeneratorScenariosBois.WriteSameTypeCastingScenario, SourceGeneratorScenariosBois.ReadSameTypeCastingScenario);
		AssertSameTypeCastingScenario(sameType, sameTypeFinal);

		var contract = new ContractScenario { First = 1, Second = 2, Third = 3, Ignored = 4 };
		var contractFinal = RoundTrip(contract, SourceGeneratorScenariosBois.WriteContractScenario, SourceGeneratorScenariosBois.ReadContractScenario);
		Assert.NotNull(contractFinal);
		Assert.Equal(contract.First, contractFinal.First);
		Assert.Equal(contract.Second, contractFinal.Second);
		Assert.Equal(contract.Third, contractFinal.Third);
		Assert.Equal(default, contractFinal.Ignored);

		var fieldsOnly = new ContractFieldsOnlyScenario { FieldValue = 10, IgnoredProperty = 20 };
		var fieldsOnlyFinal = RoundTrip(fieldsOnly, SourceGeneratorScenariosBois.WriteContractFieldsOnlyScenario, SourceGeneratorScenariosBois.ReadContractFieldsOnlyScenario);
		Assert.NotNull(fieldsOnlyFinal);
		Assert.Equal(fieldsOnly.FieldValue, fieldsOnlyFinal.FieldValue);
		Assert.Equal(default, fieldsOnlyFinal.IgnoredProperty);

		var propertiesOnly = new ContractPropertiesOnlyScenario { IgnoredField = 30, PropertyValue = 40 };
		var propertiesOnlyFinal = RoundTrip(propertiesOnly, SourceGeneratorScenariosBois.WriteContractPropertiesOnlyScenario, SourceGeneratorScenariosBois.ReadContractPropertiesOnlyScenario);
		Assert.NotNull(propertiesOnlyFinal);
		Assert.Equal(default, propertiesOnlyFinal.IgnoredField);
		Assert.Equal(propertiesOnly.PropertyValue, propertiesOnlyFinal.PropertyValue);

		var structValue = new ScenarioStruct { X = 42, Y = 43 };
		var structFinal = RoundTrip(structValue, SourceGeneratorScenariosBois.WriteScenarioStruct, SourceGeneratorScenariosBois.ReadScenarioStruct);
		Assert.Equal(structValue.X, structFinal.X);
		Assert.Equal(structValue.Y, structFinal.Y);

		Assert.Empty(RoundTrip(new EmptyScenario(), SourceGeneratorScenariosBois.WriteEmptyScenario, SourceGeneratorScenariosBois.ReadEmptyScenario)!.GetType().GetProperties());
		Assert.Equal(["a", "b"], RoundTrip(new List<string> { "a", "b" }, SourceGeneratorScenariosBois.WriteStringList, SourceGeneratorScenariosBois.ReadStringList));
		Assert.Equal(new Dictionary<string, int> { ["one"] = 1, ["two"] = 2 }, RoundTrip(new Dictionary<string, int> { ["one"] = 1, ["two"] = 2 }, SourceGeneratorScenariosBois.WriteStringIntDictionary, SourceGeneratorScenariosBois.ReadStringIntDictionary));
		Assert.Equal([1, 2, 3], RoundTrip(new[] { 1, 2, 3 }, SourceGeneratorScenariosBois.WriteInt32Array, SourceGeneratorScenariosBois.ReadInt32Array));
		Assert.Equal("hello", RoundTripString("hello"));
	}

	[Fact]
	public void GeneratedSourceForDifferentNestedTypesCompiles()
	{
		var source = """
			using Salar.Bois;
			using System.IO;

			namespace GeneratorCompileSample;

			public sealed class TypeA
			{
				public int Value { get; set; }
			}

			public sealed class TypeB
			{
				public string Text { get; set; } = "";
			}

			public sealed class DifferentNestedTypesModel
			{
				public TypeA First { get; set; } = new();
				public TypeB Second { get; set; } = new();
			}

			public static partial class DifferentNestedTypesModelBois
			{
				[global::Salar.Bois.CodeGen.BoisReaderAttribute]
				public static partial DifferentNestedTypesModel? Read(Stream source);

				[global::Salar.Bois.CodeGen.BoisWriterAttribute]
				public static partial void Write(DifferentNestedTypesModel? model, Stream output);
			}
			""";

		var syntaxTree = CSharpSyntaxTree.ParseText(source, CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest));
		var compilation = CSharpCompilation.Create(
			"GeneratorCompileSample",
			[syntaxTree],
			GetMetadataReferences(),
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

		GeneratorDriver driver = CSharpGeneratorDriver.Create(new BoisSourceGenerator());
		driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var generatorDiagnostics);

		Assert.Empty(generatorDiagnostics.Where(static x => x.Severity == DiagnosticSeverity.Error));
		Assert.Empty(outputCompilation.GetDiagnostics().Where(static x => x.Severity == DiagnosticSeverity.Error));
	}

	[Fact]
	public void DifferentNestedTypesRoundTripReadAndWrite()
	{
		var init = new DifferentNestedTypesModel
		{
			First = new DifferentNestedTypeA { Value = 42 },
			Second = new DifferentNestedTypeB { Text = "hello" },
		};

		using var stream = new MemoryStream();
		DifferentNestedTypesModelBois.Write(init, stream);
		stream.Position = 0;
		var final = DifferentNestedTypesModelBois.Read(stream);

		Assert.NotNull(final);
		Assert.NotNull(final.First);
		Assert.Equal(init.First.Value, final.First.Value);
		Assert.NotNull(final.Second);
		Assert.Equal(init.Second.Text, final.Second.Text);
	}

	[Fact]
	public void StructMembersCrossReadBetweenRuntimeAndGenerated()
	{
		var init = CreateNestedScenario();
		var serializer = new BoisSerializer();

		var runtimeBytes = SerializeWithBoisSerializer(init);
		AssertNestedScenario(init, SourceGeneratorScenariosBois.ReadNestedScenario(new MemoryStream(runtimeBytes)));

		var generatedBytes = SerializeWithCodeGen(init, SourceGeneratorScenariosBois.WriteNestedScenario);
		AssertNestedScenario(init, serializer.Deserialize<NestedScenario>(new MemoryStream(generatedBytes)));
	}

	[Fact]
	public void NullItemsOfAClassCrossReadBetweenRuntimeAndGenerated()
	{
		// a null item is 0x40 where the item's member count would be
		AssertNullItems(new List<NullItemScenario?> { new() { A = 1, B = "x" }, null }, "828202817840",
			SourceGeneratorScenariosBois.WriteNullItemList, SourceGeneratorScenariosBois.ReadNullItemList);
		AssertNullItems(new NullItemScenario?[] { null }, "8140",
			SourceGeneratorScenariosBois.WriteNullItemArray, SourceGeneratorScenariosBois.ReadNullItemArray);
		AssertNullItems(new NullItemHolderScenario { Items = [null] }, "818140",
			SourceGeneratorScenariosBois.WriteNullItemHolder, SourceGeneratorScenariosBois.ReadNullItemHolder);
		AssertNullItems(new Dictionary<int, NullItemScenario?> { [1] = null }, "810240",
			SourceGeneratorScenariosBois.WriteNullItemDictionary, SourceGeneratorScenariosBois.ReadNullItemDictionary);
	}

	[Fact]
	public void HiddenAndOverriddenMembersAreListedLikeTheRuntime()
	{
		// an override hides the base property: one member
		AssertMemberList(new MemberOverrideScenario { Value = 1 }, "8102",
			MemberListScenariosBois.WriteOverride, MemberListScenariosBois.ReadOverride,
			static x => Assert.Equal(1, x.Value));

		// new with the same type hides the base property: only the derived one is written
		var newSameType = new MemberNewSameTypeScenario { Value = 2 };
		((MemberNewSameTypeBase)newSameType).Value = 7;
		AssertMemberList(newSameType, "8104",
			MemberListScenariosBois.WriteNewSameType, MemberListScenariosBois.ReadNewSameType,
			static x =>
			{
				Assert.Equal(2, x.Value);
				Assert.Equal(0, ((MemberNewSameTypeBase)x).Value);
			});

		// new with another type: both, the derived one first
		var newOtherType = new MemberNewOtherTypeScenario { Value = "s4" };
		((MemberNewOtherTypeBase)newOtherType).Value = 3;
		AssertMemberList(newOtherType, "8282733406",
			MemberListScenariosBois.WriteNewOtherType, MemberListScenariosBois.ReadNewOtherType,
			static x =>
			{
				Assert.Equal("s4", x.Value);
				Assert.Equal(3, ((MemberNewOtherTypeBase)x).Value);
			});

		// hidden fields stay listed, the derived one first
		var newFieldSameType = new MemberNewFieldSameTypeScenario { Value = 6 };
		((MemberNewFieldSameTypeBase)newFieldSameType).Value = 5;
		AssertMemberList(newFieldSameType, "820C0A",
			MemberListScenariosBois.WriteNewFieldSameType, MemberListScenariosBois.ReadNewFieldSameType,
			static x =>
			{
				Assert.Equal(6, x.Value);
				Assert.Equal(5, ((MemberNewFieldSameTypeBase)x).Value);
			});

		var newFieldOtherType = new MemberNewFieldOtherTypeScenario { Value = "8" };
		((MemberNewFieldOtherTypeBase)newFieldOtherType).Value = 7;
		AssertMemberList(newFieldOtherType, "8281380E",
			MemberListScenariosBois.WriteNewFieldOtherType, MemberListScenariosBois.ReadNewFieldOtherType,
			static x =>
			{
				Assert.Equal("8", x.Value);
				Assert.Equal(7, ((MemberNewFieldOtherTypeBase)x).Value);
			});

		// three levels with new: only the most derived one
		var threeLevel = new MemberThreeLevelScenario { Value = 18 };
		((MemberLevelB)threeLevel).Value = 2;
		((MemberLevelA)threeLevel).Value = 1;
		AssertMemberList(threeLevel, "8124",
			MemberListScenariosBois.WriteThreeLevel, MemberListScenariosBois.ReadThreeLevel,
			static x =>
			{
				Assert.Equal(18, x.Value);
				Assert.Equal(0, ((MemberLevelB)x).Value);
				Assert.Equal(0, ((MemberLevelA)x).Value);
			});
	}

	[Fact]
	public void MemberOrderIsFieldsThenPropertiesDerivedFirst()
	{
		// DerivedField, BaseField, DerivedProp, BaseProp
		AssertMemberList(new MemberOrderScenario { BaseField = 4, BaseProp = 2, DerivedField = 3, DerivedProp = 1 }, "8406080204",
			MemberListScenariosBois.WriteOrder, MemberListScenariosBois.ReadOrder,
			static x =>
			{
				Assert.Equal(4, x.BaseField);
				Assert.Equal(2, x.BaseProp);
				Assert.Equal(3, x.DerivedField);
				Assert.Equal(1, x.DerivedProp);
			});
	}

	[Fact]
	public void NonPublicAccessorsAndReadonlyFieldsAreSerializedLikeTheRuntime()
	{
		var privateSetter = new MemberPrivateSetterScenario();
		privateSetter.SetA(9);
		AssertMemberList(privateSetter, "8112",
			MemberListScenariosBois.WritePrivateSetter, MemberListScenariosBois.ReadPrivateSetter,
			static x => Assert.Equal(9, x.A));

		var protectedSetter = new MemberProtectedSetterScenario();
		protectedSetter.SetP(20);
		AssertMemberList(protectedSetter, "8128",
			MemberListScenariosBois.WriteProtectedSetter, MemberListScenariosBois.ReadProtectedSetter,
			static x => Assert.Equal(20, x.P));

		AssertMemberList(new MemberInternalSetterScenario { I = 21 }, "812A",
			MemberListScenariosBois.WriteInternalSetter, MemberListScenariosBois.ReadInternalSetter,
			static x => Assert.Equal(21, x.I));

		AssertMemberList(new MemberReadonlyFieldScenario(22), "812C",
			MemberListScenariosBois.WriteReadonlyField, MemberListScenariosBois.ReadReadonlyField,
			static x => Assert.Equal(22, x.R));

		AssertMemberList(new MemberInitSetterScenario { I = 23 }, "812E",
			MemberListScenariosBois.WriteInitSetter, MemberListScenariosBois.ReadInitSetter,
			static x => Assert.Equal(23, x.I));

		AssertMemberList(new MemberPrivateGetterScenario { W = 24 }, "8130",
			MemberListScenariosBois.WritePrivateGetter, MemberListScenariosBois.ReadPrivateGetter,
			static x => Assert.Equal(24, x.PeekW()));

		// reflection doesn't see a base class's private setter, so A is not a member
		var inheritedPrivateSetter = new MemberInheritedPrivateSetterScenario { B = 4 };
		inheritedPrivateSetter.SetA(3);
		AssertMemberList(inheritedPrivateSetter, "8108",
			MemberListScenariosBois.WriteInheritedPrivateSetter, MemberListScenariosBois.ReadInheritedPrivateSetter,
			static x =>
			{
				Assert.Equal(4, x.B);
				Assert.Equal(0, x.A);
			});
	}

	[Fact]
	public void SetOnlyPropertyIsSkippedSilently()
	{
		// the runtime serializer can't build a writer for this type, so only the generated code is checked
		var bytes = SerializeWithCodeGen(new MemberSetOnlyScenario { X = 3, Y = 7 }, MemberListScenariosBois.WriteSetOnly);
		Assert.Equal("810E", Convert.ToHexString(bytes));

		var back = MemberListScenariosBois.ReadSetOnly(new MemoryStream(bytes));
		Assert.NotNull(back);
		Assert.Equal(7, back.Y);
		Assert.Equal(0, back.PeekX());
	}

	[Fact]
	public void StructAndGenericMembersWithNonPublicAccessorsAreSerializedLikeTheRuntime()
	{
		var privateSetterStruct = new MemberPrivateSetterStruct { B = 6, C = 7 };
		privateSetterStruct.SetA(5);
		AssertMemberList(privateSetterStruct, "0A0C0E",
			MemberListScenariosBois.WritePrivateSetterStruct, MemberListScenariosBois.ReadPrivateSetterStruct,
			static x =>
			{
				Assert.Equal(5, x.A);
				Assert.Equal(6, x.B);
				Assert.Equal(7, x.PeekC());
			});

		AssertMemberList(new MemberReadonlyFieldStruct(8, 9), "1012",
			MemberListScenariosBois.WriteReadonlyFieldStruct, MemberListScenariosBois.ReadReadonlyFieldStruct,
			static x =>
			{
				Assert.Equal(8, x.R);
				Assert.Equal(9, x.Other);
			});

		// fields first: R, then Value and Plain
		AssertMemberList(new MemberGenericPrivateSetter<string>("g", 10) { Plain = 11 }, "8314816716",
			MemberListScenariosBois.WriteGenericPrivateSetter, MemberListScenariosBois.ReadGenericPrivateSetter,
			static x =>
			{
				Assert.Equal("g", x.Value);
				Assert.Equal(10, x.R);
				Assert.Equal(11, x.Plain);
			});
	}

	[Fact]
	public void NestedObjectsWithNonPublicAccessorsAreSerializedLikeTheRuntime()
	{
		var inner = new MemberPrivateSetterStruct { B = 2, C = 3 };
		inner.SetA(1);
		var hidden = new MemberNewFieldSameTypeScenario { Value = 6 };
		((MemberNewFieldSameTypeBase)hidden).Value = 5;
		var init = new MemberNestedAccessorScenario
		{
			Inner = inner,
			InnerReadonly = new MemberReadonlyFieldStruct(4, 7),
			Hidden = hidden,
		};
		init.SetPrivateGetter(new MemberPrivateGetterScenario { W = 8 });

		AssertMemberList(init, "84020406080E00820C0A008110",
			MemberListScenariosBois.WriteNestedAccessor, MemberListScenariosBois.ReadNestedAccessor,
			static x =>
			{
				Assert.Equal(1, x.Inner.A);
				Assert.Equal(2, x.Inner.B);
				Assert.Equal(3, x.Inner.PeekC());
				Assert.Equal(4, x.InnerReadonly.R);
				Assert.Equal(7, x.InnerReadonly.Other);
				Assert.NotNull(x.Hidden);
				Assert.Equal(6, x.Hidden.Value);
				Assert.Equal(5, ((MemberNewFieldSameTypeBase)x.Hidden).Value);
				Assert.NotNull(x.PrivateGetter);
				Assert.Equal(8, x.PrivateGetter.PeekW());
			});
	}

	[Fact]
	public void MembersWithTheSameNameInDifferentTypesGetTheirOwnAccessors()
	{
		// a hidden base property and the derived one that hides it, both with protected setters
		var first = new MemberSameNameProtectedBase();
		first.SetBaseA(3);
		var second = new MemberSameNameProtectedDerived();
		second.SetA(5);
		second.SetBaseA(1);
		AssertMemberList(new MemberSameNameProtectedHolder { First = first, Second = second }, "8200810600810A",
			MemberListScenariosBois.WriteSameNameProtected, MemberListScenariosBois.ReadSameNameProtected,
			static x =>
			{
				Assert.NotNull(x.First);
				Assert.Equal(3, x.First.A);
				Assert.NotNull(x.Second);
				Assert.Equal(5, x.Second.A);
				// hidden, so not written
				Assert.Equal(0, ((MemberSameNameProtectedBase)x.Second).A);
			});

		// two structs: a private setter and an init setter
		var privateStruct = new MemberSameNamePrivateStruct();
		privateStruct.SetA(6);
		AssertMemberList(new MemberSameNameStructHolder { First = privateStruct, Second = new MemberSameNameInitStruct { A = 7 } }, "820C0E",
			MemberListScenariosBois.WriteSameNameStruct, MemberListScenariosBois.ReadSameNameStruct,
			static x =>
			{
				Assert.Equal(6, x.First.A);
				Assert.Equal(7, x.Second.A);
			});

		// two generic types
		var genericFirst = new MemberSameNameGenericFirst<int>();
		genericFirst.SetA(8);
		var genericSecond = new MemberSameNameGenericSecond<string>();
		genericSecond.SetA("g");
		AssertMemberList(new MemberSameNameGenericHolder { First = genericFirst, Second = genericSecond }, "8200811000818167",
			MemberListScenariosBois.WriteSameNameGeneric, MemberListScenariosBois.ReadSameNameGeneric,
			static x =>
			{
				Assert.NotNull(x.First);
				Assert.Equal(8, x.First.A);
				Assert.NotNull(x.Second);
				Assert.Equal("g", x.Second.A);
			});
	}

	[Fact]
	public void MemberTheTargetFrameworkCannotReachIsReported()
	{
		// before .NET 8 there is no UnsafeAccessorAttribute: no private setter can be reached
		var diagnostics = RunGeneratorOnMiniCoreLib(unsafeAccessorVersion: null);
		Assert.Equal(4, diagnostics.Count(static x => x.Id == "BOISGEN004"));
		// a numbered private setter in a versioned type too
		Assert.Single(diagnostics, static x => x.Id == "BOISGEN004" && x.GetMessage(CultureInfo.InvariantCulture).Contains("'VersionedModel.V'"));
		// members with the same name in two types are each reported
		var other = Assert.Single(diagnostics, static x => x.Id == "BOISGEN004" && x.GetMessage(CultureInfo.InvariantCulture).Contains("'OtherModel.A'"));
		Assert.Equal("A", other.Location.SourceTree!.GetText().ToString(other.Location.SourceSpan));
		var diagnostic = Assert.Single(diagnostics, static x => x.Id == "BOISGEN004" && x.GetMessage(CultureInfo.InvariantCulture).Contains("'Model.A'"));
		Assert.NotEqual(other.Location, diagnostic.Location);
		Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
		Assert.Equal("A", diagnostic.Location.SourceTree!.GetText().ToString(diagnostic.Location.SourceSpan));
		Assert.Contains("'Model.A' is serialized by BoisSerializer", diagnostic.GetMessage(CultureInfo.InvariantCulture));
		Assert.Contains("[BoisMember(false)]", diagnostic.GetMessage(CultureInfo.InvariantCulture));

		// .NET 8 has UnsafeAccessor, but not for members of generic types
		diagnostics = RunGeneratorOnMiniCoreLib(unsafeAccessorVersion: "8.0.0.0");
		diagnostic = Assert.Single(diagnostics, static x => x.Id == "BOISGEN004");
		Assert.Equal("G", diagnostic.Location.SourceTree!.GetText().ToString(diagnostic.Location.SourceSpan));
		Assert.Contains("'GenericModel<int>.G'", diagnostic.GetMessage(CultureInfo.InvariantCulture));

		// .NET 9 has both
		Assert.DoesNotContain(RunGeneratorOnMiniCoreLib(unsafeAccessorVersion: "9.0.0.0"), static x => x.Id == "BOISGEN004");
	}

	/// <summary>
	/// Runs the generator on a model with private setters, compiled against a small core library, which has
	/// <c>UnsafeAccessorAttribute</c> only when <paramref name="unsafeAccessorVersion"/> is given.
	/// </summary>
	private static ImmutableArray<Diagnostic> RunGeneratorOnMiniCoreLib(string? unsafeAccessorVersion)
	{
		var coreSource = """
			namespace System
			{
				public class Object { }
				public abstract class ValueType { }
				public struct Void { }
				public struct Boolean { }
				public struct Byte { }
				public struct Int32 { }
				public sealed class String { }
				public abstract class Attribute { }
				public abstract class Enum : ValueType { }
			}
			namespace System.IO
			{
				public abstract class Stream { }
			}
			""";
		if (unsafeAccessorVersion is not null)
		{
			coreSource = $$"""
				[assembly: System.Reflection.AssemblyVersion("{{unsafeAccessorVersion}}")]

				""" + coreSource + """

				namespace System.Reflection
				{
					public sealed class AssemblyVersionAttribute : Attribute { public AssemblyVersionAttribute(string version) { } }
				}
				namespace System.Runtime.CompilerServices
				{
					public enum UnsafeAccessorKind { Constructor, Method, StaticMethod, Field, StaticField }
					public sealed class UnsafeAccessorAttribute : Attribute
					{
						public UnsafeAccessorAttribute(UnsafeAccessorKind kind) { }
						public string Name { get; set; }
					}
				}
				""";
		}

		var coreLib = CSharpCompilation.Create(
			"MiniCoreLib",
			[CSharpSyntaxTree.ParseText(coreSource, CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest))],
			[],
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

		var source = """
			namespace Salar.Bois.CodeGen
			{
				public sealed class BoisWriterAttribute : System.Attribute { }
				public sealed class BoisReaderAttribute : System.Attribute { }
				public sealed class BoisContractAttribute : System.Attribute { public bool Versioned { get; set; } }
				public sealed class BoisMemberAttribute : System.Attribute { public BoisMemberAttribute(int index) { } }
			}

			namespace Sample
			{
				// a numbered private setter in a versioned type is reached the same way
				[Salar.Bois.CodeGen.BoisContract(Versioned = true)]
				public class VersionedModel
				{
					[Salar.Bois.CodeGen.BoisMember(1)]
					public int V { get; private set; }
				}

				public class Model
				{
					public int A { get; private set; }
					public int B { get; set; }
					public OtherModel Other { get; set; }
				}

				// a member with the same name as Model.A, in the same generated file
				public class OtherModel
				{
					public int A { get; private set; }
				}

				public class GenericModel<T>
				{
					public int G { get; private set; }
				}

				public static partial class ModelBois
				{
					[Salar.Bois.CodeGen.BoisWriter]
					public static partial void Write(Model model, System.IO.Stream output);

					[Salar.Bois.CodeGen.BoisWriter]
					public static partial void WriteGeneric(GenericModel<int> model, System.IO.Stream output);

					[Salar.Bois.CodeGen.BoisWriter]
					public static partial void WriteVersioned(VersionedModel model, byte[] output, int position, int length);
				}
			}
			""";

		var compilation = CSharpCompilation.Create(
			"MiniCoreLibSample",
			[CSharpSyntaxTree.ParseText(source, CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest))],
			[coreLib.ToMetadataReference()],
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

		GeneratorDriver driver = CSharpGeneratorDriver.Create(new BoisSourceGenerator());
		driver.RunGeneratorsAndUpdateCompilation(compilation, out _, out var generatorDiagnostics);
		return generatorDiagnostics;
	}

	/// <summary>
	/// Both serializers write <paramref name="hex"/>, the runtime serializer's bytes, and each reads its own and the
	/// other's bytes back.
	/// </summary>
	private static void AssertMemberList<T>(T init, string hex, Action<T, Stream> writeCodeGen, Func<Stream, T?> readCodeGen, Action<T> check)
	{
		var runtimeBytes = SerializeWithBoisSerializer(init);
		var generatedBytes = SerializeWithCodeGen(init, writeCodeGen);
		Assert.Equal(hex, Convert.ToHexString(runtimeBytes));
		Assert.Equal(hex, Convert.ToHexString(generatedBytes));

		var serializer = new BoisSerializer { Encoding = Encoding.UTF8 };
		foreach (var bytes in new[] { runtimeBytes, generatedBytes })
		{
			check(serializer.Deserialize<T>(new MemoryStream(bytes))!);
			check(readCodeGen(new MemoryStream(bytes))!);
		}
	}

	/// <summary>Both serializers write <paramref name="hex"/>, and each reads its own and the other's bytes back.</summary>
	private static void AssertNullItems<T>(T init, string hex, Action<T, Stream> writeCodeGen, Func<Stream, T?> readCodeGen)
	{
		var runtimeBytes = SerializeWithBoisSerializer(init);
		var generatedBytes = SerializeWithCodeGen(init, writeCodeGen);
		Assert.Equal(hex, Convert.ToHexString(runtimeBytes));
		Assert.Equal(hex, Convert.ToHexString(generatedBytes));

		var serializer = new BoisSerializer { Encoding = Encoding.UTF8 };
		foreach (var bytes in new[] { runtimeBytes, generatedBytes })
		{
			Assert.Equivalent(init, serializer.Deserialize<T>(new MemoryStream(bytes)), strict: true);
			Assert.Equivalent(init, readCodeGen(new MemoryStream(bytes)), strict: true);
		}
	}

	[Fact]
	public void GeneratedWritersAreBinaryCompatibleWithBoisSerializerForSampleTypes()
	{
		AssertBinaryCompatible("CompanyModel", CreateCompanyModel(), CompanyModelBois.WriteCompanyModel);
		AssertBinaryCompatible("Holding.CompanyModelSerializer", CreateCompanyModel(), Holding.CompanyModelSerializer.WriteCompanyModel);

		AssertBinaryCompatible("PrimitiveScenario", CreatePrimitiveScenario(), SourceGeneratorScenariosBois.WritePrimitiveScenario);
		AssertBinaryCompatible("CollectionScenario", CreateCollectionScenario(), SourceGeneratorScenariosBois.WriteCollectionScenario);
		AssertBinaryCompatible("NestedScenario", CreateNestedScenario(), SourceGeneratorScenariosBois.WriteNestedScenario);
		AssertBinaryCompatible("ReusedNestedScenario", CreateReusedNestedScenario(), SourceGeneratorScenariosBois.WriteReusedNestedScenario);
		AssertBinaryCompatible("SameTypeCastingScenario", CreateSameTypeCastingScenario(), SourceGeneratorScenariosBois.WriteSameTypeCastingScenario);
		AssertBinaryCompatible("InheritedMemberScenario", new InheritedMemberScenario { DerivedValue = 10, BaseValue = 20 }, SourceGeneratorScenariosBois.WriteInheritedMemberScenario);
		AssertBinaryCompatible("IndexedInheritedMemberScenario", new IndexedInheritedMemberScenario
		{
			DerivedIndexedValue = 10,
			DerivedDefaultValue = 20,
			DerivedMiddleIndexedValue = 30,
			DerivedSecondDefaultValue = 40,
			DerivedLateIndexedValue = 50,
			BaseDefaultValue = 60,
			BaseIndexedValue = 70,
			BaseLastIndexedValue = 80,
			ExcludedBaseValue = 90,
		}, SourceGeneratorScenariosBois.WriteIndexedInheritedMemberScenario);
		AssertBinaryCompatible("ContractScenario", new ContractScenario { First = 1, Second = 2, Third = 3, Ignored = 4 }, SourceGeneratorScenariosBois.WriteContractScenario);
		AssertBinaryCompatible("ContractFieldsOnlyScenario", new ContractFieldsOnlyScenario { FieldValue = 10, IgnoredProperty = 20 }, SourceGeneratorScenariosBois.WriteContractFieldsOnlyScenario);
		AssertBinaryCompatible("ContractPropertiesOnlyScenario", new ContractPropertiesOnlyScenario { IgnoredField = 30, PropertyValue = 40 }, SourceGeneratorScenariosBois.WriteContractPropertiesOnlyScenario);
		AssertBinaryCompatible("EmptyScenario", new EmptyScenario(), SourceGeneratorScenariosBois.WriteEmptyScenario);
		AssertBinaryCompatible("ScenarioStruct", new ScenarioStruct { X = 42, Y = 43 }, SourceGeneratorScenariosBois.WriteScenarioStruct);
		AssertBinaryCompatible("List<string>", new List<string> { "a", "b" }, SourceGeneratorScenariosBois.WriteStringList);
		AssertBinaryCompatible("Dictionary<string, int>", new Dictionary<string, int> { ["one"] = 1, ["two"] = 2 }, SourceGeneratorScenariosBois.WriteStringIntDictionary);
		AssertBinaryCompatible("int[]", new[] { 1, 2, 3 }, SourceGeneratorScenariosBois.WriteInt32Array);
		AssertBinaryCompatible("byte[] empty", Array.Empty<byte>(), SourceGeneratorScenariosBois.WriteByteArray);
		AssertBinaryCompatible("byte[] length 10", new byte[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 }, SourceGeneratorScenariosBois.WriteByteArray);
		AssertBinaryCompatible("string", "hello", static (model, stream) => SourceGeneratorScenariosBois.WriteString(model, stream, Encoding.UTF8));
		AssertBinaryCompatible("CodeGenSameTypeRuntimeModel", CreateCodeGenSameTypeRuntimeModel(), CodeGenSameTypeRuntimeModelBois.Write);
		AssertBinaryCompatible("DifferentNestedTypesModel", CreateDifferentNestedTypesModel(), DifferentNestedTypesModelBois.Write);
	}

	[Fact]
	public void GeneratedArrayReaderDoesNotAllocateForForgedLargeCount()
	{
		// Forged header: claims 200 million elements (a count which is allocatable, unlike int.MaxValue), followed by a couple of bytes.
		using var forged = new MemoryStream();
		var writer = new StreamBufferWriter(forged);
		Salar.Bois.CodeGen.BoisNumericSerializers.WriteUIntNullableMemberCount(ref writer, 200_000_000);
		forged.WriteByte(1);
		var bytes = forged.ToArray();

		var before = GC.GetAllocatedBytesForCurrentThread();
		foreach (var stream in new Func<Stream>[] { () => new MemoryStream(bytes), () => new NonSeekableStream(bytes) })
		{
			var ex = Record.Exception(() => SourceGeneratorScenariosBois.ReadInt32Array(stream()));
			Assert.NotNull(ex);
			Assert.False(ex is OutOfMemoryException, "The declared length was allocated: " + ex);
		}
		var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

		Assert.True(allocated < 1_000_000, $"Allocated {allocated} bytes for a forged array count.");
	}

	[Fact]
	public void GeneratedArrayReaderReadsValidDataFromNonSeekableStream()
	{
		using var stream = new MemoryStream();
		var expected = Enumerable.Range(0, 1000).ToArray();
		SourceGeneratorScenariosBois.WriteInt32Array(expected, stream);

		Assert.Equal(expected, SourceGeneratorScenariosBois.ReadInt32Array(new NonSeekableStream(stream.ToArray())));
	}

	private sealed class NonSeekableStream(byte[] data) : Stream
	{
		private readonly MemoryStream _inner = new(data);
		public override bool CanRead => true;
		public override bool CanSeek => false;
		public override bool CanWrite => false;
		public override long Length => throw new NotSupportedException();
		public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
		public override void Flush() { }
		public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
		public override void SetLength(long value) => throw new NotSupportedException();
		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
	}

	[Fact]
	public void GeneratedRootByteArrayWriterSupportsNullValues()
	{
		byte[] nullByteArray = null!;
		byte[]? nullableByteArray = null;

		Assert.Null(RoundTrip(nullByteArray, SourceGeneratorScenariosBois.WriteByteArray, SourceGeneratorScenariosBois.ReadByteArray));
		Assert.Null(RoundTrip(nullableByteArray, SourceGeneratorScenariosBois.WriteByteArray, SourceGeneratorScenariosBois.ReadByteArray));
	}

	[Fact]
	public void GeneratedRootObjectWriterSupportsNullValues()
	{
		PrimitiveScenario nullPrimitiveScenario = null!;
		PrimitiveScenario? nullablePrimitiveScenario = null;

		Assert.Null(RoundTrip(nullPrimitiveScenario, SourceGeneratorScenariosBois.WritePrimitiveScenario, SourceGeneratorScenariosBois.ReadPrimitiveScenario));
		Assert.Null(RoundTrip(nullablePrimitiveScenario, SourceGeneratorScenariosBois.WritePrimitiveScenario, SourceGeneratorScenariosBois.ReadPrimitiveScenario));
	}

	internal static IReadOnlyList<MetadataReference> GetMetadataReferences()
	{
		var references = new Dictionary<string, MetadataReference>(StringComparer.OrdinalIgnoreCase);
		var trustedAssemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))?.Split(Path.PathSeparator) ?? [];

		foreach (var path in trustedAssemblies)
			AddReference(references, path);

		AddReference(references, typeof(CodeGen.BoisReaderAttribute).Assembly.Location);
		AddReference(references, typeof(BufferReaderBase).Assembly.Location);
		AddReference(references, typeof(CodeGen.BoisCodeGen).Assembly.Location);

		return references.Values.ToArray();
	}

	private static void AddReference(Dictionary<string, MetadataReference> references, string? path)
	{
		if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
			references.TryAdd(path, MetadataReference.CreateFromFile(path));
	}

	private static void AssertNested(CodeGenNestedRuntimeModel expected, CodeGenNestedRuntimeModel actual)
	{
		Assert.Equal(expected.Id, actual.Id);
		Assert.Equal(expected.Name, actual.Name);
	}

	private static T? RoundTrip<T>(T? init, Action<T?, Stream> write, Func<Stream, T?> read)
	{
		using var stream = new MemoryStream();
		write(init, stream);
		stream.Position = 0;
		return read(stream);
	}

	private static void AssertBinaryCompatible<T>(string scenario, T init, Action<T, Stream> writeCodeGen)
	{
		var codeGenBytes = SerializeWithCodeGen(init, writeCodeGen);
		var serializerBytes = SerializeWithBoisSerializer(init);

		Assert.True(serializerBytes.SequenceEqual(codeGenBytes), GetBinaryDifferenceMessage(scenario, serializerBytes, codeGenBytes));
	}

	private static string GetBinaryDifferenceMessage(string scenario, byte[] expected, byte[] actual)
	{
		var length = Math.Min(expected.Length, actual.Length);
		var index = 0;
		while (index < length && expected[index] == actual[index])
			index++;

		return $"{scenario} differs at byte {index}. ExpectedLength={expected.Length}, ActualLength={actual.Length}, Expected={FormatWindow(expected, index)}, Actual={FormatWindow(actual, index)}";
	}

	private static string FormatWindow(byte[] bytes, int index)
	{
		var start = Math.Max(0, index - 8);
		var count = Math.Min(bytes.Length - start, 17);
		return string.Join(",", bytes.Skip(start).Take(count));
	}

	private static byte[] SerializeWithCodeGen<T>(T init, Action<T, Stream> write)
	{
		using var stream = new MemoryStream();
		write(init, stream);
		return stream.ToArray();
	}

	private static byte[] SerializeWithBoisSerializer<T>(T init)
	{
		using var stream = new MemoryStream();
		new BoisSerializer { Encoding = Encoding.UTF8 }.Serialize(init, stream);
		return stream.ToArray();
	}

	private static string? RoundTripString(string? init)
	{
		using var stream = new MemoryStream();
		SourceGeneratorScenariosBois.WriteString(init, stream, Encoding.UTF8);
		stream.Position = 0;
		return SourceGeneratorScenariosBois.ReadString(stream, Encoding.UTF8);
	}

	internal static PrimitiveScenario CreatePrimitiveScenario(string suffix = "value")
	{
		return new PrimitiveScenario
		{
			Text = "text-" + suffix,
			NullableText = "nullable-" + suffix,
			BoolValue = true,
			NullableBool = false,
			CharValue = 'A',
			NullableChar = 'Z',
			Int16Value = -16,
			NullableInt16 = 16,
			Int32Value = -32,
			NullableInt32 = 32,
			Int64Value = -64,
			NullableInt64 = 64,
			UInt16Value = 16,
			NullableUInt16 = 17,
			UInt32Value = 32,
			NullableUInt32 = 33,
			UInt64Value = 64,
			NullableUInt64 = 65,
			SingleValue = 1.25f,
			NullableSingle = 2.5f,
			DoubleValue = 3.75,
			NullableDouble = 4.125,
			DecimalValue = 5.5m,
			NullableDecimal = 6.75m,
			ByteValue = 7,
			NullableByte = 8,
			SByteValue = -9,
			NullableSByte = 10,
			DateTimeValue = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
			NullableDateTime = new DateTime(2026, 2, 3, 4, 5, 6, DateTimeKind.Utc),
			DateTimeOffsetValue = new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero),
			NullableDateTimeOffset = new DateTimeOffset(2026, 4, 5, 6, 7, 8, TimeSpan.Zero),
			DateOnlyValue = new DateOnly(2026, 5, 6),
			NullableDateOnly = new DateOnly(2026, 6, 7),
			TimeOnlyValue = new TimeOnly(8, 9, 10),
			NullableTimeOnly = new TimeOnly(11, 12, 13),
			TimeSpanValue = TimeSpan.FromSeconds(14),
			NullableTimeSpan = TimeSpan.FromSeconds(15),
			GuidValue = Guid.Parse("89d1f11d-ad46-47da-9747-e240ff17e6ac"),
			NullableGuid = Guid.Parse("1739e49f-56ee-49f1-a9d1-81a899ca0a8e"),
			ColorValue = Color.FromArgb(1, 2, 3),
			NullableColor = Color.FromArgb(4, 5, 6),
			UriValue = new Uri("https://example.com/" + suffix),
			VersionValue = new Version(1, 2, 3, 4),
			Status = ScenarioStatus.Active,
			NullableStatus = ScenarioStatus.Archived,
			Bytes = [1, 2, 3],
			KnownTypeArray = [4, 5, 6],
		};
	}

	private static CompanyModel CreateCompanyModel()
	{
		var company = new CompanyModel
		{
			Id = Guid.Parse("3f67f0a3-6ef2-4649-8e6c-f41d1922b668"),
			Name = "Salar Code",
			Address = "Unit Test Street",
			Phone = "+1-555-0100",
			Founded = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
			Revenue = 123456.789m,
			IsActive = true,
		};
		company.AddEmployee("Alice");
		company.AddEmployee("Bob");
		return company;
	}

	internal static CollectionScenario CreateCollectionScenario()
	{
		var collection = new CollectionScenario
		{
			Names = ["one", "two"],
			Numbers = [1, 2, 3],
			Scores = { ["first"] = 10, ["second"] = 20 },
		};
		collection.Headers.Add("x-one", "1");
		collection.Headers.Add("x-two", "2");
		return collection;
	}

	internal static NestedScenario CreateNestedScenario()
	{
		return new NestedScenario
		{
			Primitive = CreatePrimitiveScenario(),
			NullablePrimitive = CreatePrimitiveScenario("nullable"),
			Location = new ScenarioStruct { X = 7, Y = 9 },
			Empty = new EmptyScenario(),
		};
	}

	internal static ReusedNestedScenario CreateReusedNestedScenario()
	{
		return new ReusedNestedScenario
		{
			First = CreatePrimitiveScenario("first"),
			Second = CreatePrimitiveScenario("second"),
			Optional = CreatePrimitiveScenario("optional"),
		};
	}

	internal static SameTypeCastingScenario CreateSameTypeCastingScenario()
	{
		return new SameTypeCastingScenario
		{
			FirstInt32 = 1,
			SecondInt32 = 2,
			OptionalInt32 = 3,
			FirstText = "first",
			SecondText = "second",
			OptionalText1 = "optional-1",
			OptionalText2 = null,
			FirstStatus = ScenarioStatus.Active,
			SecondStatus = ScenarioStatus.Archived,
			ThirdStatus = ScenarioStatus.Unknown,
			OptionalStatus1 = ScenarioStatus.Active,
			OptionalStatus2 = null,
			OptionalStatus3 = ScenarioStatus.Archived,
			FirstLocation = new ScenarioStruct { X = 10, Y = 11 },
			SecondLocation = new ScenarioStruct { X = 20, Y = 21 },
			FirstPrimitive = CreatePrimitiveScenario("first-primitive"),
			SecondPrimitive = CreatePrimitiveScenario("second-primitive"),
			OptionalPrimitive1 = CreatePrimitiveScenario("optional-primitive-1"),
			OptionalPrimitive2 = null,
			StatusHistory1 = [ScenarioStatus.Unknown, ScenarioStatus.Active],
			StatusHistory2 = [ScenarioStatus.Archived, ScenarioStatus.Active],
			StatusValues1 = { [ScenarioStatus.Active] = CreatePrimitiveScenario("active") },
			StatusValues2 = { [ScenarioStatus.Archived] = CreatePrimitiveScenario("archived") },
		};
	}

	private static CodeGenSameTypeRuntimeModel CreateCodeGenSameTypeRuntimeModel()
	{
		return new CodeGenSameTypeRuntimeModel
		{
			FirstInt32 = 10,
			SecondInt32 = 20,
			OptionalInt32 = 30,
			FirstText = "first",
			SecondText = "second",
			OptionalText1 = "optional-1",
			OptionalText2 = null,
			FirstStatus = CodeGenRuntimeStatus.Active,
			SecondStatus = CodeGenRuntimeStatus.Archived,
			ThirdStatus = CodeGenRuntimeStatus.Unknown,
			OptionalStatus1 = CodeGenRuntimeStatus.Active,
			OptionalStatus2 = null,
			OptionalStatus3 = CodeGenRuntimeStatus.Archived,
			FirstNested = new CodeGenNestedRuntimeModel { Id = 1, Name = "one" },
			SecondNested = new CodeGenNestedRuntimeModel { Id = 2, Name = "two" },
			StatusHistory1 = [CodeGenRuntimeStatus.Unknown, CodeGenRuntimeStatus.Active],
			StatusHistory2 = [CodeGenRuntimeStatus.Archived, CodeGenRuntimeStatus.Active],
			StatusValues1 = { [CodeGenRuntimeStatus.Active] = new CodeGenNestedRuntimeModel { Id = 3, Name = "three" } },
			StatusValues2 = { [CodeGenRuntimeStatus.Archived] = new CodeGenNestedRuntimeModel { Id = 4, Name = "four" } },
		};
	}

	private static DifferentNestedTypesModel CreateDifferentNestedTypesModel()
	{
		return new DifferentNestedTypesModel
		{
			First = new DifferentNestedTypeA { Value = 42 },
			Second = new DifferentNestedTypeB { Text = "hello" },
		};
	}

	private static void AssertCompanySupportedMembers(CompanyModel expected, CompanyModel? actual)
	{
		Assert.NotNull(actual);
		Assert.Equal(expected.Id, actual.Id);
		Assert.Equal(expected.Name, actual.Name);
		Assert.Equal(expected.Address, actual.Address);
		Assert.Equal(expected.Phone, actual.Phone);
		Assert.Equal(expected.Founded, actual.Founded);
		Assert.Equal(expected.Revenue, actual.Revenue);
		Assert.Equal(expected.IsActive, actual.IsActive);
	}

	private static void AssertPrimitiveScenario(PrimitiveScenario? expected, PrimitiveScenario? actual)
	{
		Assert.NotNull(expected);
		Assert.NotNull(actual);
		Assert.Equal(expected.Text, actual.Text);
		Assert.Equal(expected.NullableText, actual.NullableText);
		Assert.Equal(expected.BoolValue, actual.BoolValue);
		Assert.Equal(expected.NullableBool, actual.NullableBool);
		Assert.Equal(expected.CharValue, actual.CharValue);
		Assert.Equal(expected.NullableChar, actual.NullableChar);
		Assert.Equal(expected.Int16Value, actual.Int16Value);
		Assert.Equal(expected.NullableInt16, actual.NullableInt16);
		Assert.Equal(expected.Int32Value, actual.Int32Value);
		Assert.Equal(expected.NullableInt32, actual.NullableInt32);
		Assert.Equal(expected.Int64Value, actual.Int64Value);
		Assert.Equal(expected.NullableInt64, actual.NullableInt64);
		Assert.Equal(expected.UInt16Value, actual.UInt16Value);
		Assert.Equal(expected.NullableUInt16, actual.NullableUInt16);
		Assert.Equal(expected.UInt32Value, actual.UInt32Value);
		Assert.Equal(expected.NullableUInt32, actual.NullableUInt32);
		Assert.Equal(expected.UInt64Value, actual.UInt64Value);
		Assert.Equal(expected.NullableUInt64, actual.NullableUInt64);
		Assert.Equal(expected.SingleValue, actual.SingleValue);
		Assert.Equal(expected.NullableSingle, actual.NullableSingle);
		Assert.Equal(expected.DoubleValue, actual.DoubleValue);
		Assert.Equal(expected.NullableDouble, actual.NullableDouble);
		Assert.Equal(expected.DecimalValue, actual.DecimalValue);
		Assert.Equal(expected.NullableDecimal, actual.NullableDecimal);
		Assert.Equal(expected.ByteValue, actual.ByteValue);
		Assert.Equal(expected.NullableByte, actual.NullableByte);
		Assert.Equal(expected.SByteValue, actual.SByteValue);
		Assert.Equal(expected.NullableSByte, actual.NullableSByte);
		Assert.Equal(expected.DateTimeValue, actual.DateTimeValue);
		Assert.Equal(expected.NullableDateTime, actual.NullableDateTime);
		Assert.Equal(expected.DateTimeOffsetValue, actual.DateTimeOffsetValue);
		Assert.Equal(expected.NullableDateTimeOffset, actual.NullableDateTimeOffset);
		Assert.Equal(expected.DateOnlyValue, actual.DateOnlyValue);
		Assert.Equal(expected.NullableDateOnly, actual.NullableDateOnly);
		Assert.Equal(expected.TimeOnlyValue, actual.TimeOnlyValue);
		Assert.Equal(expected.NullableTimeOnly, actual.NullableTimeOnly);
		Assert.Equal(expected.TimeSpanValue, actual.TimeSpanValue);
		Assert.Equal(expected.NullableTimeSpan, actual.NullableTimeSpan);
		Assert.Equal(expected.GuidValue, actual.GuidValue);
		Assert.Equal(expected.NullableGuid, actual.NullableGuid);
		Assert.Equal(expected.ColorValue, actual.ColorValue);
		Assert.Equal(expected.NullableColor, actual.NullableColor);
		Assert.Equal(expected.UriValue, actual.UriValue);
		Assert.Equal(expected.VersionValue, actual.VersionValue);
		Assert.Equal(expected.Status, actual.Status);
		Assert.Equal(expected.NullableStatus, actual.NullableStatus);
		Assert.Equal(expected.Bytes, actual.Bytes);
		Assert.Equal(expected.KnownTypeArray, actual.KnownTypeArray);
	}

	private static void AssertCollectionScenario(CollectionScenario expected, CollectionScenario? actual)
	{
		Assert.NotNull(actual);
		Assert.Equal(expected.Names, actual.Names);
		Assert.Equal(expected.Numbers.OrderBy(static x => x), actual.Numbers.OrderBy(static x => x));
		Assert.Equal(expected.Scores, actual.Scores);
		Assert.Equal(expected.Headers.AllKeys, actual.Headers.AllKeys);
		foreach (var key in expected.Headers.AllKeys)
			Assert.Equal(expected.Headers[key], actual.Headers[key]);
	}

	private static void AssertNestedScenario(NestedScenario expected, NestedScenario? actual)
	{
		Assert.NotNull(actual);
		AssertPrimitiveScenario(expected.Primitive, actual.Primitive);
		AssertPrimitiveScenario(expected.NullablePrimitive, actual.NullablePrimitive);
		Assert.Equal(expected.Location, actual.Location);
		Assert.NotNull(actual.Empty);
	}

	private static void AssertSameTypeCastingScenario(SameTypeCastingScenario expected, SameTypeCastingScenario? actual)
	{
		Assert.NotNull(actual);
		Assert.Equal(expected.FirstInt32, actual.FirstInt32);
		Assert.Equal(expected.SecondInt32, actual.SecondInt32);
		Assert.Equal(expected.OptionalInt32, actual.OptionalInt32);
		Assert.Equal(expected.FirstText, actual.FirstText);
		Assert.Equal(expected.SecondText, actual.SecondText);
		Assert.Equal(expected.OptionalText1, actual.OptionalText1);
		Assert.Equal(expected.OptionalText2, actual.OptionalText2);
		Assert.Equal(expected.FirstStatus, actual.FirstStatus);
		Assert.Equal(expected.SecondStatus, actual.SecondStatus);
		Assert.Equal(expected.ThirdStatus, actual.ThirdStatus);
		Assert.Equal(expected.OptionalStatus1, actual.OptionalStatus1);
		Assert.Equal(expected.OptionalStatus2, actual.OptionalStatus2);
		Assert.Equal(expected.OptionalStatus3, actual.OptionalStatus3);
		Assert.Equal(expected.FirstLocation, actual.FirstLocation);
		Assert.Equal(expected.SecondLocation, actual.SecondLocation);
		AssertPrimitiveScenario(expected.FirstPrimitive, actual.FirstPrimitive);
		AssertPrimitiveScenario(expected.SecondPrimitive, actual.SecondPrimitive);
		AssertPrimitiveScenario(expected.OptionalPrimitive1, actual.OptionalPrimitive1);
		Assert.Null(actual.OptionalPrimitive2);
		Assert.Equal(expected.StatusHistory1, actual.StatusHistory1);
		Assert.Equal(expected.StatusHistory2, actual.StatusHistory2);
		AssertPrimitiveScenario(expected.StatusValues1[ScenarioStatus.Active], actual.StatusValues1[ScenarioStatus.Active]);
		AssertPrimitiveScenario(expected.StatusValues2[ScenarioStatus.Archived], actual.StatusValues2[ScenarioStatus.Archived]);
	}
}

public enum CodeGenRuntimeStatus
{
	Unknown,
	Active,
	Archived,
}

public sealed class CodeGenNestedRuntimeModel
{
	public int Id { get; set; }
	public string Name { get; set; } = string.Empty;
}

public sealed class CodeGenSameTypeRuntimeModel
{
	public int FirstInt32 { get; set; }
	public int SecondInt32 { get; set; }
	public int? OptionalInt32 { get; set; }
	public string FirstText { get; set; } = string.Empty;
	public string SecondText { get; set; } = string.Empty;
	public string? OptionalText1 { get; set; }
	public string? OptionalText2 { get; set; }
	public CodeGenRuntimeStatus FirstStatus { get; set; }
	public CodeGenRuntimeStatus SecondStatus { get; set; }
	public CodeGenRuntimeStatus ThirdStatus { get; set; }
	public CodeGenRuntimeStatus? OptionalStatus1 { get; set; }
	public CodeGenRuntimeStatus? OptionalStatus2 { get; set; }
	public CodeGenRuntimeStatus? OptionalStatus3 { get; set; }
	public CodeGenNestedRuntimeModel FirstNested { get; set; } = new();
	public CodeGenNestedRuntimeModel SecondNested { get; set; } = new();
	public List<CodeGenRuntimeStatus> StatusHistory1 { get; set; } = [];
	public List<CodeGenRuntimeStatus> StatusHistory2 { get; set; } = [];
	public Dictionary<CodeGenRuntimeStatus, CodeGenNestedRuntimeModel> StatusValues1 { get; set; } = [];
	public Dictionary<CodeGenRuntimeStatus, CodeGenNestedRuntimeModel> StatusValues2 { get; set; } = [];
}


public static partial class CodeGenSameTypeRuntimeModelBois
{
	[CodeGen.BoisReader]
	public static partial CodeGenSameTypeRuntimeModel? Read(Stream source);

	[CodeGen.BoisWriter]
	public static partial void Write(CodeGenSameTypeRuntimeModel? model, Stream output);
}

public sealed class DifferentNestedTypeA
{
	public int Value { get; set; }
}

public sealed class DifferentNestedTypeB
{
	public string Text { get; set; } = string.Empty;
}

public sealed class DifferentNestedTypesModel
{
	public DifferentNestedTypeA First { get; set; } = new();
	public DifferentNestedTypeB Second { get; set; } = new();
}

public static partial class DifferentNestedTypesModelBois
{
	[CodeGen.BoisReader]
	public static partial DifferentNestedTypesModel? Read(Stream source);

	[CodeGen.BoisWriter]
	public static partial void Write(DifferentNestedTypesModel? model, Stream output);
}
