using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using System.Collections.Immutable;
using System.Text;
using Salar.Bois.Types;

namespace Salar.Bois.Generator;

[Generator]
public sealed class BoisSourceGenerator : ISourceGenerator
{
    private const string ReaderAttributeName = "Salar.Bois.CodeGen.BoisReaderAttribute";
    private const string WriterAttributeName = "Salar.Bois.CodeGen.BoisWriterAttribute";

    private static readonly DiagnosticDescriptor InvalidMethodSignature = new(
        "BOISGEN001",
        "Invalid BOIS generator method signature",
        "{0}",
        "Salar.Bois.Generator",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor UnsupportedType = new(
        "BOISGEN002",
        "Unsupported BOIS generator type",
        "{0}",
        "Salar.Bois.Generator",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor InvalidVersionedContract = new(
        "BOISGEN003",
        "Invalid BOIS versioned contract",
        "{0}",
        "Salar.Bois.Generator",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor UnreachableMember = new(
        "BOISGEN004",
        "BOIS generator can't reach a member",
        "{0}",
        "Salar.Bois.Generator",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public void Initialize(GeneratorInitializationContext context)
    {
        context.RegisterForSyntaxNotifications(static () => new SyntaxReceiver());
    }

    public void Execute(GeneratorExecutionContext context)
    {
        if (context.SyntaxReceiver is not SyntaxReceiver receiver || receiver.Candidates.Count == 0)
            return;

        var readerAttribute = context.Compilation.GetTypeByMetadataName(ReaderAttributeName);
        var writerAttribute = context.Compilation.GetTypeByMetadataName(WriterAttributeName);
        if (readerAttribute is null || writerAttribute is null)
            return;

        var groups = new Dictionary<(INamedTypeSymbol ContainingType, string FileName), List<GenerationMethod>>(new GroupComparer());

        foreach (var candidate in receiver.Candidates)
        {
            var semanticModel = context.Compilation.GetSemanticModel(candidate.SyntaxTree);
            if (semanticModel.GetDeclaredSymbol(candidate, context.CancellationToken) is not IMethodSymbol method)
                continue;

            var operation = GetOperation(method, readerAttribute, writerAttribute);
            if (operation is null)
                continue;

            if (!TryCreateGenerationMethod(method, operation.Value, context, out var generationMethod))
                continue;

            var key = (generationMethod.ContainingType, GetFileName(generationMethod.ContainingType, generationMethod.RootType));
            if (!groups.TryGetValue(key, out var methods))
            {
                methods = [];
                groups.Add(key, methods);
            }
            methods.Add(generationMethod);
        }

        // versioned contract errors are reported once per type, however many methods use it
        var checkedVersionedTypes = new HashSet<string>(StringComparer.Ordinal);
        // and so are members the generated code can't reach
        var reportedMembers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var group in groups)
        {
            var source = EmitContainingType(context.Compilation, group.Key.ContainingType, group.Key.FileName, group.Value.ToImmutableArray(), context.ReportDiagnostic, checkedVersionedTypes, reportedMembers);
            if (!string.IsNullOrWhiteSpace(source))
                context.AddSource(group.Key.FileName + "-generated.cs", SourceText.From(source, Encoding.UTF8));
        }
    }

    private static OperationKind? GetOperation(IMethodSymbol method, INamedTypeSymbol readerAttribute, INamedTypeSymbol writerAttribute)
    {
        foreach (var attribute in method.GetAttributes())
        {
            if (SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, readerAttribute))
                return OperationKind.Reader;
            if (SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, writerAttribute))
                return OperationKind.Writer;
        }
        return null;
    }

    private static bool TryCreateGenerationMethod(IMethodSymbol method, OperationKind operation, GeneratorExecutionContext context, out GenerationMethod generationMethod)
    {
        generationMethod = default!;

        if (method.ContainingType is not INamedTypeSymbol containingType || !containingType.IsStatic || !IsPartial(containingType))
        {
            context.ReportDiagnostic(Diagnostic.Create(InvalidMethodSignature, method.Locations.FirstOrDefault(), $"Method '{method.Name}' must be declared inside a static partial class."));
            return false;
        }

        if (!method.IsStatic || !method.DeclaringSyntaxReferences.Any(static x => x.GetSyntax() is MethodDeclarationSyntax m && m.Modifiers.Any(SyntaxKind.PartialKeyword)))
        {
            context.ReportDiagnostic(Diagnostic.Create(InvalidMethodSignature, method.Locations.FirstOrDefault(), $"Method '{method.Name}' must be declared as a static partial method."));
            return false;
        }

        if (operation == OperationKind.Reader)
        {
            if (!TryCreateReaderGenerationMethod(method, containingType, out generationMethod))
            {
                context.ReportDiagnostic(Diagnostic.Create(InvalidMethodSignature, method.Locations.FirstOrDefault(), $"Reader method '{method.Name}' must have one of the supported signatures: {GetSupportedReaderSignatures()}."));
                return false;
            }

            return true;
        }

        if (!TryCreateWriterGenerationMethod(method, containingType, out generationMethod))
        {
            context.ReportDiagnostic(Diagnostic.Create(InvalidMethodSignature, method.Locations.FirstOrDefault(), $"Writer method '{method.Name}' must have one of the supported signatures: {GetSupportedWriterSignatures()}."));
            return false;
        }

        return true;
    }

    private static string EmitContainingType(Compilation compilation, INamedTypeSymbol containingType, string fileName, ImmutableArray<GenerationMethod> methods, Action<Diagnostic> report, HashSet<string> checkedVersionedTypes, HashSet<string> reportedMembers)
    {
        var emitter = new ContainingTypeEmitter(compilation, containingType, fileName, report, checkedVersionedTypes, reportedMembers);
        return emitter.Emit(methods);
    }

    private static bool IsPartial(INamedTypeSymbol type)
        => type.DeclaringSyntaxReferences.Any(static x => x.GetSyntax() is TypeDeclarationSyntax t && t.Modifiers.Any(SyntaxKind.PartialKeyword));

    /// <summary>A member with its containing type, so members of different types with the same name get different keys.</summary>
    private static readonly SymbolDisplayFormat MemberKeyFormat =
        SymbolDisplayFormat.FullyQualifiedFormat.AddMemberOptions(SymbolDisplayMemberOptions.IncludeContainingType);

    private static bool IsStream(ITypeSymbol type)
        => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == "global::System.IO.Stream";

    private static bool IsBufferReader(ITypeSymbol type)
        => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == "global::Salar.BinaryBuffers.BufferReaderBase";

    private static bool IsBinarySpanBufferReader(ITypeSymbol type)
        => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == "global::Salar.BinaryBuffers.BinarySpanBufferReader";

    private static bool IsBufferWriter(ITypeSymbol type)
        => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == "global::Salar.BinaryBuffers.BufferWriterBase";

    private static bool IsBinarySpanBufferWriter(ITypeSymbol type)
        => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == "global::Salar.BinaryBuffers.BinarySpanBufferWriter";

    private static bool IsEncoding(ITypeSymbol type)
        => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == "global::System.Text.Encoding";

    private static bool IsByteArray(ITypeSymbol type)
        => type is IArrayTypeSymbol arrayType && arrayType.ElementType.SpecialType == SpecialType.System_Byte;

    private static bool IsByteArraySegment(ITypeSymbol type)
        => type is INamedTypeSymbol namedType &&
           namedType.ConstructedFrom.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == "global::System.ArraySegment<T>" &&
           namedType.TypeArguments.Length == 1 &&
           namedType.TypeArguments[0].SpecialType == SpecialType.System_Byte;

    private static bool IsReadOnlyByteSpan(ITypeSymbol type)
        => type is INamedTypeSymbol namedType &&
           namedType.ConstructedFrom.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == "global::System.ReadOnlySpan<T>" &&
           namedType.TypeArguments.Length == 1 &&
           namedType.TypeArguments[0].SpecialType == SpecialType.System_Byte;

    private static bool IsByteSpan(ITypeSymbol type)
        => type is INamedTypeSymbol namedType &&
           namedType.ConstructedFrom.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == "global::System.Span<T>" &&
           namedType.TypeArguments.Length == 1 &&
           namedType.TypeArguments[0].SpecialType == SpecialType.System_Byte;

    private static bool IsInt32(ITypeSymbol type)
        => type.SpecialType == SpecialType.System_Int32;

    private static bool TryCreateReaderGenerationMethod(IMethodSymbol method, INamedTypeSymbol containingType, out GenerationMethod generationMethod)
    {
        generationMethod = default!;

        if (method.ReturnsVoid)
            return false;

        var parameters = method.Parameters;
        var encodingParameterIndex = TryGetTrailingEncodingParameterIndex(parameters);
        var parameterCount = encodingParameterIndex is null ? parameters.Length : parameters.Length - 1;

        ReaderSignature? signature = null;

        if (parameterCount == 1)
        {
            if (IsStream(parameters[0].Type))
            {
                signature = new ReaderSignature(ReaderInputKind.Stream, 0, -1, -1, encodingParameterIndex);
            }
            else if (IsBufferReader(parameters[0].Type) || IsBinarySpanBufferReader(parameters[0].Type))
            {
                signature = new ReaderSignature(ReaderInputKind.BufferReader, 0, -1, -1, encodingParameterIndex);
            }
            else if (IsByteArray(parameters[0].Type))
            {
                signature = new ReaderSignature(ReaderInputKind.ByteArray, 0, -1, -1, encodingParameterIndex);
            }
            else if (IsByteArraySegment(parameters[0].Type))
            {
                signature = new ReaderSignature(ReaderInputKind.ByteArraySegment, 0, -1, -1, encodingParameterIndex);
            }
            else if (IsReadOnlyByteSpan(parameters[0].Type))
            {
                signature = new ReaderSignature(ReaderInputKind.ReadOnlyByteSpan, 0, -1, -1, encodingParameterIndex);
            }
            else if (IsByteSpan(parameters[0].Type))
            {
                signature = new ReaderSignature(ReaderInputKind.ByteSpan, 0, -1, -1, encodingParameterIndex);
            }
        }
        else if (parameterCount == 3 &&
                 IsByteArray(parameters[0].Type) &&
                 IsInt32(parameters[1].Type) &&
                 IsInt32(parameters[2].Type))
        {
            signature = new ReaderSignature(ReaderInputKind.ByteArray, 0, 1, 2, encodingParameterIndex);
        }

        if (signature is null)
            return false;

        generationMethod = new GenerationMethod(method, containingType, OperationKind.Reader, method.ReturnType, signature);
        return true;
    }

    private static bool TryCreateWriterGenerationMethod(IMethodSymbol method, INamedTypeSymbol containingType, out GenerationMethod generationMethod)
    {
        generationMethod = default!;

        if (!method.ReturnsVoid)
            return false;

        var parameters = method.Parameters;
        var encodingParameterIndex = TryGetTrailingEncodingParameterIndex(parameters);
        var parameterCount = encodingParameterIndex is null ? parameters.Length : parameters.Length - 1;

        WriterSignature? signature = null;

        if (parameterCount == 2)
        {
            if (IsStream(parameters[0].Type) || IsBufferWriter(parameters[0].Type) || IsBinarySpanBufferWriter(parameters[0].Type) || IsByteSpan(parameters[0].Type))
            {
                signature = new WriterSignature(
                    IsStream(parameters[0].Type) ? WriterOutputKind.Stream : (IsBufferWriter(parameters[0].Type) || IsBinarySpanBufferWriter(parameters[0].Type)) ? WriterOutputKind.BufferWriter : WriterOutputKind.ByteSpan,
                    1,
                    0,
                    -1,
                    -1,
                    encodingParameterIndex);
            }
            else if (IsStream(parameters[1].Type) || IsBufferWriter(parameters[1].Type) || IsBinarySpanBufferWriter(parameters[1].Type) || IsByteSpan(parameters[1].Type))
            {
                signature = new WriterSignature(
                    IsStream(parameters[1].Type) ? WriterOutputKind.Stream : (IsBufferWriter(parameters[1].Type) || IsBinarySpanBufferWriter(parameters[1].Type)) ? WriterOutputKind.BufferWriter : WriterOutputKind.ByteSpan,
                    0,
                    1,
                    -1,
                    -1,
                    encodingParameterIndex);
            }
        }
        else if (parameterCount == 4)
        {
            if (IsByteArray(parameters[0].Type) &&
                IsInt32(parameters[1].Type) &&
                IsInt32(parameters[2].Type))
            {
                signature = new WriterSignature(WriterOutputKind.ByteArray, 3, 0, 1, 2, encodingParameterIndex);
            }
            else if (IsByteArray(parameters[1].Type) &&
                     IsInt32(parameters[2].Type) &&
                     IsInt32(parameters[3].Type))
            {
                signature = new WriterSignature(WriterOutputKind.ByteArray, 0, 1, 2, 3, encodingParameterIndex);
            }
        }

        if (signature is null)
            return false;

        generationMethod = new GenerationMethod(method, containingType, OperationKind.Writer, parameters[signature.ModelParameterIndex].Type, signature);
        return true;
    }

    private static int? TryGetTrailingEncodingParameterIndex(ImmutableArray<IParameterSymbol> parameters)
    {
        if (parameters.Length == 0)
            return null;

        var lastIndex = parameters.Length - 1;
        return IsEncoding(parameters[lastIndex].Type) ? lastIndex : null;
    }

    private static string GetSupportedReaderSignatures()
        => string.Join(
            ", ",
            [
                "'static partial T Method(System.IO.Stream source)'",
                "'static partial T Method(System.IO.Stream source, System.Text.Encoding encoding)'",
                "'static partial T Method(Salar.BinaryBuffers.BufferReaderBase reader)'",
                "'static partial T Method(Salar.BinaryBuffers.BufferReaderBase reader, System.Text.Encoding encoding)'",
                "'static partial T Method(ref Salar.BinaryBuffers.BinarySpanBufferReader reader)'",
                "'static partial T Method(ref Salar.BinaryBuffers.BinarySpanBufferReader reader, System.Text.Encoding encoding)'",
                "'static partial T Method(byte[] buffer)'",
                "'static partial T Method(byte[] buffer, System.Text.Encoding encoding)'",
                "'static partial T Method(System.ArraySegment<byte> bytes)'",
                "'static partial T Method(System.ArraySegment<byte> bytes, System.Text.Encoding encoding)'",
                "'static partial T Method(in System.ArraySegment<byte> bytes)'",
                "'static partial T Method(in System.ArraySegment<byte> bytes, System.Text.Encoding encoding)'",
                "'static partial T Method(System.ReadOnlySpan<byte> source)'",
                "'static partial T Method(System.ReadOnlySpan<byte> source, System.Text.Encoding encoding)'",
                "'static partial T Method(System.Span<byte> source)'",
                "'static partial T Method(System.Span<byte> source, System.Text.Encoding encoding)'",
                "'static partial T Method(byte[] buffer, int position, int length)'",
                "or 'static partial T Method(byte[] buffer, int position, int length, System.Text.Encoding encoding)'"
            ]);

    private static string GetSupportedWriterSignatures()
        => string.Join(
            ", ",
            [
                "'static partial void Method(T model, System.IO.Stream output)'",
                "'static partial void Method(System.IO.Stream output, T model)'",
                "'static partial void Method(T model, Salar.BinaryBuffers.BufferWriterBase writer)'",
                "'static partial void Method(Salar.BinaryBuffers.BufferWriterBase writer, T model)'",
                "'static partial void Method(T model, ref Salar.BinaryBuffers.BinarySpanBufferWriter writer)'",
                "'static partial void Method(ref Salar.BinaryBuffers.BinarySpanBufferWriter writer, T model)'",
                "'static partial void Method(T model, System.Span<byte> output)'",
                "'static partial void Method(System.Span<byte> output, T model)'",
                "'static partial void Method(T model, byte[] output, int position, int length)'",
                "'static partial void Method(byte[] output, int position, int length, T model)'",
                "and those same signatures with an optional trailing System.Text.Encoding parameter"
            ]);

    private static string GetFileName(INamedTypeSymbol containingType, ITypeSymbol type)
    {
        var typeName = type switch
        {
            IArrayTypeSymbol arrayType => arrayType.ElementType.Name + "Array",
            INamedTypeSymbol namedType => namedType.Name,
            _ => "BoisGenerated"
        };

        var containingName = containingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
            .Replace("global::", string.Empty)
            .Replace('.', '_')
            .Replace('+', '_');

        var fileNameBuilder = new StringBuilder(containingName.Length);
        foreach (var ch in containingName)
            fileNameBuilder.Append(char.IsLetterOrDigit(ch) || ch == '_' ? ch : '_');

        return fileNameBuilder + "_" + typeName;
    }

    private sealed class SyntaxReceiver : ISyntaxReceiver
    {
        public List<MethodDeclarationSyntax> Candidates { get; } = [];

        public void OnVisitSyntaxNode(SyntaxNode syntaxNode)
        {
            if (syntaxNode is MethodDeclarationSyntax method &&
                method.Modifiers.Any(SyntaxKind.PartialKeyword) &&
                HasBoisAttribute(method))
            {
                Candidates.Add(method);
            }
        }

        private static bool HasBoisAttribute(MethodDeclarationSyntax method)
            => method.AttributeLists
                .SelectMany(static list => list.Attributes)
                .Any(static attribute => IsBoisAttributeName(GetAttributeName(attribute.Name)));

        private static bool IsBoisAttributeName(string attributeName)
            => attributeName is "BoisReader" or "BoisReaderAttribute" or "BoisWriter" or "BoisWriterAttribute";

        private static string GetAttributeName(NameSyntax name)
            => name switch
            {
                IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
                QualifiedNameSyntax qualified => GetAttributeName(qualified.Right),
                AliasQualifiedNameSyntax aliasQualified => aliasQualified.Name.Identifier.ValueText,
                _ => name.ToString()
            };
    }

    private sealed class ContainingTypeEmitter
    {
        private static readonly SymbolDisplayFormat QualifiedTypeFormat = new(
            globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Included,
            typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
            genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
            miscellaneousOptions: SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

        private readonly Compilation _compilation;
        private readonly INamedTypeSymbol _containingType;
        private readonly Action<Diagnostic> _report;
        private readonly INamedTypeSymbol? _nullableType;
        private readonly INamedTypeSymbol? _collectionType;
        private readonly INamedTypeSymbol? _dictionaryType;
        private readonly INamedTypeSymbol? _nameValueCollectionType;
        private readonly ITypeSymbol? _guidType;
        private readonly ITypeSymbol? _colorType;
        private readonly ITypeSymbol? _uriType;
        private readonly ITypeSymbol? _versionType;
        private readonly ITypeSymbol? _dateTimeOffsetType;
        private readonly ITypeSymbol? _timeSpanType;
        private readonly ITypeSymbol? _dateOnlyType;
        private readonly ITypeSymbol? _timeOnlyType;
        private readonly ITypeSymbol? _dbNullType;
        private readonly ITypeSymbol? _dataTableType;
        private readonly ITypeSymbol? _dataSetType;
        private readonly HashSet<string> _checkedVersionedTypes;
        private readonly HashSet<string> _reportedMembers;
        private readonly string _accessorClassName;
        private readonly bool _hasUnsafeAccessor;
        private readonly bool _hasGenericUnsafeAccessor;

        /// <summary>The accessors of members the generated code can't reach directly, by key: the name to call.</summary>
        private readonly Dictionary<string, string> _accessorNames = new(StringComparer.Ordinal);
        private readonly List<string> _accessorLines = [];

        /// <summary>
        /// Errors of types that break a versioned rule. Each rule is already reported as BOISGEN003, so a method that
        /// fails only because of one reports nothing more.
        /// </summary>
        private readonly HashSet<string> _versionedErrors = new(StringComparer.Ordinal);

        /// <summary>Accessors of members of generic types, one class per generic type definition.</summary>
        private readonly Dictionary<string, GenericAccessorClass> _genericAccessorClasses = new(StringComparer.Ordinal);

        public ContainingTypeEmitter(Compilation compilation, INamedTypeSymbol containingType, string fileName, Action<Diagnostic> report, HashSet<string> checkedVersionedTypes, HashSet<string> reportedMembers)
        {
            _compilation = compilation;
            _containingType = containingType;
            _report = report;
            _checkedVersionedTypes = checkedVersionedTypes;
            _reportedMembers = reportedMembers;
            // each generated file is a part of the containing type, so its accessors get their own class
            _accessorClassName = "BoisAccessors_" + fileName;
            _hasUnsafeAccessor = compilation.GetTypeByMetadataName("System.Runtime.CompilerServices.UnsafeAccessorAttribute") is not null;
            // .NET 8 has no UnsafeAccessor support for members of generic types, .NET 9 added it
            _hasGenericUnsafeAccessor = _hasUnsafeAccessor &&
                                        compilation.GetSpecialType(SpecialType.System_Object).ContainingAssembly.Identity.Version.Major >= 9;
            _nullableType = compilation.GetTypeByMetadataName("System.Nullable`1");
            _collectionType = compilation.GetTypeByMetadataName("System.Collections.Generic.ICollection`1");
            _dictionaryType = compilation.GetTypeByMetadataName("System.Collections.Generic.IDictionary`2");
            _nameValueCollectionType = compilation.GetTypeByMetadataName("System.Collections.Specialized.NameValueCollection");
            _guidType = compilation.GetTypeByMetadataName("System.Guid");
            _colorType = compilation.GetTypeByMetadataName("System.Drawing.Color");
            _uriType = compilation.GetTypeByMetadataName("System.Uri");
            _versionType = compilation.GetTypeByMetadataName("System.Version");
            _dateTimeOffsetType = compilation.GetTypeByMetadataName("System.DateTimeOffset");
            _timeSpanType = compilation.GetTypeByMetadataName("System.TimeSpan");
            _dateOnlyType = compilation.GetTypeByMetadataName("System.DateOnly");
            _timeOnlyType = compilation.GetTypeByMetadataName("System.TimeOnly");
            _dbNullType = compilation.GetTypeByMetadataName("System.DBNull");
            _dataTableType = compilation.GetTypeByMetadataName("System.Data.DataTable");
            _dataSetType = compilation.GetTypeByMetadataName("System.Data.DataSet");
        }

        public string Emit(ImmutableArray<GenerationMethod> methods)
        {
            var builder = new CodeBuilder();
            builder.Line("// <auto-generated />");
            builder.Line("#nullable enable");
            builder.Line("using global::System;");
            builder.Line("using global::System.Runtime.CompilerServices;");
            builder.Line("using global::Salar.BinaryBuffers;");
            builder.Line("using global::Salar.Bois.CodeGen;");
            builder.Line("using global::Salar.BinaryBuffers.Compatibility;");
            builder.Line();

            if (!_containingType.ContainingNamespace.IsGlobalNamespace)
            {
                builder.Line($"namespace {_containingType.ContainingNamespace.ToDisplayString()};");
                builder.Line();
            }

            var containingTypes = GetContainingTypes();
            foreach (var containingType in containingTypes)
            {
                builder.Line($"{GetContainingTypeDeclaration(containingType)} ");
                builder.Line("{");
                builder.Indent();
            }

            foreach (var method in methods.OrderBy(static x => x.Method.Name, StringComparer.Ordinal))
            {
                EmitMethod(builder, method);
                builder.Line();
            }

            EmitAccessors(builder);

            for (var i = 0; i < containingTypes.Length; i++)
            {
                builder.Unindent();
                builder.Line("}");
            }

            var source = builder.ToString();
            if (UsesNullableStructKeys)
            {
                // the user's own type has a nullable struct dictionary key, which the nullable context warns about
                const string nullableLine = "#nullable enable";
                var index = source.IndexOf(nullableLine, StringComparison.Ordinal) + nullableLine.Length;
                source = source.Insert(index, "\n#pragma warning disable CS8714 // a Dictionary key of a nullable struct type");
            }
            return source;
        }

        /// <summary>The generated code has a dictionary whose keys are a nullable struct.</summary>
        public bool UsesNullableStructKeys { get; set; }

        private void EmitMethod(CodeBuilder builder, GenerationMethod method)
        {
            var emitter = new MethodEmitter(this, method);
            emitter.Emit(builder);
        }

        private ImmutableArray<INamedTypeSymbol> GetContainingTypes()
        {
            var builder = ImmutableArray.CreateBuilder<INamedTypeSymbol>();
            for (var current = _containingType; current is not null; current = current.ContainingType)
                builder.Add(current);
            builder.Reverse();
            return builder.ToImmutable();
        }

        private static string GetContainingTypeDeclaration(INamedTypeSymbol containingType)
        {
            var access = containingType.DeclaredAccessibility switch
            {
                Accessibility.Public => "public ",
                Accessibility.Private => "private ",
                Accessibility.Protected => "protected ",
                Accessibility.ProtectedOrInternal => "protected internal ",
                Accessibility.ProtectedAndInternal => "private protected ",
                _ => "internal "
            };
            var staticModifier = containingType.IsStatic ? "static " : string.Empty;
            var kind = containingType.TypeKind switch
            {
                TypeKind.Struct when containingType.IsRecord => "record struct",
                TypeKind.Struct => "struct",
                TypeKind.Class when containingType.IsRecord => "record",
                _ => "class"
            };
            var typeParameters = containingType.TypeParameters.Length == 0
                ? string.Empty
                : $"<{string.Join(", ", containingType.TypeParameters.Select(static x => x.Name))}>";
            return $"{access}{staticModifier}partial {kind} {containingType.Name}{typeParameters}";
        }

        private sealed class MethodEmitter
        {
            private readonly ContainingTypeEmitter _owner;
            private readonly GenerationMethod _method;
            private readonly Dictionary<(FunctionKind Kind, string Key), LocalFunctionModel> _functions = new();
            private readonly Dictionary<string, int> _nestedFunctionUseCounts = new(StringComparer.Ordinal);
            private readonly Queue<LocalFunctionModel> _pending = new();
            private int _id;

            /// <summary>The types whose code is being emitted now, whether inline or as a function.</summary>
            private readonly HashSet<string> _inlining = new(StringComparer.Ordinal);

            /// <summary>
            /// The root has versioned types, so streams need the writer and reader that support them, and a caller's
            /// reader is checked for a position.
            /// </summary>
            private bool _versionedStreams;

            public MethodEmitter(ContainingTypeEmitter owner, GenerationMethod method)
            {
                _owner = owner;
                _method = method;
                CountNestedFunctionUses(method.RootType);
            }

            /// <summary>
            /// The method. When any part of it can't be generated, the part's code may be cut short, so the whole method
            /// becomes a stub that throws the first error.
            /// </summary>
            public void Emit(CodeBuilder builder)
            {
                if (!_owner.ValidateRootType(_method.RootType, out var error))
                {
                    _owner.Report(_method.Method.Locations.FirstOrDefault(), error);
                    EmitStub(builder, error);
                    return;
                }

                var body = builder.Fork();
                EmitMethod(body);
                if (_firstError is null)
                    builder.Append(body);
                else
                    EmitStub(builder, _firstError);
            }

            /// <summary>The first error of a part that can't be generated, or null.</summary>
            private string? _firstError;

            /// <summary>
            /// Reports a part that can't be generated. It throws instead, though <see cref="Emit"/> replaces the method.
            /// </summary>
            private void Fail(CodeBuilder builder, string error)
            {
                _firstError ??= error;
                _owner.Report(_method.Method.Locations.FirstOrDefault(), error);
                builder.Line($"throw new global::System.NotSupportedException({Literal(error)});");
            }

            private void EmitMethod(CodeBuilder builder)
            {
                string error;
                var signature = BuildSignature(_method.Method);
                builder.Line(signature);
                builder.Line("{");
                builder.Indent();

                // decided once here, while generating: roots without versioned types get the same code as always
                _versionedStreams = _owner.ContainsVersioned(_method.RootType);

                if (_method.Operation == OperationKind.Reader)
                {
                    var readerSignature = (ReaderSignature)_method.Signature;
                    if (readerSignature.InputKind == ReaderInputKind.Stream)
                    {
                        EmitReadRefSetup(builder);
                        EmitReadRefLocalFunction(builder);
                    }
                    else
                    {
                        EmitReaderSourceSetup(builder);
                        // the caller's reader must know its position to read versioned types
                        if (_versionedStreams && IsCallerReader)
                            builder.Line($"BoisVersioned.CheckPosition(reader, {Literal(ContractTypeName(_method.RootType))});");
                        if (!TryEmitRead(_method.RootType, builder, out error, setupEncoding: true))
                            Fail(builder, error);
                    }
                }
                else
                {
                    EmitWriterValueSetup(builder);
                    EmitWriterSetup(builder);
                    if (IsVersionedStreamWriter)
                    {
                        // the root body can return early (null root), so it is a function the writer is returned after.
                        // A failed write gives the writer back too, so the next call can reuse it
                        builder.Line("try");
                        builder.Line("{");
                        builder.Indent();
                        builder.Line($"{WriteRefMethodName}(writer, value, encoding);");
                        builder.Line("BoisVersioned.ReturnStreamWriter(writer);");
                        builder.Unindent();
                        builder.Line("}");
                        builder.Line("catch");
                        builder.Line("{");
                        builder.Indent();
                        builder.Line("BoisVersioned.DiscardStreamWriter(writer);");
                        builder.Line("throw;");
                        builder.Unindent();
                        builder.Line("}");
                        EmitWriteRefLocalFunction(builder);
                    }
                    else if (!TryEmitWrite(_method.RootType, builder, out error, suppressNullCheck: !_owner.IsNullable(_method.RootType)))
                        Fail(builder, error);
                }

                while (_pending.Count > 0)
                    EmitLocalFunction(builder, _pending.Dequeue());

                builder.Unindent();
                builder.Line("}");
            }

            private void EmitStub(CodeBuilder builder, string error)
            {
                builder.Line(BuildSignature(_method.Method));
                builder.Line("{");
                builder.Indent();
                builder.Line($"throw new global::System.NotSupportedException({Literal(error)});");
                builder.Unindent();
                builder.Line("}");
            }

            private string EnsureReadFunction(ITypeSymbol type) => EnsureFunction(FunctionKind.Reader, "ReadType", type);

            private string EnsureWriteFunction(ITypeSymbol type) => EnsureFunction(FunctionKind.Writer, "WriteType", type);

            /// <summary>Reads a versioned type written in today's format. Cold, so the hot size path stays small when versioned types nest.</summary>
            private string EnsureLegacyFunction(ITypeSymbol type) => EnsureFunction(FunctionKind.Legacy, "ReadLegacyType", type);

            private string EnsureSkipFunction(ITypeSymbol type) => EnsureFunction(FunctionKind.Skip, "SkipType", type);

            private string EnsureFunction(FunctionKind kind, string prefix, ITypeSymbol type)
            {
                type = _owner.LocalFunctionType(type);
                var key = (kind, _owner.TypeKey(type));
                if (_functions.TryGetValue(key, out var existing))
                    return existing.Name;

                var function = new LocalFunctionModel(kind, type, $"{prefix}{_id++}");
                _functions.Add(key, function);
                _pending.Enqueue(function);
                return function.Name;
            }

            private bool ShouldUseNestedFunction(ITypeSymbol type)
            {
                var key = _owner.TypeKey(_owner.LocalFunctionType(type));
                // a type that contains itself, directly or through other types, would be inlined forever
                return _inlining.Contains(key) || (_nestedFunctionUseCounts.TryGetValue(key, out var count) && count > 1);
            }

            private InlineScope Inlining(ITypeSymbol type) => new(_inlining, _owner.TypeKey(_owner.LocalFunctionType(type)));

            /// <summary>Marks a type as being emitted until it is disposed.</summary>
            private readonly struct InlineScope : IDisposable
            {
                private readonly HashSet<string> _types;
                private readonly string _key;
                private readonly bool _added;

                public InlineScope(HashSet<string> types, string key)
                {
                    _types = types;
                    _key = key;
                    _added = types.Add(key);
                }

                public void Dispose()
                {
                    if (_added)
                        _types.Remove(_key);
                }
            }

            private void CountNestedFunctionUses(ITypeSymbol type)
            {
                if (!_owner.TryGetMembers(type, out var members, out _))
                    return;

                foreach (var member in members)
                    CountNestedFunctionUse(member.Type);
            }

            private void CountNestedFunctionUse(ITypeSymbol type)
            {
                if (_owner.TryGetBasicType(type, out _) || _owner.IsEnum(type))
                    return;

                if (type is IArrayTypeSymbol arrayType)
                {
                    CountNestedElementFunctionUse(arrayType.ElementType);
                    return;
                }
                if (_owner.TryGetDictionaryInfo(type, out var dictionaryInfo))
                {
                    CountNestedElementFunctionUse(dictionaryInfo.KeyType);
                    CountNestedElementFunctionUse(dictionaryInfo.ValueType);
                    return;
                }
                if (_owner.TryGetCollectionInfo(type, out var collectionInfo))
                {
                    CountNestedElementFunctionUse(collectionInfo.ElementType);
                    return;
                }
                if (_owner.IsNameValueCollection(type))
                    return;

                AddNestedFunctionUse(type);
            }

            private void CountNestedElementFunctionUse(ITypeSymbol type)
            {
                if (_owner.TryGetBasicType(type, out _) || _owner.IsEnum(type))
                    return;

                AddNestedFunctionUse(type);
            }

            private void AddNestedFunctionUse(ITypeSymbol type)
            {
                var key = _owner.TypeKey(_owner.LocalFunctionType(type));
                _nestedFunctionUseCounts[key] = _nestedFunctionUseCounts.TryGetValue(key, out var count) ? count + 1 : 1;
            }

            private void EmitLocalFunction(CodeBuilder builder, LocalFunctionModel function)
            {
                switch (function.Kind)
                {
                    case FunctionKind.Reader:
                        EmitReadLocalFunction(builder, function);
                        break;
                    case FunctionKind.Writer:
                        EmitWriteLocalFunction(builder, function);
                        break;
                    case FunctionKind.Legacy:
                        EmitReadLegacyLocalFunction(builder, function);
                        break;
                    default:
                        EmitSkipLocalFunction(builder, function);
                        break;
                }
            }

            private static void EmitReaderFunctionStart(CodeBuilder builder, string returnType, string name, string parameters)
            {
                builder.Line();
                builder.Line($"static {returnType} {name}<TReader>(ref TReader reader{parameters})");
                builder.Line("    where TReader : global::Salar.BinaryBuffers.IBufferReader");
                builder.Line("#if NET9_0_OR_GREATER");
                builder.Line("        , allows ref struct");
                builder.Line("#endif");
                builder.Line("{");
                builder.Indent();
            }

            private void EmitFunctionEnd(CodeBuilder builder, bool ok, string error)
            {
                if (!ok)
                    Fail(builder, error);

                builder.Unindent();
                builder.Line("}");
            }

            private void EmitReadLocalFunction(CodeBuilder builder, LocalFunctionModel function)
            {
                EmitReaderFunctionStart(builder, TypeName(function.Type), function.Name, ", global::System.Text.Encoding encoding");
                var ok = TryEmitRead(function.Type, builder, out var error);
                EmitFunctionEnd(builder, ok, error);
            }

            private void EmitReadLegacyLocalFunction(CodeBuilder builder, LocalFunctionModel function)
            {
                EmitReaderFunctionStart(builder, TypeName(function.Type), function.Name, ", int count, global::System.Text.Encoding encoding");
                var ok = TryEmitReadLegacy(function.Type, builder, out var error);
                EmitFunctionEnd(builder, ok, error);
            }

            private void EmitSkipLocalFunction(CodeBuilder builder, LocalFunctionModel function)
            {
                EmitReaderFunctionStart(builder, "void", function.Name, string.Empty);
                var ok = TryEmitSkipBody(function.Type, builder, out var error);
                EmitFunctionEnd(builder, ok, error);
            }

            private void EmitWriteLocalFunction(CodeBuilder builder, LocalFunctionModel function)
            {
                builder.Line();
                builder.Line($"static void {function.Name}<TWriter>(ref TWriter writer, {TypeName(function.Type)} value, global::System.Text.Encoding encoding)");
                builder.Line("    where TWriter : global::Salar.BinaryBuffers.IBufferWriter");
                builder.Line("#if NET9_0_OR_GREATER");
                builder.Line("        , allows ref struct");
                builder.Line("#endif");
                builder.Line("{");
                builder.Indent();

                if (!TryEmitWrite(function.Type, builder, out var error))
                    Fail(builder, error);

                builder.Unindent();
                builder.Line("}");
            }

            private void EmitReaderSourceSetup(CodeBuilder builder)
            {
                var signature = (ReaderSignature)_method.Signature;
                var sourceName = Escape(_method.Method.Parameters[signature.SourceParameterIndex].Name);
                switch (signature.InputKind)
                {
                    case ReaderInputKind.Stream:
                        builder.Line($"var reader = new StreamBufferReader({sourceName});");
                        break;
                    case ReaderInputKind.BufferReader:
                        if (_method.Method.Parameters[signature.SourceParameterIndex].Name != "reader")
                            builder.Line($"var reader = {sourceName};");
                        break;
                    case ReaderInputKind.ByteArray:
                        var positionName = signature.PositionParameterIndex >= 0 ? Escape(_method.Method.Parameters[signature.PositionParameterIndex].Name) : "0";
                        var lengthName = signature.LengthParameterIndex >= 0 ? Escape(_method.Method.Parameters[signature.LengthParameterIndex].Name) : sourceName + ".Length";
                        EmitBufferReaderCreation(builder, $"{sourceName}, {positionName}, {lengthName}");
                        break;
                    case ReaderInputKind.ByteArraySegment:
                        EmitBufferReaderCreation(builder, $"{sourceName}.Array!, {sourceName}.Offset, {sourceName}.Count");
                        break;
                    case ReaderInputKind.ReadOnlyByteSpan:
                    case ReaderInputKind.ByteSpan:
                        builder.Line($"var reader = new BinarySpanBufferReader({sourceName});");
                        break;
                    default:
                        throw new InvalidOperationException();
                }
            }

            /// <summary>
            /// Emits the buffer reader creation, preferring the zero allocation span based reader when the target framework supports ref structs in generics.
            /// </summary>
            private static void EmitBufferReaderCreation(CodeBuilder builder, string arguments)
            {
                builder.Line("#if NET9_0_OR_GREATER");
                builder.Line($"var reader = new BinarySpanBufferReader(new global::System.ReadOnlySpan<byte>({arguments}));");
                builder.Line("#else");
                builder.Line($"var reader = new BinaryBufferReader({arguments});");
                builder.Line("#endif");
            }

            private string ReadRefMethodName => $"Read_Ref_{_method.Method.Name}";

            /// <summary>
            /// Emits the outer Read method body that detects a MemoryStream and dispatches to a shared generic reader.
            /// </summary>
            private void EmitReadRefSetup(CodeBuilder builder)
            {
                var signature = (ReaderSignature)_method.Signature;
                var sourceName = Escape(_method.Method.Parameters[signature.SourceParameterIndex].Name);

                EmitEncodingSetup(builder, signature.EncodingParameterIndex);
                builder.Line();

                builder.Line($"if ({sourceName} is global::System.IO.MemoryStream memoryStream)");
                builder.Line("{");
                builder.Indent();
                builder.Line("if (memoryStream.TryGetBuffer(out var buffer))");
                builder.Line("{");
                builder.Indent();
                builder.Line("#if NET9_0_OR_GREATER");
                builder.Line("var spanReader = new BinarySpanBufferReader(buffer.AsSpan());");
                builder.Line($"return {ReadRefMethodName}(ref spanReader, encoding);");
                builder.Line("#else");
                builder.Line("var bufferReader = new BinaryBufferReader(buffer);");
                builder.Line($"return {ReadRefMethodName}(ref bufferReader, encoding);");
                builder.Line("#endif");
                builder.Unindent();
                builder.Line("}");
                builder.Unindent();
                builder.Line("}");
                builder.Line();

                // versioned types need a reader that knows its position and skips without allocating. Its type is
                // internal to Salar.Bois.CodeGen, so it is held as its public base class
                builder.Line(_versionedStreams
                    ? $"var reader = BoisVersioned.CreateStreamReader({sourceName});"
                    : $"var reader = new StreamBufferReader({sourceName});");
                builder.Line($"return {ReadRefMethodName}(ref reader, encoding);");
            }

            /// <summary>
            /// Emits the shared generic reader local function that contains the actual read logic.
            /// </summary>
            private void EmitReadRefLocalFunction(CodeBuilder builder)
            {
                builder.Line();
                builder.Line(AggressiveInliningAttribute);
                builder.Line($"static {TypeName(_method.RootType)} {ReadRefMethodName}<TReader>(ref TReader reader, global::System.Text.Encoding encoding)");
                builder.Line("    where TReader : global::Salar.BinaryBuffers.IBufferReader");
                builder.Line("#if NET9_0_OR_GREATER");
                builder.Line("        , allows ref struct");
                builder.Line("#endif");
                builder.Line("{");
                builder.Indent();

                if (!TryEmitRead(_method.RootType, builder, out var error, emitEncodingSetup: false))
                    Fail(builder, error);

                builder.Unindent();
                builder.Line("}");
            }

            private bool IsVersionedStreamWriter
                => _versionedStreams && ((WriterSignature)_method.Signature).OutputKind == WriterOutputKind.Stream;

            /// <summary>The caller gives a <c>BufferReaderBase</c>, whose Position may not work.</summary>
            private bool IsCallerReader
                => _method.Signature is ReaderSignature { InputKind: ReaderInputKind.BufferReader } signature &&
                   IsBufferReader(_method.Method.Parameters[signature.SourceParameterIndex].Type);

            private string WriteRefMethodName => $"Write_Ref_{_method.Method.Name}";

            private const string AggressiveInliningAttribute = "[MethodImpl(MethodImplOptions.AggressiveInlining)]";

            /// <summary>
            /// The root write for a stream with versioned types. Its writer comes from <c>BoisVersioned.RentStreamWriter</c>.
            /// The writer's type is internal to Salar.Bois.CodeGen, so it is held as its public base class.
            /// </summary>
            private void EmitWriteRefLocalFunction(CodeBuilder builder)
            {
                builder.Line();
                var valueType = TypeName(_method.RootType);
                builder.Line(AggressiveInliningAttribute);
                builder.Line($"static void {WriteRefMethodName}(BufferWriterBase writer, {valueType} value, global::System.Text.Encoding encoding)");
                builder.Line("{");
                builder.Indent();

                var ok = TryEmitWrite(_method.RootType, builder, out var error, suppressNullCheck: !_owner.IsNullable(_method.RootType));
                EmitFunctionEnd(builder, ok, error);
            }

            private void EmitWriterValueSetup(CodeBuilder builder)
            {
                var signature = (WriterSignature)_method.Signature;
                var valueName = Escape(_method.Method.Parameters[signature.ModelParameterIndex].Name);
                if (_method.Method.Parameters[signature.ModelParameterIndex].Name != "value")
                    builder.Line($"var value = {valueName};");
            }

            private void EmitWriterSetup(CodeBuilder builder)
            {
                var signature = (WriterSignature)_method.Signature;
                EmitEncodingSetup(builder, signature.EncodingParameterIndex);

                var outputName = Escape(_method.Method.Parameters[signature.OutputParameterIndex].Name);
                switch (signature.OutputKind)
                {
                    case WriterOutputKind.Stream:
                        builder.Line(_versionedStreams
                            ? $"var writer = BoisVersioned.RentStreamWriter({outputName});"
                            : $"var writer = new StreamBufferWriter({outputName});");
                        break;
                    case WriterOutputKind.BufferWriter:
                        if (_method.Method.Parameters[signature.OutputParameterIndex].Name != "writer")
                            builder.Line($"var writer = {outputName};");
                        break;
                    case WriterOutputKind.ByteSpan:
                        builder.Line($"var writer = new BinarySpanBufferWriter({outputName});");
                        break;
                    case WriterOutputKind.ByteArray:
                        var positionName = Escape(_method.Method.Parameters[signature.PositionParameterIndex].Name);
                        var lengthName = Escape(_method.Method.Parameters[signature.LengthParameterIndex].Name);
                        builder.Line("#if NET9_0_OR_GREATER");
                        builder.Line($"var writer = new BinarySpanBufferWriter(new global::System.Span<byte>({outputName}, {positionName}, {lengthName}));");
                        builder.Line("#else");
                        builder.Line($"var writer = new BinaryBufferWriter({outputName}, {positionName}, {lengthName});");
                        builder.Line("#endif");
                        break;
                    default:
                        throw new InvalidOperationException();
                }
            }

            private void EmitEncodingSetup(CodeBuilder builder, int? encodingParameterIndex)
            {
                if (encodingParameterIndex is null)
                {
                    builder.Line("var encoding = BoisCodeGen.DefaultEncoding;");
                    return;
                }

                if (_method.Method.Parameters[encodingParameterIndex.Value].Name == "encoding")
                {
                    builder.Line("encoding ??= BoisCodeGen.DefaultEncoding;");
                    return;
                }

                var encodingName = Escape(_method.Method.Parameters[encodingParameterIndex.Value].Name);
                builder.Line($"var encoding = {encodingName} ?? BoisCodeGen.DefaultEncoding;");
            }

            private bool TryEmitWrite(ITypeSymbol type, CodeBuilder builder, out string error, bool suppressNullCheck = false)
            {
                if (_owner.IsUnsupportedType(type))
                {
                    error = _owner.UnsupportedTypeError(type);
                    return false;
                }

                if (_owner.TryGetBasicType(type, out var basicType))
                {
                    builder.Line(_owner.GetWriteStatement(type, basicType, "value"));
                    error = string.Empty;
                    return true;
                }

                if (_owner.IsEnum(type))
                {
                    builder.Line(_owner.GetEnumWriteStatement(type, "value"));
                    error = string.Empty;
                    return true;
                }

                if (type is IArrayTypeSymbol arrayType)
                    return EmitWriteArray(arrayType, builder, out error, suppressNullCheck);

                if (_owner.TryGetDictionaryInfo(type, out var dict))
                    return EmitWriteDictionary(dict, builder, out error, suppressNullCheck);

                if (_owner.TryGetCollectionInfo(type, out var coll))
                    return EmitWriteCollection(coll, builder, out error, suppressNullCheck);

                if (_owner.IsNameValueCollection(type))
                    return EmitWriteNameValueCollection(builder, out error, suppressNullCheck);

                return EmitWriteObject(type, builder, out error, suppressNullCheck);
            }

            private bool TryEmitRead(ITypeSymbol type, CodeBuilder builder, out string error, bool setupEncoding = false, bool emitEncodingSetup = true)
            {
                if (_owner.IsUnsupportedType(type))
                {
                    error = _owner.UnsupportedTypeError(type);
                    return false;
                }

                if (_owner.TryGetBasicType(type, out var basicType))
                {
                    if (setupEncoding)
                        EmitReaderEncodingSetup(builder);
                    builder.Line($"return {_owner.GetReadExpression(type, basicType)};");
                    error = string.Empty;
                    return true;
                }

                if (_owner.IsEnum(type))
                {
                    builder.Line($"return {_owner.GetEnumReadExpression(type)};");
                    error = string.Empty;
                    return true;
                }

                if (type is IArrayTypeSymbol arrayType)
                    return EmitReadArray(arrayType, builder, out error, setupEncoding, emitEncodingSetup);

                if (_owner.TryGetDictionaryInfo(type, out var dict))
                    return EmitReadDictionary(type, dict, builder, out error, setupEncoding, emitEncodingSetup);

                if (_owner.TryGetCollectionInfo(type, out var coll))
                    return EmitReadCollection(type, coll, builder, out error, setupEncoding, emitEncodingSetup);

                if (_owner.IsNameValueCollection(type))
                    return EmitReadNameValueCollection(type, builder, out error, setupEncoding, emitEncodingSetup);

                return EmitReadObject(type, builder, out error, setupEncoding, emitEncodingSetup);
            }

            private void EmitReaderEncodingSetup(CodeBuilder builder)
            {
                var signature = (ReaderSignature)_method.Signature;
                EmitEncodingSetup(builder, signature.EncodingParameterIndex);
            }

            private static void EmitWriteNullAndReturn(CodeBuilder builder, string expression)
            {
                builder.Line($"if ({expression} is null)");
                builder.Line("{");
                builder.Indent();
                builder.Line("BoisPrimitiveWriters.WriteNullValue(ref writer);");
                builder.Line("return;");
                builder.Unindent();
                builder.Line("}");
            }

            private bool EmitWriteObject(ITypeSymbol type, CodeBuilder builder, out string error, bool suppressNullCheck = false, string expression = "value")
            {
                using var scope = Inlining(type);
                if (_owner.IsVersioned(type))
                    return EmitWriteVersionedObject(type, builder, out error, suppressNullCheck, expression);

                if (!_owner.TryGetMembers(type, out var members, out error))
                    return false;

                if (members.Length == 0)
                {
                    error = string.Empty;
                    return true;
                }

                if (!_owner.IsExplicitStruct(type))
                {
                    if (!suppressNullCheck)
                        EmitWriteNullAndReturn(builder, expression);
                    builder.Line($"BoisNumericSerializers.WriteUIntNullableMemberCount(ref writer, {members.Length}u);");
                }
                else if (members.Any(static x => x.Access.Read is not null))
                {
                    // a struct's accessors take it by ref, so it must be a variable
                    var copy = $"copy{_id++}";
                    builder.Line($"var {copy} = {expression};");
                    expression = copy;
                }

                var instanceType = _owner.LocalFunctionType(type);
                foreach (var member in members)
                {
                    if (!EmitWriteMember(member, builder, out error, expression, instanceType))
                        return false;
                }

                error = string.Empty;
                return true;
            }

            private bool EmitReadObject(ITypeSymbol type, CodeBuilder builder, out string error, bool setupEncoding = false, bool emitEncodingSetup = true)
            {
                using var scope = Inlining(type);
                if (_owner.IsVersioned(type))
                    return EmitReadVersionedObject(type, builder, out error, setupEncoding && emitEncodingSetup);

                if (!_owner.TryGetMembers(type, out var members, out error))
                    return false;

                if (members.Length == 0)
                {
                    if (!_owner.TryGetCreationExpression(type, out var emptyCreationExpression, out error))
                        return false;

                    builder.Line($"return {emptyCreationExpression};");
                    error = string.Empty;
                    return true;
                }

                if (!_owner.TryGetCreationExpression(type, out var creationExpression, out error))
                    return false;

                if (!_owner.IsExplicitStruct(type))
                {
                    builder.Line("var memberCount = BoisNumericSerializers.ReadVarUInt32Nullable(ref reader);");
                    builder.Line("if (memberCount is null)");
                    builder.Indent();
                    builder.Line("return null!;");
                    builder.Unindent();
                }
                if (setupEncoding && emitEncodingSetup)
                    EmitReaderEncodingSetup(builder);
                builder.Line($"var instance = {creationExpression};");
                var instanceType = _owner.LocalFunctionType(type);
                foreach (var member in members)
                {
                    if (!EmitReadMemberInto(member, "instance", builder, out error, instanceType))
                        return false;
                }
                builder.Line("return instance;");
                return true;
            }

            /// <summary>
            /// The member on the instance. With <paramref name="instanceType"/>, a member declared on a base class is
            /// reached through a cast to that class, so a derived member that hides it with <c>new</c> is not used instead.
            /// The upcast costs nothing at run time.
            /// </summary>
            private string MemberAccess(MemberModel member, string instanceExpression, ITypeSymbol? instanceType)
            {
                var name = Escape(member.Symbol.Name);
                var declaringType = member.Symbol.ContainingType;
                if (instanceType is null || declaringType is null || SymbolEqualityComparer.Default.Equals(declaringType, instanceType))
                    return $"{instanceExpression}.{name}";

                return $"(({TypeName(declaringType)}){instanceExpression}).{name}";
            }

            /// <summary>A call to a member's accessor. A struct is passed by ref.</summary>
            private static string AccessorCall(MemberModel member, string accessor, string instanceExpression, string? value = null)
                => $"{accessor}({(member.Access.ByRef ? "ref " : string.Empty)}{instanceExpression}{(value is null ? string.Empty : ", " + value)})";

            /// <summary>A member the target framework gives no way to reach. The error is reported on the member.</summary>
            private static bool EmitUnreachableMember(MemberModel member, CodeBuilder builder, out string error)
            {
                builder.Line($"throw new global::System.NotSupportedException({Literal(member.Access.Unreachable!)});");
                error = string.Empty;
                return true;
            }

            /// <param name="instanceType">The type of the owner expression, see <see cref="MemberAccess"/>.</param>
            private bool EmitWriteMember(MemberModel member, CodeBuilder builder, out string error, string ownerExpression = "value", ITypeSymbol? instanceType = null)
            {
                if (member.Access.Unreachable is not null)
                    return EmitUnreachableMember(member, builder, out error);

                var access = member.Access.Read is { } getter
                    ? AccessorCall(member, getter, ownerExpression)
                    : MemberAccess(member, ownerExpression, instanceType);
                if (_owner.TryGetBasicType(member.Type, out var basicType))
                {
                    builder.Line(_owner.GetWriteStatement(member.Type, basicType, access));
                    error = string.Empty;
                    return true;
                }
                if (_owner.IsEnum(member.Type))
                {
                    builder.Line(_owner.GetEnumWriteStatement(member.Type, access));
                    error = string.Empty;
                    return true;
                }
                if (member.Type is IArrayTypeSymbol arrayType)
                    return EmitWriteNestedArray(arrayType, access, builder, out error);
                if (_owner.TryGetDictionaryInfo(member.Type, out var dict))
                    return EmitWriteNestedDictionary(dict, access, builder, out error);
                if (_owner.TryGetCollectionInfo(member.Type, out var coll))
                    return EmitWriteNestedCollection(coll, access, builder, out error);
                if (_owner.IsNameValueCollection(member.Type))
                    return EmitWriteNestedNameValue(access, builder, out error);

                return EmitWriteNestedComplex(member.Type, access, builder, out error);
            }

            private bool EmitWriteNestedComplex(ITypeSymbol type, string expression, CodeBuilder builder, out string error)
            {
                if (_owner.IsUnsupportedType(type))
                {
                    error = _owner.UnsupportedTypeError(type);
                    return false;
                }

                if (_owner.IsNullableValueType(type))
                    return EmitWriteNullableStruct(type, expression, builder, out error);

                if (ShouldUseNestedFunction(type))
                {
                    EmitWriteNestedComplexFunctionCall(type, expression, builder);
                    error = string.Empty;
                    return true;
                }

                if (_owner.IsExplicitStruct(type))
                {
                    return EmitWriteObject(type, builder, out error, suppressNullCheck: true, expression);
                }

                builder.Line($"if ({expression} is null)");
                builder.Line("{");
                builder.Indent();
                builder.Line("BoisPrimitiveWriters.WriteNullValue(ref writer);");
                builder.Unindent();
                builder.Line("}");
                builder.Line("else");
                builder.Line("{");
                builder.Indent();
                builder.Line("writer.Write((byte)0);");
                if (!EmitWriteObject(type, builder, out error, suppressNullCheck: true, expression))
                    return false;
                builder.Unindent();
                builder.Line("}");
                error = string.Empty;
                return true;
            }

            /// <summary>
            /// A nullable struct, as the runtime serializer writes it: 0x40 when null, otherwise a 0 byte, then the struct.
            /// </summary>
            private bool EmitWriteNullableStruct(ITypeSymbol type, string expression, CodeBuilder builder, out string error)
            {
                var local = $"nullable{_id++}";
                builder.Line($"if ({expression} is {{ }} {local})");
                builder.Line("{");
                builder.Indent();
                builder.Line("writer.Write((byte)0);");
                if (!EmitWriteNestedComplex(_owner.LocalFunctionType(type), local, builder, out error))
                    return false;
                builder.Unindent();
                builder.Line("}");
                builder.Line("else");
                builder.Indent();
                builder.Line("BoisPrimitiveWriters.WriteNullValue(ref writer);");
                builder.Unindent();
                return true;
            }

            private void EmitWriteNestedComplexFunctionCall(ITypeSymbol type, string expression, CodeBuilder builder)
            {
                if (_owner.IsExplicitStruct(type))
                {
                    builder.Line($"{EnsureWriteFunction(type)}(ref writer, {expression}, encoding);");
                    return;
                }

                builder.Line($"if ({expression} is null)");
                builder.Line("{");
                builder.Indent();
                builder.Line("BoisPrimitiveWriters.WriteNullValue(ref writer);");
                builder.Unindent();
                builder.Line("}");
                builder.Line("else");
                builder.Line("{");
                builder.Indent();
                builder.Line("writer.Write((byte)0);");
                builder.Line($"{EnsureWriteFunction(type)}(ref writer, {expression}, encoding);");
                builder.Unindent();
                builder.Line("}");
            }

            /// <param name="instanceType">The type of the instance expression, see <see cref="MemberAccess"/>.</param>
            private bool EmitReadMemberInto(MemberModel member, string instanceExpression, CodeBuilder builder, out string error, ITypeSymbol? instanceType = null)
            {
                if (member.Access.Unreachable is not null)
                    return EmitUnreachableMember(member, builder, out error);

                if (member.Access.Write is not { } setter)
                    return EmitReadValueInto(member, MemberAccess(member, instanceExpression, instanceType), builder, out error);

                // a field the accessor returns by ref is set like a variable
                if (member.Access.WriteIsRef)
                    return EmitReadValueInto(member, AccessorCall(member, setter, instanceExpression), builder, out error);

                // a setter is called with the value, read into a local first. A class value can be null whatever the
                // member's nullable annotation, so the local allows null and the call says the value is fine
                var local = $"set{_id++}";
                var nullable = member.Type.IsReferenceType && member.Type.NullableAnnotation != NullableAnnotation.Annotated;
                builder.Line($"{TypeName(member.Type)}{(nullable ? "?" : string.Empty)} {local} = default!;");
                if (!EmitReadValueInto(member, local, builder, out error))
                    return false;
                builder.Line(AccessorCall(member, setter, instanceExpression, nullable ? local + "!" : local) + ";");
                return true;
            }

            /// <summary>Reads a member's value into <paramref name="target"/>, which can be assigned.</summary>
            private bool EmitReadValueInto(MemberModel member, string target, CodeBuilder builder, out string error)
            {
                if (_owner.TryGetBasicType(member.Type, out var basicType))
                {
                    builder.Line($"{target} = {_owner.GetReadExpression(member.Type, basicType)};");
                    error = string.Empty;
                    return true;
                }
                if (_owner.IsEnum(member.Type))
                {
                    builder.Line($"{target} = {_owner.GetEnumReadExpression(member.Type)};");
                    error = string.Empty;
                    return true;
                }

                // unique, because inline nested objects can have members with the same names
                var id = _id++;
                var localName = Escape(member.Symbol.Name) + "Items" + id;
                if (member.Type is IArrayTypeSymbol memberArrayType)
                {
                    EmitReadNestedArray(memberArrayType, target, localName, builder);
                    error = string.Empty;
                    return true;
                }
                if (_owner.TryGetDictionaryInfo(member.Type, out var memberDictionary))
                {
                    EmitReadNestedDictionary(memberDictionary, target, localName, builder);
                    error = string.Empty;
                    return true;
                }
                if (_owner.TryGetCollectionInfo(member.Type, out var memberCollection))
                {
                    EmitReadNestedCollection(memberCollection, target, localName, builder);
                    error = string.Empty;
                    return true;
                }
                if (_owner.IsNameValueCollection(member.Type))
                {
                    EmitReadNestedNameValue(target, localName, builder);
                    error = string.Empty;
                    return true;
                }

                var nestedValueName = Escape(member.Symbol.Name) + "Value" + id;
                if (!EmitReadNestedComplex(member.Type, target, nestedValueName, builder, out error))
                    return false;
                error = string.Empty;
                return true;
            }

            private bool EmitReadNestedComplex(ITypeSymbol type, string target, string localName, CodeBuilder builder, out string error)
            {
                if (_owner.IsUnsupportedType(type))
                {
                    error = _owner.UnsupportedTypeError(type);
                    return false;
                }

                if (_owner.IsNullableValueType(type))
                {
                    // a nullable struct: 0x40 when null, otherwise a 0 byte, then the struct
                    builder.Line("if (reader.ReadByte() == 0b01000000)");
                    builder.Indent();
                    builder.Line($"{target} = null;");
                    builder.Unindent();
                    builder.Line("else");
                    builder.Line("{");
                    builder.Indent();
                    if (!EmitReadNestedComplex(_owner.LocalFunctionType(type), target, localName, builder, out error))
                        return false;
                    builder.Unindent();
                    builder.Line("}");
                    return true;
                }

                if (ShouldUseNestedFunction(type))
                {
                    EmitReadNestedComplexFunctionCall(type, target, builder);
                    error = string.Empty;
                    return true;
                }

                if (_owner.IsExplicitStruct(type))
                {
                    return EmitReadObjectInto(type, target, localName, builder, out error, hasNullMarker: false);
                }

                builder.Line("if (reader.ReadByte() == 0b01000000)");
                builder.Indent();
                builder.Line($"{target} = null!;");
                builder.Unindent();
                builder.Line("else");
                builder.Line("{");
                builder.Indent();
                if (!EmitReadObjectInto(type, target, localName, builder, out error, hasNullMarker: true))
                    return false;
                builder.Unindent();
                builder.Line("}");
                error = string.Empty;
                return true;
            }

            private void EmitReadNestedComplexFunctionCall(ITypeSymbol type, string target, CodeBuilder builder)
            {
                if (_owner.IsExplicitStruct(type))
                {
                    builder.Line($"{target} = {EnsureReadFunction(type)}(ref reader, encoding);");
                    return;
                }

                builder.Line("if (reader.ReadByte() == 0b01000000)");
                builder.Indent();
                builder.Line($"{target} = null!;");
                builder.Unindent();
                builder.Line("else");
                builder.Indent();
                builder.Line($"{target} = {EnsureReadFunction(type)}(ref reader, encoding);");
                builder.Unindent();
            }

            private bool EmitReadObjectInto(ITypeSymbol type, string target, string localName, CodeBuilder builder, out string error, bool hasNullMarker)
            {
                using var scope = Inlining(type);
                if (_owner.IsVersioned(type))
                    return EmitReadVersionedInto(type, target, builder, out error);

                if (!_owner.TryGetMembers(type, out var members, out error))
                    return false;

                if (members.Length == 0)
                {
                    if (!_owner.TryGetCreationExpression(type, out var emptyCreationExpression, out error))
                        return false;

                    builder.Line($"{target} = {emptyCreationExpression};");
                    error = string.Empty;
                    return true;
                }

                if (!_owner.TryGetCreationExpression(type, out var creationExpression, out error))
                    return false;

                if (!_owner.IsExplicitStruct(type))
                {
                    var memberCount = localName + "Count";
                    builder.Line($"var {memberCount} = BoisNumericSerializers.ReadVarUInt32Nullable(ref reader);");
                    builder.Line($"if ({memberCount} is null)");
                    builder.Indent();
                    builder.Line($"{target} = null!;");
                    builder.Unindent();
                    builder.Line("else");
                    builder.Line("{");
                    builder.Indent();
                }

                builder.Line($"var {localName} = {creationExpression};");
                var instanceType = _owner.LocalFunctionType(type);
                foreach (var member in members)
                {
                    if (!EmitReadMemberInto(member, localName, builder, out error, instanceType))
                        return false;
                }
                builder.Line($"{target} = {localName};");

                if (!_owner.IsExplicitStruct(type))
                {
                    builder.Unindent();
                    builder.Line("}");
                }

                error = string.Empty;
                return true;
            }

            #region Versioned types

            // Mirrors the runtime serializer's WriteVersionedObject, ReadVersionedObject and VersionedSkipper, so both
            // serializers write the same bytes and read each other's data.

            private static void EmitSlotComment(LevelModel level, CodeBuilder builder)
            {
                foreach (var line in VersionedContractRules.Describe(level.Shared).Split('\n'))
                    builder.Line("// " + line);
            }

            /// <summary>
            /// The byte size, then slots 1..N in slot order. N is the highest slot that is a member, so reserved slots at
            /// the end are not written. A versioned base class is written first, as its own block inside this one.
            /// </summary>
            private bool EmitWriteVersionedObject(
                ITypeSymbol type, CodeBuilder builder, out string error, bool suppressNullCheck, string expression)
            {
                if (!_owner.TryGetVersionedLevel(type, out var level, out error))
                    return false;

                EmitSlotComment(level, builder);
                if (!_owner.IsExplicitStruct(type))
                {
                    if (!suppressNullCheck)
                        EmitWriteNullAndReturn(builder, expression);
                }
                else if (level.FlatSlots.Any(static x => x.Member?.Access.Read is not null))
                {
                    // a struct's accessors take it by ref, so it must be a variable
                    var copy = $"copy{_id++}";
                    builder.Line($"var {copy} = {expression};");
                    expression = copy;
                }

                return EmitWriteVersionedLevel(level, type, builder, out error, expression);
            }

            /// <summary>
            /// One versioned class of the hierarchy: its block with the size prefix, its base class's block, then its own slots.
            /// </summary>
            /// <param name="type">The type of <paramref name="expression"/>, the versioned type being written.</param>
            private bool EmitWriteVersionedLevel(LevelModel level, ITypeSymbol type, CodeBuilder builder, out string error, string expression)
            {
                var start = $"start{_id++}";
                builder.Line($"var {start} = BoisVersioned.Begin(ref writer);");

                if (level.Base is not null && !EmitWriteVersionedLevel(level.Base, type, builder, out error, expression))
                    return false;

                for (var i = 0; i < level.WrittenSlotCount; i++)
                {
                    var slot = level.Slots[i];
                    var ok = slot.Member is not null
                        ? EmitWriteMember(slot.Member, builder, out error, expression, type)
                        : EmitWriteReservedSlot(slot.ReservedType!, builder, out error);
                    if (!ok)
                        return false;
                }

                builder.Line($"BoisVersioned.End(ref writer, {start});");
                error = string.Empty;
                return true;
            }

            /// <summary>
            /// A reserved slot holds the cheapest value of the removed member's type: null for types that can be null,
            /// default(T) through the normal writer for the others.
            /// </summary>
            private bool EmitWriteReservedSlot(ITypeSymbol type, CodeBuilder builder, out string error)
            {
                error = string.Empty;
                if (_owner.IsUnsupportedType(type))
                {
                    error = _owner.UnsupportedTypeError(type);
                    return false;
                }

                var defaultValue = $"default({TypeName(type)}{(type.IsValueType ? string.Empty : "?")})";
                if (_owner.TryGetBasicType(type, out var basicType))
                {
                    builder.Line(_owner.GetWriteStatement(type, basicType, defaultValue));
                    return true;
                }

                if (_owner.IsEnum(type))
                {
                    builder.Line(_owner.GetEnumDefaultWriteStatement(type));
                    return true;
                }

                if (_owner.IsNullable(type))
                {
                    // classes, collections, nullable structs and BoisSkip.Contract are all written as 0x40 when null
                    builder.Line("BoisPrimitiveWriters.WriteNullValue(ref writer);");
                    return true;
                }

                if (_owner.TryGetDictionaryInfo(type, out _) || _owner.TryGetCollectionInfo(type, out _))
                {
                    error = $"Reserved slot type '{ContractTypeName(type)}' is a struct collection, which is not supported in a reserved slot.";
                    return false;
                }

                // a struct: default(T) through its own writer
                var local = $"reserved{_id++}";
                builder.Line($"var {local} = {defaultValue};");
                return EmitWriteNestedComplex(type, local, builder, out error);
            }

            /// <summary>
            /// Reads a versioned type into a local that is returned. Used for roots and local functions.
            /// </summary>
            private bool EmitReadVersionedObject(ITypeSymbol type, CodeBuilder builder, out string error, bool setupEncoding)
            {
                if (setupEncoding)
                    EmitReaderEncodingSetup(builder);

                var result = $"result{_id++}";
                builder.Line($"{TypeName(type)} {result} = default!;");
                if (!EmitReadVersionedInto(type, result, builder, out error))
                    return false;

                builder.Line($"return {result};");
                return true;
            }

            /// <summary>
            /// Reads a versioned type into <paramref name="target"/>. The hot path, a size prefix, is inline. Data in
            /// today's format (a member count, written before the type became versioned) is read by a function,
            /// so the code stays small when versioned types nest.
            /// </summary>
            private bool EmitReadVersionedInto(ITypeSymbol type, string target, CodeBuilder builder, out string error)
            {
                if (!_owner.TryGetVersionedLevel(type, out var level, out error) ||
                    !_owner.TryGetCreationExpression(type, out var creation, out error))
                    return false;

                var isStruct = _owner.IsExplicitStruct(type);
                var typeName = Literal(ContractTypeName(type));
                var legacy = EnsureLegacyFunction(type);
                var id = _id++;
                var format = $"format{id}";
                var value = $"value{id}";
                var instance = $"obj{id}";
                var end = $"end{id}";

                EmitSlotComment(level, builder);
                var allowNull = isStruct ? "false" : "true";
                builder.Line($"var {format} = BoisVersioned.ReadPrefix(ref reader, {level.FlatSlots.Length}, {allowNull}, {typeName}, out var {value});");
                builder.Line($"if ({format} == BoisVersioned.PrefixSize)");
                builder.Line("{");
                builder.Indent();
                builder.Line($"var {instance} = {creation};");
                builder.Line($"long {end} = (long)reader.Position + {value};");
                if (!EmitReadVersionedLevel(level, type, instance, end, id, builder, out error))
                    return false;

                builder.Line($"{target} = {instance};");
                builder.Unindent();
                builder.Line("}");

                if (isStruct)
                {
                    builder.Line("else");
                    builder.Indent();
                    builder.Line($"{target} = {legacy}(ref reader, {value}, encoding);");
                    builder.Unindent();
                }
                else
                {
                    builder.Line($"else if ({format} == BoisVersioned.PrefixMemberCount)");
                    builder.Indent();
                    builder.Line($"{target} = {legacy}(ref reader, {value}, encoding);");
                    builder.Unindent();
                    builder.Line("else");
                    builder.Indent();
                    builder.Line($"{target} = null!;");
                    builder.Unindent();
                }

                error = string.Empty;
                return true;
            }

            /// <summary>
            /// The slots of one versioned class, up to <paramref name="end"/>. A versioned base class's block comes
            /// first, read the same way up to its own end. Its prefix must be a size.
            /// </summary>
            /// <param name="type">The type of <paramref name="instance"/>, the versioned type being read.</param>
            private bool EmitReadVersionedLevel(LevelModel level, ITypeSymbol type, string instance, string end, int id, CodeBuilder builder, out string error)
            {
                var skipRest = $"SkipRest{id}";
                if (level.Base is not null)
                {
                    var baseId = _id++;
                    var baseEnd = $"end{baseId}";
                    builder.Line($"if (reader.Position >= {end}) goto {skipRest};");
                    builder.Line("{");
                    builder.Indent();
                    builder.Line($"long {baseEnd} = BoisVersioned.ReadBlockEnd(ref reader, {Literal(level.Base.TypeName)});");
                    var ok = EmitReadVersionedLevel(level.Base, type, instance, baseEnd, baseId, builder, out error);
                    builder.Unindent();
                    builder.Line("}");
                    if (!ok)
                        return false;
                }

                foreach (var slot in level.Slots)
                {
                    builder.Line($"if (reader.Position >= {end}) goto {skipRest};");
                    if (!EmitReadSlot(slot, type, instance, builder, out error))
                        return false;
                }

                // slots from a newer version are jumped over. A class with no slots and no base has no goto, so no label
                if (level.Base is not null || level.Slots.Length > 0)
                {
                    builder.Unindent();
                    builder.Line($"{skipRest}:");
                    builder.Indent();
                }
                builder.Line($"if (reader.Position != {end}) BoisVersioned.SkipTo(ref reader, {end}, {Literal(level.TypeName)});");
                error = string.Empty;
                return true;
            }

            /// <summary>
            /// Data in today's format: member i is slot i, and the count says how many there are. With versioned base
            /// classes, the type's own slots come first, then each base class's.
            /// </summary>
            private bool TryEmitReadLegacy(ITypeSymbol type, CodeBuilder builder, out string error)
            {
                using var scope = Inlining(type);
                if (!_owner.TryGetVersionedLevel(type, out var level, out error) ||
                    !_owner.TryGetCreationExpression(type, out var creation, out error))
                    return false;

                var slots = level.FlatSlots;
                builder.Line($"var instance = {creation};");
                for (var i = 0; i < slots.Length; i++)
                {
                    builder.Line($"if (count < {i + 1})");
                    builder.Indent();
                    builder.Line("return instance;");
                    builder.Unindent();
                    if (!EmitReadSlot(slots[i], type, "instance", builder, out error))
                        return false;
                }

                builder.Line("return instance;");
                return true;
            }

            /// <summary>
            /// One slot in its own block, so the locals of different slots don't clash. A member is read into the
            /// instance, a reserved slot is skipped by its type.
            /// </summary>
            private bool EmitReadSlot(SlotModel slot, ITypeSymbol type, string instance, CodeBuilder builder, out string error)
            {
                builder.Line("{");
                builder.Indent();
                var ok = slot.Member is not null
                    ? EmitReadMemberInto(slot.Member, instance, builder, out error, type)
                    : TryEmitSkip(slot.ReservedType!, member: true, builder, out error);
                builder.Unindent();
                builder.Line("}");
                return ok;
            }

            /// <summary>
            /// Skips one value of a removed member, by its type. Runs on every read, so it never creates objects or strings.
            /// </summary>
            /// <param name="member">The value is a member, where classes get a has-value byte first.</param>
            private bool TryEmitSkip(ITypeSymbol type, bool member, CodeBuilder builder, out string error)
            {
                error = string.Empty;
                if (_owner.IsUnsupportedType(type))
                {
                    error = _owner.UnsupportedTypeError(type);
                    return false;
                }

                if (_owner.IsSkipContract(type))
                {
                    EmitSkipStatement(builder, "BoisVersioned.SkipContract(ref reader);", member);
                    return true;
                }

                if (_owner.TryGetBasicType(type, out var basicType))
                {
                    builder.Line(_owner.GetSkipStatement(type, basicType));
                    return true;
                }

                if (_owner.IsEnum(type))
                {
                    builder.Line($"_ = {_owner.GetEnumReadExpression(type)};");
                    return true;
                }

                var itemSize = FixedItemSize(type);
                if (itemSize > 0)
                {
                    builder.Line($"BoisVersioned.SkipFixedItems(ref reader, {itemSize});");
                    return true;
                }

                // collections have no has-value byte: null is their count
                var isCollection = type is IArrayTypeSymbol || _owner.TryGetDictionaryInfo(type, out _) ||
                                   _owner.TryGetCollectionInfo(type, out _) || _owner.IsNameValueCollection(type);
                var hasValueByte = !isCollection && (_owner.IsNullableValueType(type) || (member && !type.IsValueType));
                EmitSkipStatement(builder, $"{EnsureSkipFunction(type)}(ref reader);", hasValueByte);
                return true;
            }

            private static void EmitSkipStatement(CodeBuilder builder, string statement, bool hasValueByte)
            {
                if (!hasValueByte)
                {
                    builder.Line(statement);
                    return;
                }

                builder.Line("if (reader.ReadByte() != 0b01000000)");
                builder.Indent();
                builder.Line(statement);
                builder.Unindent();
            }

            private bool TryEmitSkipBody(ITypeSymbol type, CodeBuilder builder, out string error)
            {
                if (type is IArrayTypeSymbol arrayType)
                    return EmitSkipItems(builder, out error, arrayType.ElementType);

                if (_owner.TryGetDictionaryInfo(type, out var dictionaryInfo))
                    return EmitSkipItems(builder, out error, dictionaryInfo.KeyType, dictionaryInfo.ValueType);

                if (_owner.TryGetCollectionInfo(type, out var collectionInfo))
                    return EmitSkipItems(builder, out error, collectionInfo.ElementType);

                if (_owner.IsNameValueCollection(type))
                {
                    var text = _owner.StringType;
                    return EmitSkipItems(builder, out error, text, text);
                }

                if (_owner.IsVersioned(type))
                    return EmitSkipVersioned(type, builder, out error);

                if (!_owner.TryGetMembers(type, out var members, out error))
                    return false;

                if (members.Length > 0 && !_owner.IsExplicitStruct(type))
                {
                    builder.Line("if (BoisNumericSerializers.ReadVarUInt32Nullable(ref reader) is null)");
                    builder.Indent();
                    builder.Line("return;");
                    builder.Unindent();
                }

                foreach (var member in members)
                {
                    if (!TryEmitSkip(member.Type, member: true, builder, out error))
                        return false;
                }

                return true;
            }

            /// <summary>
            /// The byte size of every item of a list, set or array whose items all take the same bytes, so it is jumped
            /// over at once. 0 for other types.
            /// </summary>
            private int FixedItemSize(ITypeSymbol type)
            {
                if (type is IArrayTypeSymbol arrayType)
                    return _owner.GetFixedSize(arrayType.ElementType);

                if (!_owner.TryGetDictionaryInfo(type, out _) && _owner.TryGetCollectionInfo(type, out var collectionInfo))
                    return _owner.GetFixedSize(collectionInfo.ElementType);

                return 0;
            }

            /// <summary>
            /// A count (null for a null collection), then that many items, or keys and values.
            /// </summary>
            private bool EmitSkipItems(CodeBuilder builder, out string error, ITypeSymbol first, ITypeSymbol? second = null)
            {
                // items, or values, that are a nullable struct have their own count, which tells whether item bytes follow.
                // With nullable struct keys, every key and value follows.
                var nullableKeys = second is not null && _owner.IsNullableComplex(first);
                if (nullableKeys)
                    _owner.UsesNullableStructKeys = true;
                var nullableItems = !nullableKeys && _owner.IsNullableComplex(second ?? first);
                builder.Line(nullableKeys
                    ? "var count = BoisNullableItems.ReadKeyedCount(ref reader);"
                    : nullableItems
                        ? "var count = BoisNullableItems.ReadCount(ref reader, out var hasItems);"
                        : "var count = BoisNumericSerializers.ReadVarUInt32Nullable(ref reader);");
                // a list of nullable structs whose items are all null has no item bytes
                builder.Line(nullableItems && second is null ? "if (count is null || !hasItems)" : "if (count is null)");
                builder.Indent();
                builder.Line("return;");
                builder.Unindent();
                builder.Line("var itemCount = BoisPrimitiveReaders.CheckedCount(ref reader, count.Value);");
                builder.Line("for (var i = 0; i < itemCount; i++)");
                builder.Line("{");
                builder.Indent();
                var ok = TryEmitSkip(first, member: false, builder, out error);
                if (ok && second is not null)
                {
                    // a dictionary of nullable structs whose values are all null has only its keys
                    if (nullableItems)
                    {
                        builder.Line("if (hasItems)");
                        builder.Line("{");
                        builder.Indent();
                    }
                    ok = TryEmitSkip(second, member: false, builder, out error);
                    if (nullableItems)
                    {
                        builder.Unindent();
                        builder.Line("}");
                    }
                }
                builder.Unindent();
                builder.Line("}");
                return ok;
            }

            /// <summary>
            /// A versioned object is jumped over by its size. Only data in today's format needs its slots skipped one by one.
            /// </summary>
            private bool EmitSkipVersioned(ITypeSymbol type, CodeBuilder builder, out string error)
            {
                if (!_owner.TryGetVersionedLevel(type, out var level, out error))
                    return false;

                // versioned data is jumped over by its size, base class blocks included. These slots are only for data
                // written before the type became versioned, in that data's member order.
                var slots = level.FlatSlots;
                var allowNull = _owner.IsExplicitStruct(type) ? "false" : "true";
                builder.Line($"var count = BoisVersioned.SkipVersioned(ref reader, {slots.Length}, {allowNull}, {Literal(ContractTypeName(type))});");
                for (var i = 0; i < slots.Length; i++)
                {
                    builder.Line($"if (count < {i + 1})");
                    builder.Indent();
                    builder.Line("return;");
                    builder.Unindent();
                    var slotType = slots[i].Member?.Type ?? slots[i].ReservedType!;
                    if (!TryEmitSkip(slotType, member: true, builder, out error))
                        return false;
                }

                return true;
            }

            #endregion

            private void EmitReadNestedArray(IArrayTypeSymbol arrayType, string target, string localName, CodeBuilder builder)
            {
                var countName = localName + "Count";
                builder.Line($"var {countName} = {ReadCountExpression(arrayType.ElementType, out var hasItems)};");
                builder.Line($"if ({countName} is null)");
                builder.Indent();
                builder.Line($"{target} = null!;");
                builder.Unindent();
                builder.Line("else");
                builder.Line("{");
                builder.Indent();
                EmitArrayReadLoop(arrayType, localName, countName + ".Value", builder, hasItems);
                builder.Line($"{target} = {localName};");
                builder.Unindent();
                builder.Line("}");
            }

            /// <summary>
            /// Emits the array allocation and the element loop. The count comes from untrusted data, so it is
            /// validated before allocating.
            /// </summary>
            private void EmitArrayReadLoop(IArrayTypeSymbol arrayType, string localName, string countExpression, CodeBuilder builder, string? hasItems)
            {
                builder.Line($"var {localName} = new {TypeName(arrayType.ElementType)}[BoisPrimitiveReaders.CheckedCount(ref reader, {countExpression})];");
                builder.Line($"for (var i = 0; i < {localName}.Length; i++)");
                builder.Line("{");
                builder.Indent();
                builder.Line($"{localName}[i] = {GetReadItemExpression(arrayType.ElementType, hasItems)};");
                builder.Unindent();
                builder.Line("}");
            }

            private void EmitReadNestedCollection(CollectionInfo collectionInfo, string target, string localName, CodeBuilder builder)
            {
                var countName = localName + "Count";
                builder.Line($"var {countName} = {ReadCountExpression(collectionInfo.ElementType, out var hasItems)};");
                builder.Line($"if ({countName} is null)");
                builder.Indent();
                builder.Line($"{target} = null!;");
                builder.Unindent();
                builder.Line("else");
                builder.Line("{");
                builder.Indent();
                builder.Line($"var {localName} = {GetCreationExpressionOrThrow(collectionInfo.Type)};");
                EmitReadIntoCollectionBody(collectionInfo, localName, countName + ".Value", builder, hasItems);
                builder.Line($"{target} = {localName};");
                builder.Unindent();
                builder.Line("}");
            }

            private void EmitReadNestedDictionary(DictionaryInfo dictionaryInfo, string target, string localName, CodeBuilder builder)
            {
                var countName = localName + "Count";
                builder.Line($"var {countName} = {ReadDictionaryCountExpression(dictionaryInfo, out var hasItems)};");
                builder.Line($"if ({countName} is null)");
                builder.Indent();
                builder.Line($"{target} = null!;");
                builder.Unindent();
                builder.Line("else");
                builder.Line("{");
                builder.Indent();
                builder.Line($"var {localName} = {GetCreationExpressionOrThrow(dictionaryInfo.Type)};");
                EmitReadIntoDictionaryBody(dictionaryInfo, localName, countName + ".Value", builder, hasItems);
                builder.Line($"{target} = {localName};");
                builder.Unindent();
                builder.Line("}");
            }

            private void EmitReadNestedNameValue(string target, string localName, CodeBuilder builder)
            {
                var countName = localName + "Count";
                builder.Line($"var {countName} = BoisNumericSerializers.ReadVarUInt32Nullable(ref reader);");
                builder.Line($"if ({countName} is null)");
                builder.Indent();
                builder.Line($"{target} = null!;");
                builder.Unindent();
                builder.Line("else");
                builder.Line("{");
                builder.Indent();
                builder.Line($"var {localName} = new global::System.Collections.Specialized.NameValueCollection();");
                EmitReadIntoNameValueBody(localName, countName + ".Value", builder);
                builder.Line($"{target} = {localName};");
                builder.Unindent();
                builder.Line("}");
            }

            private string GetCreationExpressionOrThrow(ITypeSymbol type)
            {
                if (_owner.TryGetCreationExpression(type, out var expression, out var error))
                    return expression;

                throw new global::System.InvalidOperationException(error);
            }

            private bool EmitWriteArray(IArrayTypeSymbol arrayType, CodeBuilder builder, out string error, bool suppressNullCheck = false)
                => EmitWriteNestedArray(arrayType, "value", builder, out error, suppressNullCheck);

            private bool EmitWriteNestedArray(IArrayTypeSymbol arrayType, string expression, CodeBuilder builder, out string error, bool suppressNullCheck = false)
            {
                if (!suppressNullCheck)
                {
                    builder.Line($"if ({expression} is null)");
                    builder.Line("{");
                    builder.Indent();
                    builder.Line("BoisPrimitiveWriters.WriteNullValue(ref writer);");
                    builder.Unindent();
                    builder.Line("}");
                    builder.Line("else");
                    builder.Line("{");
                    builder.Indent();
                }
                EmitWriteCountAndItems(expression, $"(uint){expression}.Length", null, arrayType.ElementType, builder);
                if (!suppressNullCheck)
                {
                    builder.Unindent();
                    builder.Line("}");
                }
                error = string.Empty;
                return true;
            }

            private bool EmitReadArray(IArrayTypeSymbol arrayType, CodeBuilder builder, out string error, bool setupEncoding = false, bool emitEncodingSetup = true)
            {
                builder.Line($"var itemCount = {ReadCountExpression(arrayType.ElementType, out var hasItems)};");
                builder.Line("if (itemCount is null)");
                builder.Indent();
                builder.Line("return null!;");
                builder.Unindent();
                if (setupEncoding && emitEncodingSetup)
                    EmitReaderEncodingSetup(builder);
                EmitArrayReadLoop(arrayType, "items", "itemCount.Value", builder, hasItems);
                builder.Line("return items;");
                error = string.Empty;
                return true;
            }

            private bool EmitWriteCollection(CollectionInfo collectionInfo, CodeBuilder builder, out string error, bool suppressNullCheck = false)
                => EmitWriteNestedCollection(collectionInfo, "value", builder, out error, suppressNullCheck);

            private bool EmitWriteNestedCollection(CollectionInfo collectionInfo, string expression, CodeBuilder builder, out string error, bool suppressNullCheck = false)
            {
                if (!suppressNullCheck)
                {
                    builder.Line($"if ({expression} is null)");
                    builder.Line("{");
                    builder.Indent();
                    builder.Line("BoisPrimitiveWriters.WriteNullValue(ref writer);");
                    builder.Unindent();
                    builder.Line("}");
                    builder.Line("else");
                    builder.Line("{");
                    builder.Indent();
                }
                EmitWriteCountAndItems(expression, $"(uint){expression}.Count", null, collectionInfo.ElementType, builder);
                if (!suppressNullCheck)
                {
                    builder.Unindent();
                    builder.Line("}");
                }
                error = string.Empty;
                return true;
            }

            private bool EmitReadCollection(ITypeSymbol type, CollectionInfo collectionInfo, CodeBuilder builder, out string error, bool setupEncoding = false, bool emitEncodingSetup = true)
            {
                if (!_owner.TryGetCreationExpression(type, out var create, out error))
                    return false;
                builder.Line($"var itemCount = {ReadCountExpression(collectionInfo.ElementType, out var hasItems)};");
                builder.Line("if (itemCount is null)");
                builder.Indent();
                builder.Line("return null!;");
                builder.Unindent();
                if (setupEncoding && emitEncodingSetup)
                    EmitReaderEncodingSetup(builder);
                builder.Line($"var items = {create};");
                EmitReadIntoCollectionBody(collectionInfo, "items", "itemCount.Value", builder, hasItems);
                builder.Line("return items;");
                error = string.Empty;
                return true;
            }

            private void EmitReadIntoCollection(CollectionInfo collectionInfo, string target, CodeBuilder builder)
            {
                builder.Line($"var itemCount = {ReadCountExpression(collectionInfo.ElementType, out var hasItems)};");
                builder.Line("if (itemCount is not null)");
                builder.Line("{");
                builder.Indent();
                EmitReadIntoCollectionBody(collectionInfo, target, "itemCount.Value", builder, hasItems);
                builder.Unindent();
                builder.Line("}");
            }

            private void EmitReadIntoCollectionBody(CollectionInfo collectionInfo, string target, string countExpression, CodeBuilder builder, string? hasItems)
            {
                // the count is untrusted and items might take no space in the data (empty structs)
                builder.Line($"BoisPrimitiveReaders.CheckedCount(ref reader, {countExpression});");

                builder.Line($"for (var i = 0; i < {countExpression}; i++)");
                builder.Line("{");
                builder.Indent();
                builder.Line($"{target}.Add({GetReadItemExpression(collectionInfo.ElementType, hasItems)});");
                builder.Unindent();
                builder.Line("}");
            }

            private bool EmitWriteDictionary(DictionaryInfo dictionaryInfo, CodeBuilder builder, out string error, bool suppressNullCheck = false)
                => EmitWriteNestedDictionary(dictionaryInfo, "value", builder, out error, suppressNullCheck);

            private bool EmitWriteNestedDictionary(DictionaryInfo dictionaryInfo, string expression, CodeBuilder builder, out string error, bool suppressNullCheck = false)
            {
                if (!suppressNullCheck)
                {
                    builder.Line($"if ({expression} is null)");
                    builder.Line("{");
                    builder.Indent();
                    builder.Line("BoisPrimitiveWriters.WriteNullValue(ref writer);");
                    builder.Unindent();
                    builder.Line("}");
                    builder.Line("else");
                    builder.Line("{");
                    builder.Indent();
                }
                EmitWriteCountAndItems(expression, $"(uint){expression}.Count", dictionaryInfo.KeyType, dictionaryInfo.ValueType, builder);
                if (!suppressNullCheck)
                {
                    builder.Unindent();
                    builder.Line("}");
                }
                error = string.Empty;
                return true;
            }

            /// <summary>
            /// The count, then the items, or keys and values when <paramref name="keyType"/> is given. Items, or values,
            /// that are a nullable struct that is not a basic type use their own count when one has a value, and each is
            /// written as a nullable struct member. When none has a value, today's bytes are written: the count, and
            /// for a dictionary its keys.
            /// </summary>
            private void EmitWriteCountAndItems(string expression, string count, ITypeSymbol? keyType, ITypeSymbol itemType, CodeBuilder builder)
            {
                var item = keyType is null ? "item" : "item.Value";
                if (keyType is not null && _owner.IsNullableComplex(keyType))
                {
                    _owner.UsesNullableStructKeys = true;
                    // nullable struct keys always have a value: every entry in the new format, key and value
                    builder.Line($"BoisNullableItems.WriteKeyedCount(ref writer, {count});");
                    builder.Line($"foreach (var item in {expression})");
                    builder.Line("{");
                    builder.Indent();
                    builder.Line(NullableItemStatement(keyType, "item.Key"));
                    builder.Line(_owner.IsNullableComplex(itemType) ? NullableItemStatement(itemType, item) : GetWriteElementStatement(itemType, item));
                    builder.Unindent();
                    builder.Line("}");
                    return;
                }

                if (!_owner.IsNullableComplex(itemType))
                {
                    builder.Line($"BoisNumericSerializers.WriteUIntNullableMemberCount(ref writer, {count});");
                    EmitWriteItemsLoop(expression, keyType, builder, GetWriteElementStatement(itemType, item));
                    return;
                }

                var anyValue = $"anyValue{_id++}";
                builder.Line($"var {anyValue} = false;");
                builder.Line($"foreach (var item in {expression})");
                builder.Line("{");
                builder.Indent();
                builder.Line($"if ({item}.HasValue)");
                builder.Line("{");
                builder.Indent();
                builder.Line($"{anyValue} = true;");
                builder.Line("break;");
                builder.Unindent();
                builder.Line("}");
                builder.Unindent();
                builder.Line("}");

                // every item is null: today's count and no item bytes. A dictionary still writes its keys.
                builder.Line($"if (!{anyValue})");
                builder.Line("{");
                builder.Indent();
                builder.Line($"BoisNumericSerializers.WriteUIntNullableMemberCount(ref writer, {count});");
                if (keyType is not null)
                {
                    builder.Line($"foreach (var item in {expression})");
                    builder.Indent();
                    builder.Line(GetWriteElementStatement(keyType, "item.Key"));
                    builder.Unindent();
                }
                builder.Unindent();
                builder.Line("}");
                builder.Line("else");
                builder.Line("{");
                builder.Indent();
                builder.Line($"BoisNullableItems.WriteCount(ref writer, {count});");
                EmitWriteItemsLoop(expression, keyType, builder, NullableItemStatement(itemType, item));
                builder.Unindent();
                builder.Line("}");
            }

            /// <summary>A nullable struct item, value or key, as a nullable struct member: 0x40 when null, otherwise a 0 byte, then the struct.</summary>
            private string NullableItemStatement(ITypeSymbol type, string expression)
            {
                var local = $"nullable{_id++}";
                return $"if ({expression} is {{ }} {local}) {{ writer.Write((byte)0); {EnsureWriteFunction(type)}(ref writer, {local}, encoding); }} " +
                       "else BoisPrimitiveWriters.WriteNullValue(ref writer);";
            }

            private void EmitWriteItemsLoop(string expression, ITypeSymbol? keyType, CodeBuilder builder, string itemStatement)
            {
                builder.Line($"foreach (var item in {expression})");
                builder.Line("{");
                builder.Indent();
                if (keyType is not null)
                    builder.Line(GetWriteElementStatement(keyType, "item.Key"));
                builder.Line(itemStatement);
                builder.Unindent();
                builder.Line("}");
            }

            private bool EmitReadDictionary(ITypeSymbol type, DictionaryInfo dictionaryInfo, CodeBuilder builder, out string error, bool setupEncoding = false, bool emitEncodingSetup = true)
            {
                if (!_owner.TryGetCreationExpression(type, out var create, out error))
                    return false;
                builder.Line($"var itemCount = {ReadDictionaryCountExpression(dictionaryInfo, out var hasItems)};");
                builder.Line("if (itemCount is null)");
                builder.Indent();
                builder.Line("return null!;");
                builder.Unindent();
                if (setupEncoding && emitEncodingSetup)
                    EmitReaderEncodingSetup(builder);
                builder.Line($"var items = {create};");
                EmitReadIntoDictionaryBody(dictionaryInfo, "items", "itemCount.Value", builder, hasItems);
                builder.Line("return items;");
                error = string.Empty;
                return true;
            }

            private void EmitReadIntoDictionary(DictionaryInfo dictionaryInfo, string target, CodeBuilder builder)
            {
                builder.Line($"var itemCount = {ReadDictionaryCountExpression(dictionaryInfo, out var hasItems)};");
                builder.Line("if (itemCount is not null)");
                builder.Line("{");
                builder.Indent();
                EmitReadIntoDictionaryBody(dictionaryInfo, target, "itemCount.Value", builder, hasItems);
                builder.Unindent();
                builder.Line("}");
            }

            private void EmitReadIntoDictionaryBody(DictionaryInfo dictionaryInfo, string target, string countExpression, CodeBuilder builder, string? hasItems)
            {
                builder.Line($"for (var i = 0; i < {countExpression}; i++)");
                builder.Line("{");
                builder.Indent();
                if (_owner.IsNullableComplex(dictionaryInfo.KeyType))
                {
                    // a nullable struct key: a 0 byte, then the struct. It can't be null.
                    builder.Line("BoisNullableItems.ReadKeyPrefix(ref reader);");
                    builder.Line($"var key = ({TypeName(dictionaryInfo.KeyType)}){EnsureReadFunction(dictionaryInfo.KeyType)}(ref reader, encoding);");
                }
                else
                {
                    builder.Line($"var key = {GetReadValueExpression(dictionaryInfo.KeyType)};");
                }
                builder.Line($"var value = {GetReadItemExpression(dictionaryInfo.ValueType, hasItems)};");
                builder.Line($"{target}.Add(key, value);");
                builder.Unindent();
                builder.Line("}");
            }

            private bool EmitWriteNameValueCollection(CodeBuilder builder, out string error, bool suppressNullCheck = false)
                => EmitWriteNestedNameValue("value", builder, out error, suppressNullCheck);

            private bool EmitWriteNestedNameValue(string expression, CodeBuilder builder, out string error, bool suppressNullCheck = false)
            {
                if (!suppressNullCheck)
                {
                    builder.MultiLine($$"""
                    if ({{expression}} is null)
                    {
                        BoisPrimitiveWriters.WriteNullValue(ref writer);
                    }
                    else
                    {
                    """);
                    builder.Indent();
                }
                builder.Line($"BoisNumericSerializers.WriteUIntNullableMemberCount(ref writer, (uint){expression}.Count);");
                builder.Line($"foreach (var key in {expression}.AllKeys)");
                builder.Line("{");
                builder.Indent();
                builder.Line("BoisPrimitiveWriters.WriteValue(ref writer, key, encoding);");
                builder.Line($"BoisPrimitiveWriters.WriteValue(ref writer, {expression}[key], encoding);");
                builder.Unindent();
                builder.Line("}");
                if (!suppressNullCheck)
                {
                    builder.Unindent();
                    builder.Line("}");
                }
                error = string.Empty;
                return true;
            }

            private bool EmitReadNameValueCollection(ITypeSymbol type, CodeBuilder builder, out string error, bool setupEncoding = false, bool emitEncodingSetup = true)
            {
                if (!_owner.TryGetCreationExpression(type, out var create, out error))
                    return false;
                builder.Line("var itemCount = BoisNumericSerializers.ReadVarUInt32Nullable(ref reader);");
                builder.Line("if (itemCount is null)");
                builder.Indent();
                builder.Line("return null!;");
                builder.Unindent();
                if (setupEncoding && emitEncodingSetup)
                    EmitReaderEncodingSetup(builder);
                builder.Line($"var items = {create};");
                EmitReadIntoNameValueBody("items", "itemCount.Value", builder);
                builder.Line("return items;");
                error = string.Empty;
                return true;
            }

            private void EmitReadIntoNameValue(string target, CodeBuilder builder)
            {
                builder.Line("var itemCount = BoisNumericSerializers.ReadVarUInt32Nullable(ref reader);");
                builder.Line("if (itemCount is not null)");
                builder.Line("{");
                builder.Indent();
                EmitReadIntoNameValueBody(target, "itemCount.Value", builder);
                builder.Unindent();
                builder.Line("}");
            }

            private void EmitReadIntoNameValueBody(string target, string countExpression, CodeBuilder builder)
            {
                builder.Line($"for (var i = 0; i < {countExpression}; i++)");
                builder.Line("{");
                builder.Indent();
                builder.Line("var key = BoisPrimitiveReaders.ReadString(ref reader, encoding);");
                builder.Line("var value = BoisPrimitiveReaders.ReadString(ref reader, encoding);");
                builder.Line($"{target}.Add(key, value);");
                builder.Unindent();
                builder.Line("}");
            }

            private string GetWriteElementStatement(ITypeSymbol type, string expression)
            {
                if (_owner.TryGetBasicType(type, out var basicType))
                    return _owner.GetWriteStatement(type, basicType, expression);
                if (_owner.IsEnum(type))
                    return _owner.GetEnumWriteStatement(type, expression);
                return $"{EnsureWriteFunction(type)}(ref writer, {expression}, encoding);";
            }

            /// <summary>
            /// Reads the count of a list, set, array or dictionary. Items, or values, that are a nullable struct that is not
            /// a basic type have their own count, which tells whether item bytes follow: <paramref name="hasItems"/> names
            /// that flag, null for other items.
            /// </summary>
            private string ReadCountExpression(ITypeSymbol itemType, out string? hasItems)
            {
                if (!_owner.IsNullableComplex(itemType))
                {
                    hasItems = null;
                    return "BoisNumericSerializers.ReadVarUInt32Nullable(ref reader)";
                }

                hasItems = $"hasItems{_id++}";
                return $"BoisNullableItems.ReadCount(ref reader, out var {hasItems})";
            }

            /// <summary>
            /// <see cref="ReadCountExpression"/> for a dictionary. With nullable struct keys every key and value follows,
            /// so <paramref name="hasItems"/> is <c>true</c> for nullable struct values.
            /// </summary>
            private string ReadDictionaryCountExpression(DictionaryInfo dictionaryInfo, out string? hasItems)
            {
                if (!_owner.IsNullableComplex(dictionaryInfo.KeyType))
                    return ReadCountExpression(dictionaryInfo.ValueType, out hasItems);

                _owner.UsesNullableStructKeys = true;
                hasItems = _owner.IsNullableComplex(dictionaryInfo.ValueType) ? "true" : null;
                return "BoisNullableItems.ReadKeyedCount(ref reader)";
            }

            /// <summary>
            /// Reads an item, or a value, of a collection. See <see cref="ReadCountExpression"/>: an item that is a nullable
            /// struct is null when the data has no item bytes or the item is 0x40, otherwise a 0 byte then the struct.
            /// </summary>
            private string GetReadItemExpression(ITypeSymbol type, string? hasItems)
            {
                if (hasItems is null)
                    return GetReadValueExpression(type);

                var condition = hasItems == "true" ? string.Empty : $"!{hasItems} || ";
                return $"{condition}reader.ReadByte() == 0b01000000 ? null : ({TypeName(type)}){EnsureReadFunction(type)}(ref reader, encoding)";
            }

            private string GetReadValueExpression(ITypeSymbol type)
            {
                if (_owner.TryGetBasicType(type, out var basicType))
                    return _owner.GetReadExpression(type, basicType);
                if (_owner.IsEnum(type))
                    return _owner.GetEnumReadExpression(type);
                return $"{EnsureReadFunction(type)}(ref reader, encoding)";
            }

            private string BuildSignature(IMethodSymbol method)
            {
                var access = method.DeclaredAccessibility switch
                {
                    Accessibility.Public => "public ",
                    Accessibility.Internal => "internal ",
                    _ => string.Empty
                };
                var returnType = method.ReturnsVoid ? "void" : TypeName(method.ReturnType);
                var parameters = string.Join(", ", method.Parameters.Select(static p => $"{GetRefKindPrefix(p.RefKind)}{p.Type.ToDisplayString(QualifiedTypeFormat)} {Escape(p.Name)}"));
                return $"{access}static partial {returnType} {method.Name}({parameters})";
            }

            private static string GetRefKindPrefix(RefKind refKind)
                => refKind switch
                {
                    RefKind.Ref => "ref ",
                    RefKind.Out => "out ",
                    RefKind.In => "in ",
                    _ => string.Empty
                };

            private static string Escape(string value) => SyntaxFacts.GetKeywordKind(value) != SyntaxKind.None ? "@" + value : value;

            private string TypeName(ITypeSymbol type) => type.ToDisplayString(QualifiedTypeFormat);
        }

        /// <summary>
        /// Reports a method that can't be generated. The method body throws instead. An error from a broken versioned
        /// rule is not reported again: its BOISGEN003 errors already fail the build.
        /// </summary>
        public void Report(Location? location, string message)
        {
            if (!_versionedErrors.Contains(message))
                _report(Diagnostic.Create(UnsupportedType, location, message));
        }

        public string TypeKey(ITypeSymbol type) => type.ToDisplayString(QualifiedTypeFormat);

        public ITypeSymbol LocalFunctionType(ITypeSymbol type) => Bare(type).WithNullableAnnotation(NullableAnnotation.NotAnnotated);

        public bool ValidateRootType(ITypeSymbol type, out string error)
        {
            if (IsUnsupportedType(type))
            {
                error = UnsupportedTypeError(type);
                return false;
            }
            if (IsNullableComplex(type))
            {
                error = $"Nullable complex type '{type.ToDisplayString()}' is not supported by the BOIS source generator.";
                return false;
            }
            error = string.Empty;
            return true;
        }

        private static ContractOptions ReadContractOptions(ITypeSymbol type)
        {
            var readFields = true;
            var readProps = true;
            AttributeData? contract = null;
            var versioned = false;
            var hasReservation = false;
            foreach (var attribute in type.GetAttributes())
            {
                var attributeName = attribute.AttributeClass?.ToDisplayString();
                if (attributeName == ReservedAttributeName)
                {
                    hasReservation = true;
                    continue;
                }
                if (contract is null && attributeName == "Salar.Bois.CodeGen.BoisContractAttribute")
                {
                    contract = attribute;
                    if (attribute.ConstructorArguments.Length == 2)
                    {
                        readFields = attribute.ConstructorArguments[0].Value as bool? ?? true;
                        readProps = attribute.ConstructorArguments[1].Value as bool? ?? true;
                    }
                    readFields = ReadNamedBool(attribute, "Fields", readFields);
                    readProps = ReadNamedBool(attribute, "Properties", readProps);
                    versioned = ReadNamedBool(attribute, "Versioned", false);
                }
            }

            return new ContractOptions(contract, readFields, readProps, versioned, hasReservation);
        }

        public bool IsVersioned(ITypeSymbol type) => ReadContractOptions(Bare(type)).Versioned;

        /// <summary><c>typeof(BoisSkip.Contract)</c> in a reservation: a removed versioned class.</summary>
        public bool IsSkipContract(ITypeSymbol type) => type.ToDisplayString() == SkipContractName;

        public string UnsupportedTypeError(ITypeSymbol type)
            => $"Type '{type.ToDisplayString()}' (DataTable/DataSet) is not supported by the BOIS source generator. " +
               "Use the runtime serializer instead.";

        public bool TryGetMembers(ITypeSymbol type, out ImmutableArray<MemberModel> members, out string error)
        {
            error = string.Empty;
            var ordered = new List<MemberModel>();
            var options = ReadContractOptions(type);
            var readFields = options.ReadFields;
            var readProps = options.ReadProps;

            if (options.Versioned)
            {
                if (!TryGetVersionedLevel(type, options, out var level, out error))
                {
                    members = ImmutableArray<MemberModel>.Empty;
                    return false;
                }

                members = level.FlatSlots.Where(static slot => slot.Member is not null).Select(static slot => slot.Member!).ToImmutableArray();
                return true;
            }

            if (options.HasReservation)
            {
                error = VersionedContractRules.ReservedOnNonVersionedType(ContractTypeName(type));
                ReportVersionedProblems(type, [new VersionedProblem(error, null)], type.Locations.FirstOrDefault());
                _versionedErrors.Add(error);
                members = ImmutableArray<MemberModel>.Empty;
                return false;
            }

            // fields first, then properties, as the runtime serializer inserts them
            foreach (var symbol in ListRuntimeMembers(type, readFields, readProps))
            {
                var (included, index) = ReadMemberOptions(symbol);
                if (!included)
                    continue;
                var memberType = symbol is IFieldSymbol field ? field.Type : ((IPropertySymbol)symbol).Type;
                Insert(ordered, new MemberModel(symbol, memberType, index) { Access = GetAccessors(symbol) });
            }

            members = ordered.ToImmutableArray();
            return true;
        }

        /// <summary>
        /// The members the runtime serializer lists with reflection: <c>GetFields(Public | Instance)</c>, then
        /// <c>GetProperties(Public | Instance)</c> where <c>CanWrite</c>. Both list the type's own members first, then
        /// each base class's, in declaration order. Hidden fields stay listed. A property hides a base class property
        /// with the same name and type. Reflection doesn't see the private accessors of a base class's property.
        /// </summary>
        private static List<ISymbol> ListRuntimeMembers(ITypeSymbol type, bool readFields, bool readProps)
        {
            var levels = new List<INamedTypeSymbol>();
            for (var current = type as INamedTypeSymbol;
                 current is not null && current.SpecialType is not (SpecialType.System_Object or SpecialType.System_ValueType);
                 current = current.BaseType)
                levels.Add(current);

            var members = new List<ISymbol>();
            if (readFields)
            {
                foreach (var level in levels)
                {
                    foreach (var field in level.GetMembers().OfType<IFieldSymbol>())
                    {
                        if (field.IsStatic || field.IsConst || field.IsImplicitlyDeclared || field.DeclaredAccessibility != Accessibility.Public)
                            continue;
                        // a named tuple element is the same field as its ItemN
                        if (field.CorrespondingTupleField is { } tupleField && !SymbolEqualityComparer.Default.Equals(tupleField, field))
                            continue;
                        members.Add(field);
                    }
                }
            }

            if (readProps)
            {
                var seen = new List<IPropertySymbol>();
                for (var i = 0; i < levels.Count; i++)
                {
                    foreach (var property in levels[i].GetMembers().OfType<IPropertySymbol>())
                    {
                        if (property.IsStatic || property.IsIndexer || property.ExplicitInterfaceImplementations.Length > 0)
                            continue;

                        var getter = SeenAccessor(property.GetMethod, inherited: i > 0);
                        var setter = SeenAccessor(property.SetMethod, inherited: i > 0);
                        // a base class property with only private accessors is not seen, and hides nothing
                        if (getter is null && setter is null)
                            continue;
                        if (seen.Any(x => x.Name == property.Name && SymbolEqualityComparer.Default.Equals(x.Type, property.Type)))
                            continue;
                        seen.Add(property);

                        // a set-only property is skipped; the runtime serializer can't build a writer for it
                        if (property.GetMethod is null)
                            continue;

                        if (setter is not null &&
                            (getter?.DeclaredAccessibility == Accessibility.Public || setter.DeclaredAccessibility == Accessibility.Public))
                            members.Add(property);
                    }
                }
            }

            return members;
        }

        private static IMethodSymbol? SeenAccessor(IMethodSymbol? accessor, bool inherited)
            => inherited && accessor?.DeclaredAccessibility == Accessibility.Private ? null : accessor;

        private bool IsAccessible(ISymbol symbol) => _compilation.IsSymbolAccessibleWithin(symbol, _containingType);

        /// <summary>
        /// How the generated code reads and sets a member: directly, or through an <c>UnsafeAccessor</c> when the getter,
        /// the setter or the field can't be used from the generated class (a non-public or init-only accessor, a
        /// readonly field). Reports the member when there is no way.
        /// </summary>
        private MemberAccessors GetAccessors(ISymbol symbol)
        {
            var byRef = symbol.ContainingType.IsValueType;
            string? read = null, write = null;
            bool readOk = true, writeOk = true, writeIsRef = false;
            string part;

            if (symbol is IFieldSymbol field)
            {
                var accessible = IsAccessible(field);
                if (accessible && !field.IsReadOnly)
                    return MemberAccessors.Direct;

                part = field.IsReadOnly ? "readonly field" : "field";
                write = AddAccessor(field, AccessorKind.Field);
                writeOk = write is not null;
                writeIsRef = true;
                if (!accessible)
                {
                    read = write;
                    readOk = writeOk;
                }
            }
            else
            {
                var property = (IPropertySymbol)symbol;
                var getter = property.GetMethod;
                var setter = property.SetMethod!;
                var getDirect = getter is not null && IsAccessible(getter);
                var setDirect = IsAccessible(setter) && !setter.IsInitOnly;
                if (getDirect && setDirect)
                    return MemberAccessors.Direct;

                part = !getDirect ? "getter" : setter.IsInitOnly ? "init-only setter" : "setter";
                if (!getDirect)
                {
                    read = getter is null ? null : AddAccessor(property, AccessorKind.Get);
                    readOk = read is not null;
                }
                if (!setDirect)
                {
                    write = AddAccessor(property, AccessorKind.Set);
                    writeOk = write is not null;
                }
            }

            string? unreachable = null;
            if (!readOk || !writeOk)
            {
                unreachable = $"Member '{ContractTypeName(symbol.ContainingType)}.{symbol.Name}' is serialized by BoisSerializer, " +
                              $"but the generated code can't reach its {part} on this target framework. " +
                              "Make it public or exclude it with [BoisMember(false)].";
                if (_reportedMembers.Add(symbol.OriginalDefinition.ToDisplayString(MemberKeyFormat)))
                {
                    var location = symbol.Locations.FirstOrDefault(static x => x.IsInSource) ?? _containingType.Locations.FirstOrDefault();
                    _report(Diagnostic.Create(UnreachableMember, location, unreachable));
                }
            }

            return new MemberAccessors(read, write, writeIsRef, byRef, unreachable);
        }

        /// <summary>
        /// Adds an <c>UnsafeAccessor</c> for the getter, the setter or the field of a member, and gives the name to call.
        /// Null when the target framework has no way: no <c>UnsafeAccessorAttribute</c> (before .NET 8), or a member
        /// of a generic type (before .NET 9).
        /// </summary>
        private string? AddAccessor(ISymbol member, AccessorKind kind)
        {
            var declaringType = member.ContainingType;
            // accessors in a generic class must match the target's type parameters, so a generic containing type can't have them
            if (!_hasUnsafeAccessor || IsGenericChain(_containingType) || !IsAccessible(declaringType))
                return null;

            var generic = IsGenericChain(declaringType);
            if (generic && !_hasGenericUnsafeAccessor)
                return null;

            // a member of a generic type is reached through a generic class with the type's type parameters
            var definition = generic ? member.OriginalDefinition : member;
            var className = _accessorClassName;
            var lines = _accessorLines;
            if (generic)
            {
                var definitionType = declaringType.OriginalDefinition;
                var classKey = TypeKey(definitionType);
                if (!_genericAccessorClasses.TryGetValue(classKey, out var accessorClass))
                {
                    var parameters = ChainTypeArguments(definitionType).Select(static x => x.Name).ToList();
                    if (parameters.Distinct(StringComparer.Ordinal).Count() != parameters.Count)
                        return null;
                    accessorClass = new GenericAccessorClass($"G{_genericAccessorClasses.Count}", string.Join(", ", parameters), []);
                    _genericAccessorClasses.Add(classKey, accessorClass);
                }

                var typeArguments = string.Join(", ", ChainTypeArguments(declaringType).Select(static x => x.ToDisplayString(QualifiedTypeFormat)));
                className += $".{accessorClass.Name}<{typeArguments}>";
                lines = accessorClass.Lines;
            }

            var key = kind + ":" + definition.ToDisplayString(MemberKeyFormat);
            if (!_accessorNames.TryGetValue(key, out var name))
            {
                name = $"{kind}{_accessorNames.Count}_{member.Name}";
                _accessorNames.Add(key, name);

                var ownerType = definition.ContainingType;
                var instance = $"{(ownerType.IsValueType ? "ref " : string.Empty)}{ownerType.ToDisplayString(QualifiedTypeFormat)} instance";
                if (definition is IFieldSymbol field)
                {
                    lines.Add($"[global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.Field, Name = {Literal(field.MetadataName)})]");
                    lines.Add($"internal static extern ref {field.Type.ToDisplayString(QualifiedTypeFormat)} {name}({instance});");
                }
                else
                {
                    var property = (IPropertySymbol)definition;
                    var propertyType = property.Type.ToDisplayString(QualifiedTypeFormat);
                    var accessor = kind == AccessorKind.Get ? property.GetMethod! : property.SetMethod!;
                    lines.Add($"[global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.Method, Name = {Literal(accessor.MetadataName)})]");
                    lines.Add(kind == AccessorKind.Get
                        ? $"internal static extern {propertyType} {name}({instance});"
                        : $"internal static extern void {name}({instance}, {propertyType} value);");
                }
            }

            return $"{className}.{name}";
        }

        private static bool IsGenericChain(INamedTypeSymbol type)
        {
            for (var current = type; current is not null; current = current.ContainingType)
            {
                if (current.TypeArguments.Length > 0)
                    return true;
            }
            return false;
        }

        /// <summary>The type arguments of a type and the types it is nested in, outermost first.</summary>
        private static List<ITypeSymbol> ChainTypeArguments(INamedTypeSymbol type)
        {
            var chain = new List<INamedTypeSymbol>();
            for (var current = type; current is not null; current = current.ContainingType)
                chain.Add(current);
            chain.Reverse();
            return chain.SelectMany(static x => x.TypeArguments).ToList();
        }

        /// <summary>The accessors, in a class of their own inside the containing type.</summary>
        private void EmitAccessors(CodeBuilder builder)
        {
            if (_accessorLines.Count == 0 && _genericAccessorClasses.Count == 0)
                return;

            builder.Line($"private static class {_accessorClassName}");
            builder.Line("{");
            builder.Indent();
            foreach (var line in _accessorLines)
                builder.Line(line);

            foreach (var accessorClass in _genericAccessorClasses.Values)
            {
                builder.Line($"internal static class {accessorClass.Name}<{accessorClass.Parameters}>");
                builder.Line("{");
                builder.Indent();
                foreach (var line in accessorClass.Lines)
                    builder.Line(line);
                builder.Unindent();
                builder.Line("}");
            }

            builder.Unindent();
            builder.Line("}");
        }

        private const string ReservedAttributeName = "Salar.Bois.CodeGen.BoisReservedAttribute";
        private const string SkipContractName = "Salar.Bois.CodeGen.BoisSkip.Contract";

        private static readonly SymbolDisplayFormat ContractTypeNameFormat = new(
            typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypes,
            genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
            miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes);

        /// <summary>
        /// The same short name the runtime serializer uses in <c>BoisContractInfo</c>, e.g. <c>List&lt;int?&gt;</c>.
        /// </summary>
        private static string ContractTypeName(ITypeSymbol type)
            => type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(ContractTypeNameFormat);

        /// <summary>
        /// The slots of a versioned type, in slot order, linked to the slots of its versioned base classes: each slot's
        /// member, or the type of its reservation.
        /// </summary>
        public bool TryGetVersionedLevel(ITypeSymbol type, out LevelModel level, out string error)
            => TryGetVersionedLevel(type, ReadContractOptions(type), out level, out error);

        /// <summary>
        /// Whether the type, or anything it contains, is versioned. Such roots need the writer and reader that support it.
        /// Reserved slots don't matter: they are only in versioned types, which are found first.
        /// </summary>
        public bool ContainsVersioned(ITypeSymbol type) => ContainsVersioned(type, new HashSet<string>(StringComparer.Ordinal));

        private bool ContainsVersioned(ITypeSymbol type, HashSet<string> visited)
        {
            if (!visited.Add(TypeKey(type)) || TryGetBasicType(type, out _) || IsEnum(type) || IsUnsupportedType(type))
                return false;

            if (type is IArrayTypeSymbol arrayType)
                return ContainsVersioned(arrayType.ElementType, visited);
            if (TryGetDictionaryInfo(type, out var dictionaryInfo))
                return ContainsVersioned(dictionaryInfo.KeyType, visited) || ContainsVersioned(dictionaryInfo.ValueType, visited);
            if (TryGetCollectionInfo(type, out var collectionInfo))
                return ContainsVersioned(collectionInfo.ElementType, visited);
            if (IsNameValueCollection(type))
                return false;

            if (IsVersioned(type))
                return true;

            if (!TryGetMembers(type, out var members, out _))
                return false;

            foreach (var member in members)
            {
                if (ContainsVersioned(member.Type, visited))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Checks the versioned rules and reports each broken rule once.
        /// </summary>
        private bool TryGetVersionedLevel(ITypeSymbol type, ContractOptions options, out LevelModel level, out string error)
        {
            if (!options.Versioned)
            {
                level = null!;
                error = $"Type '{ContractTypeName(type)}' is not versioned.";
                return false;
            }

            // each class in the hierarchy has its own slots, read from the members declared on it
            var chain = new List<VersionedClass>();
            for (var current = type as INamedTypeSymbol;
                 current is not null && current.SpecialType is not (SpecialType.System_Object or SpecialType.System_ValueType);
                 current = current.BaseType)
                chain.Add(ReadVersionedClass(current));

            var contract = options.Contract!;
            var typeName = ContractTypeName(type);
            var problems = new List<VersionedProblem>();
            var built = VersionedContractRules.Build(typeName, chain, problems);
            if (problems.Count > 0)
            {
                ReportVersionedProblems(type, problems, contract.ApplicationSyntaxReference?.GetSyntax().GetLocation() ?? type.Locations.FirstOrDefault());
                error = $"Type '{typeName}' is not a valid versioned contract. See the BOISGEN003 errors.";
                _versionedErrors.Add(error);
                level = null!;
                return false;
            }

            level = ToLevelModel(built);
            error = string.Empty;
            return true;
        }

        private LevelModel ToLevelModel(VersionedLevel level)
        {
            var baseLevel = level.Base is null ? null : ToLevelModel(level.Base);

            var slots = ImmutableArray.CreateBuilder<SlotModel>(level.Slots.Length);
            foreach (var slot in level.Slots)
            {
                if (slot.Member?.Source is ISymbol symbol)
                {
                    var memberType = symbol is IFieldSymbol f ? f.Type : ((IPropertySymbol)symbol).Type;
                    // non-public and init-only setters and readonly fields are reached the same way as in other types
                    var member = new MemberModel(symbol, memberType, slot.Slot) { Access = GetAccessors(symbol) };
                    slots.Add(new SlotModel(slot.Slot, member, null));
                }
                else
                {
                    var reservation = (AttributeData)slot.Reservation!.Source!;
                    slots.Add(new SlotModel(slot.Slot, null, (ITypeSymbol)reservation.ConstructorArguments[1].Value!));
                }
            }

            var own = slots.ToImmutable();
            var flat = baseLevel is null ? own : own.AddRange(baseLevel.FlatSlots);
            return new LevelModel(level.TypeName, own, level.WrittenSlotCount, baseLevel, flat, level);
        }

        /// <summary>
        /// The members and reservations declared on one class of a versioned type's hierarchy, read with that class's own
        /// contract. An override belongs to the class that first declares the member, so it is not listed again.
        /// The members are the ones <see cref="ListRuntimeMembers"/> lists for a type that is not versioned: public
        /// fields, readonly ones included, and properties with a public accessor and a setter of any accessibility.
        /// Properties with no setter are listed too, so a slot on one is reported.
        /// </summary>
        private VersionedClass ReadVersionedClass(INamedTypeSymbol type)
        {
            var options = ReadContractOptions(type);
            var members = new List<VersionedMember>();
            foreach (var symbol in type.GetMembers())
            {
                if (options.ReadFields && symbol is IFieldSymbol field)
                {
                    if (field.IsStatic || field.IsConst || field.DeclaredAccessibility != Accessibility.Public || field.IsImplicitlyDeclared)
                        continue;
                    var (included, slot) = ReadMemberOptions(field);
                    // a readonly field is set like any other field
                    members.Add(new VersionedMember(field.Name, ContractTypeName(field.Type), slot, !included, canWrite: true, field));
                }
            }

            foreach (var symbol in type.GetMembers())
            {
                if (options.ReadProps && symbol is IPropertySymbol property)
                {
                    // a set-only property is skipped, as the runtime serializer can't read its value
                    if (property.IsStatic ||
                        property.IsIndexer ||
                        property.IsOverride ||
                        property.ExplicitInterfaceImplementations.Length > 0 ||
                        property.GetMethod is null)
                        continue;

                    // a property with at least one public accessor, as the runtime serializer lists them
                    if (property.GetMethod.DeclaredAccessibility != Accessibility.Public &&
                        property.SetMethod?.DeclaredAccessibility != Accessibility.Public)
                        continue;

                    var (included, slot) = ReadMemberOptions(property);
                    // private, protected, internal and init-only setters are used too
                    var canWrite = property.SetMethod is not null;
                    members.Add(new VersionedMember(property.Name, ContractTypeName(property.Type), slot, !included, canWrite, property));
                }
            }

            // a reservation applies only to the class it is on
            var reservations = new List<VersionedReservation>();
            if (options.Versioned)
            {
                foreach (var attribute in type.GetAttributes())
                {
                    if (attribute.AttributeClass?.ToDisplayString() != ReservedAttributeName || attribute.ConstructorArguments.Length != 2)
                        continue;

                    var slot = attribute.ConstructorArguments[0].Value as int? ?? 0;
                    var reservedType = attribute.ConstructorArguments[1].Value as ITypeSymbol;
                    reservations.Add(new VersionedReservation(slot,
                        reservedType is null ? null : ContractTypeName(reservedType),
                        IsValidReservedType(reservedType), attribute));
                }
            }

            object? source = options.Versioned ? options.Contract : type;
            return new VersionedClass(ContractTypeName(type), options.Versioned, members, reservations, source);
        }

        private static bool IsValidReservedType(ITypeSymbol? type)
            => type is not null &&
               type.TypeKind is not (TypeKind.Error or TypeKind.Pointer or TypeKind.FunctionPointer or TypeKind.TypeParameter) &&
               type.SpecialType is not (SpecialType.System_Object or SpecialType.System_Void) &&
               type is not INamedTypeSymbol { IsUnboundGenericType: true };

        private void ReportVersionedProblems(ITypeSymbol type, List<VersionedProblem> problems, Location? typeLocation)
        {
            if (!_checkedVersionedTypes.Add(TypeKey(type)))
                return;

            foreach (var problem in problems)
            {
                var location = problem.Source switch
                {
                    ISymbol symbol => symbol.Locations.FirstOrDefault(),
                    AttributeData attribute => attribute.ApplicationSyntaxReference?.GetSyntax().GetLocation(),
                    _ => typeLocation,
                };
                // a base class from another assembly has no source location
                if (location is null || !location.IsInSource)
                    location = typeLocation;
                _report(Diagnostic.Create(InvalidVersionedContract, location, problem.Message));
            }
        }

        private static void Insert(List<MemberModel> members, MemberModel member)
        {
            if (member.Index >= 0)
                members.Insert(Math.Min(member.Index, members.Count), member);
            else
                members.Add(member);
        }

        private static (bool Included, int Index) ReadMemberOptions(ISymbol symbol)
        {
            foreach (var attribute in symbol.GetAttributes())
            {
                if (attribute.AttributeClass?.ToDisplayString() != "Salar.Bois.CodeGen.BoisMemberAttribute")
                    continue;

                var included = true;
                var index = -1;
                if (attribute.ConstructorArguments.Length == 1)
                {
                    var argument = attribute.ConstructorArguments[0];
                    if (argument.Type?.SpecialType == SpecialType.System_Int32)
                        index = argument.Value as int? ?? -1;
                    else if (argument.Type?.SpecialType == SpecialType.System_Boolean)
                        included = argument.Value as bool? ?? true;
                }
                else if (attribute.ConstructorArguments.Length == 2)
                {
                    index = attribute.ConstructorArguments[0].Value as int? ?? -1;
                    included = attribute.ConstructorArguments[1].Value as bool? ?? true;
                }
                return (included, index);
            }
            return (true, -1);
        }

        private static bool ReadNamedBool(AttributeData attribute, string name, bool defaultValue)
        {
            foreach (var argument in attribute.NamedArguments)
            {
                if (argument.Key == name && argument.Value.Value is bool value)
                    return value;
            }
            return defaultValue;
        }


        public bool TryGetCreationExpression(ITypeSymbol type, out string expression, out string error)
        {
            var bare = Bare(type);
            var constructionType = bare.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
            if (IsExplicitStruct(type))
            {
                expression = "new " + constructionType.ToDisplayString(QualifiedTypeFormat) + "()";
                error = string.Empty;
                return true;
            }

            if (bare.TypeKind == TypeKind.Interface || bare.TypeKind == TypeKind.TypeParameter)
            {
                expression = string.Empty;
                error = $"Type '{type.ToDisplayString()}' must be concrete or provide an existing initialized instance for generated BOIS code.";
                return false;
            }

            if (bare is not INamedTypeSymbol named || !named.InstanceConstructors.Any(static c => c.Parameters.Length == 0 && c.DeclaredAccessibility == Accessibility.Public))
            {
                expression = string.Empty;
                error = $"Type '{type.ToDisplayString()}' must expose a public parameterless constructor for generated BOIS code.";
                return false;
            }

            expression = "new " + constructionType.ToDisplayString(QualifiedTypeFormat) + "()";
            error = string.Empty;
            return true;
        }

        public bool TryGetBasicType(ITypeSymbol type, out BasicType basicType)
        {
            var bare = Bare(type);
            var nullableValue = IsNullableValueType(type);

            if (bare.SpecialType == SpecialType.System_String)
            {
                basicType = BasicType.String;
                return true;
            }
            if (bare.SpecialType == SpecialType.System_Boolean)
            {
                basicType = nullableValue ? BasicType.BoolNullable : BasicType.Bool;
                return true;
            }
            if (bare.SpecialType == SpecialType.System_Char)
            {
                basicType = nullableValue ? BasicType.CharNullable : BasicType.Char;
                return true;
            }
            if (bare.SpecialType == SpecialType.System_Int16)
            {
                basicType = nullableValue ? BasicType.Int16Nullable : BasicType.Int16;
                return true;
            }
            if (bare.SpecialType == SpecialType.System_Int32)
            {
                basicType = nullableValue ? BasicType.Int32Nullable : BasicType.Int32;
                return true;
            }
            if (bare.SpecialType == SpecialType.System_Int64)
            {
                basicType = nullableValue ? BasicType.Int64Nullable : BasicType.Int64;
                return true;
            }
            if (bare.SpecialType == SpecialType.System_UInt16)
            {
                basicType = nullableValue ? BasicType.UInt16Nullable : BasicType.UInt16;
                return true;
            }
            if (bare.SpecialType == SpecialType.System_UInt32)
            {
                basicType = nullableValue ? BasicType.UInt32Nullable : BasicType.UInt32;
                return true;
            }
            if (bare.SpecialType == SpecialType.System_UInt64)
            {
                basicType = nullableValue ? BasicType.UInt64Nullable : BasicType.UInt64;
                return true;
            }
            if (bare.SpecialType == SpecialType.System_Single)
            {
                basicType = nullableValue ? BasicType.SingleNullable : BasicType.Single;
                return true;
            }
            if (bare.SpecialType == SpecialType.System_Double)
            {
                basicType = nullableValue ? BasicType.DoubleNullable : BasicType.Double;
                return true;
            }
            if (bare.SpecialType == SpecialType.System_Decimal)
            {
                basicType = nullableValue ? BasicType.DecimalNullable : BasicType.Decimal;
                return true;
            }
            if (bare.SpecialType == SpecialType.System_Byte)
            {
                basicType = nullableValue ? BasicType.ByteNullable : BasicType.Byte;
                return true;
            }
            if (bare.SpecialType == SpecialType.System_SByte)
            {
                basicType = nullableValue ? BasicType.SByteNullable : BasicType.SByte;
                return true;
            }
            if (bare.SpecialType == SpecialType.System_DateTime)
            {
                basicType = nullableValue ? BasicType.DateTimeNullable : BasicType.DateTime;
                return true;
            }
            if (Equal(bare, _dateTimeOffsetType))
            {
                basicType = nullableValue ? BasicType.DateTimeOffsetNullable : BasicType.DateTimeOffset;
                return true;
            }
            if (Equal(bare, _dateOnlyType))
            {
                basicType = nullableValue ? BasicType.DateOnlyNullable : BasicType.DateOnly;
                return true;
            }
            if (Equal(bare, _timeOnlyType))
            {
                basicType = nullableValue ? BasicType.TimeOnlyNullable : BasicType.TimeOnly;
                return true;
            }
            if (bare is IArrayTypeSymbol arrayType && arrayType.ElementType.SpecialType == SpecialType.System_Byte)
            {
                basicType = BasicType.ByteArray;
                return true;
            }
            if (Equal(bare, _timeSpanType))
            {
                basicType = nullableValue ? BasicType.TimeSpanNullable : BasicType.TimeSpan;
                return true;
            }
            if (Equal(bare, _guidType))
            {
                basicType = nullableValue ? BasicType.GuidNullable : BasicType.Guid;
                return true;
            }
            if (Equal(bare, _colorType))
            {
                basicType = nullableValue ? BasicType.ColorNullable : BasicType.Color;
                return true;
            }
            if (Equal(bare, _dbNullType))
            {
                basicType = BasicType.DbNull;
                return true;
            }
            if (Equal(bare, _uriType))
            {
                basicType = BasicType.Uri;
                return true;
            }
            if (Equal(bare, _versionType))
            {
                basicType = BasicType.Version;
                return true;
            }
            basicType = default;
            return false;
        }

        public string GetWriteStatement(ITypeSymbol type, BasicType basicType, string expression)
        {
            switch (basicType)
            {
                case BasicType.String:
                    return $"BoisPrimitiveWriters.WriteValue(ref writer, {expression}, encoding);";

                case BasicType.Bool:
                case BasicType.BoolNullable:
                case BasicType.Char:
                case BasicType.CharNullable:
                case BasicType.DateTime:
                case BasicType.DateTimeNullable:
                case BasicType.DateTimeOffset:
                case BasicType.DateTimeOffsetNullable:
                case BasicType.TimeSpan:
                case BasicType.TimeSpanNullable:
                case BasicType.Guid:
                case BasicType.GuidNullable:
                case BasicType.Color:
                case BasicType.ColorNullable:
                case BasicType.DbNull:
                case BasicType.Uri:
                case BasicType.Version:
                case BasicType.DateOnly:
                case BasicType.DateOnlyNullable:
                case BasicType.TimeOnly:
                case BasicType.TimeOnlyNullable:
                case BasicType.ByteArray:
                    return $"BoisPrimitiveWriters.WriteValue(ref writer, {expression});";

                case BasicType.Int16:
                case BasicType.Int16Nullable:
                case BasicType.Int32:
                case BasicType.Int32Nullable:
                case BasicType.Int64:
                case BasicType.Int64Nullable:
                case BasicType.UInt16:
                case BasicType.UInt16Nullable:
                case BasicType.UInt32:
                case BasicType.UInt32Nullable:
                case BasicType.UInt64:
                case BasicType.UInt64Nullable:
                case BasicType.ByteNullable:
                case BasicType.SByteNullable:
                    return $"BoisNumericSerializers.WriteVarInt(ref writer, {expression});";

                case BasicType.Single:
                case BasicType.SingleNullable:
                case BasicType.Double:
                case BasicType.DoubleNullable:
                case BasicType.Decimal:
                case BasicType.DecimalNullable:
                    return $"BoisNumericSerializers.WriteVarDecimal(ref writer, {expression});";

                case BasicType.Byte:
                    return $"BoisNumericSerializers.WriteByte(ref writer, {expression});";

                case BasicType.SByte:
                    return $"BoisNumericSerializers.WriteSByte(ref writer, {expression});";

                default:
                    throw new InvalidOperationException();
            }
        }

        /// <summary>
        /// Skips a removed basic member without creating it: strings and byte arrays are jumped over by their length,
        /// everything else is a read that creates nothing on the heap.
        /// </summary>
        public string GetSkipStatement(ITypeSymbol type, BasicType basicType) => basicType switch
        {
            BasicType.String or BasicType.ByteArray or BasicType.Uri or BasicType.Version => "BoisVersioned.SkipBytes(ref reader);",
            _ => $"_ = {GetReadExpression(type, basicType)};"
        };

        /// <summary>
        /// The bytes every value of the type takes, or 0 when it varies. The same types the runtime's VersionedSkipper
        /// gives a FixedSize: other numbers are varints, and nullable values have a null marker.
        /// </summary>
        public int GetFixedSize(ITypeSymbol type)
        {
            if (TryGetBasicType(type, out var basicType))
            {
                return basicType switch
                {
                    BasicType.Bool or BasicType.Byte or BasicType.SByte => 1,
                    BasicType.Char => 2,
                    _ => 0
                };
            }

            if (IsEnum(type) && !IsNullableValueType(type))
                return (Bare(type) as INamedTypeSymbol)?.EnumUnderlyingType?.SpecialType is SpecialType.System_Byte or SpecialType.System_SByte ? 1 : 0;

            return 0;
        }

        /// <summary>
        /// A removed enum member is written as its default: null when it was nullable.
        /// </summary>
        public string GetEnumDefaultWriteStatement(ITypeSymbol type)
            => IsNullableValueType(type)
                ? $"BoisPrimitiveWriters.{GetEnumHelperName(type, "WriteEnum")}(ref writer, null, true);"
                : GetEnumWriteStatement(type, $"default({Bare(type).ToDisplayString(QualifiedTypeFormat)})");

        public string GetEnumWriteStatement(ITypeSymbol type, string expression)
        {
            var enumExpression = IsNullableValueType(type)
                ? $"({expression}.HasValue ? (global::System.Enum)(object){expression}.Value : null)"
                : $"((global::System.Enum)(object){expression})";
            var isNullable = IsNullable(type) ? "true" : "false";
            return $"BoisPrimitiveWriters.{GetEnumHelperName(type, "WriteEnum")}(ref writer, {enumExpression}, {isNullable});";
        }

        private string GetEnumHelperName(ITypeSymbol type, string prefix)
        {
            var underlyingType = (Bare(type) as INamedTypeSymbol)?.EnumUnderlyingType;
            return underlyingType?.SpecialType switch
            {
                SpecialType.System_Int32 => prefix + "Int32",
                SpecialType.System_Int64 => prefix + "Int64",
                SpecialType.System_Int16 => prefix + "Int16",
                SpecialType.System_UInt16 => prefix + "UInt16",
                SpecialType.System_UInt32 => prefix + "UInt32",
                SpecialType.System_UInt64 => prefix + "UInt64",
                SpecialType.System_Byte => prefix + "Byte",
                SpecialType.System_SByte => prefix + "SByte",
                _ => throw new InvalidOperationException($"Enum type '{type.ToDisplayString()}' has an unsupported underlying type.")
            };
        }

        public string GetEnumReadExpression(ITypeSymbol type)
        {
            var enumType = Bare(type).ToDisplayString(QualifiedTypeFormat);
            var helperName = GetEnumHelperName(type, "ReadEnum");
            if (IsNullable(type))
                return $"({enumType}?)BoisPrimitiveReaders.{helperName}Nullable(ref reader)";
            return $"({enumType})BoisPrimitiveReaders.{helperName}(ref reader)";
        }

        public string GetReadExpression(ITypeSymbol type, BasicType basicType) => basicType switch
        {
            BasicType.String => "BoisPrimitiveReaders.ReadString(ref reader, encoding)",
            BasicType.Bool => "BoisPrimitiveReaders.ReadBoolean(ref reader)",
            BasicType.BoolNullable => "BoisPrimitiveReaders.ReadBooleanNullable(ref reader)",
            BasicType.Char => "BoisPrimitiveReaders.ReadChar(ref reader)",
            BasicType.CharNullable => "BoisPrimitiveReaders.ReadCharNullable(ref reader)",
            BasicType.Int16 => "BoisNumericSerializers.ReadVarInt16(ref reader)",
            BasicType.Int16Nullable => "BoisNumericSerializers.ReadVarInt16Nullable(ref reader)",
            BasicType.Int32 => "BoisNumericSerializers.ReadVarInt32(ref reader)",
            BasicType.Int32Nullable => "BoisNumericSerializers.ReadVarInt32Nullable(ref reader)",
            BasicType.Int64 => "BoisNumericSerializers.ReadVarInt64(ref reader)",
            BasicType.Int64Nullable => "BoisNumericSerializers.ReadVarInt64Nullable(ref reader)",
            BasicType.UInt16 => "BoisNumericSerializers.ReadVarUInt16(ref reader)",
            BasicType.UInt16Nullable => "BoisNumericSerializers.ReadVarUInt16Nullable(ref reader)",
            BasicType.UInt32 => "BoisNumericSerializers.ReadVarUInt32(ref reader)",
            BasicType.UInt32Nullable => "BoisNumericSerializers.ReadVarUInt32Nullable(ref reader)",
            BasicType.UInt64 => "BoisNumericSerializers.ReadVarUInt64(ref reader)",
            BasicType.UInt64Nullable => "BoisNumericSerializers.ReadVarUInt64Nullable(ref reader)",
            BasicType.Single => "BoisNumericSerializers.ReadVarSingle(ref reader)",
            BasicType.SingleNullable => "BoisNumericSerializers.ReadVarSingleNullable(ref reader)",
            BasicType.Double => "BoisNumericSerializers.ReadVarDouble(ref reader)",
            BasicType.DoubleNullable => "BoisNumericSerializers.ReadVarDoubleNullable(ref reader)",
            BasicType.Decimal => "BoisNumericSerializers.ReadVarDecimal(ref reader)",
            BasicType.DecimalNullable => "BoisNumericSerializers.ReadVarDecimalNullable(ref reader)",
            BasicType.Byte => "BoisNumericSerializers.ReadByte(ref reader)",
            BasicType.ByteNullable => "BoisNumericSerializers.ReadVarByteNullable(ref reader)",
            BasicType.SByte => "BoisNumericSerializers.ReadSByte(ref reader)",
            BasicType.SByteNullable => "BoisNumericSerializers.ReadVarSByteNullable(ref reader)",
            BasicType.DateTime => "BoisPrimitiveReaders.ReadDateTime(ref reader)",
            BasicType.DateTimeNullable => "BoisPrimitiveReaders.ReadDateTimeNullable(ref reader)",
            BasicType.DateTimeOffset => "BoisPrimitiveReaders.ReadDateTimeOffset(ref reader)",
            BasicType.DateTimeOffsetNullable => "BoisPrimitiveReaders.ReadDateTimeOffsetNullable(ref reader)",
            BasicType.DateOnly => "BoisPrimitiveReaders.ReadDateOnly(ref reader)",
            BasicType.DateOnlyNullable => "BoisPrimitiveReaders.ReadDateOnlyNullable(ref reader)",
            BasicType.TimeOnly => "BoisPrimitiveReaders.ReadTimeOnly(ref reader)",
            BasicType.TimeOnlyNullable => "BoisPrimitiveReaders.ReadTimeOnlyNullable(ref reader)",
            BasicType.ByteArray => "BoisPrimitiveReaders.ReadByteArray(ref reader)",
            BasicType.TimeSpan => "BoisPrimitiveReaders.ReadTimeSpan(ref reader)",
            BasicType.TimeSpanNullable => "BoisPrimitiveReaders.ReadTimeSpanNullable(ref reader)",
            BasicType.Guid => "BoisPrimitiveReaders.ReadGuid(ref reader)",
            BasicType.GuidNullable => "BoisPrimitiveReaders.ReadGuidNullable(ref reader)",
            BasicType.Color => "BoisPrimitiveReaders.ReadColor(ref reader)",
            BasicType.ColorNullable => "BoisPrimitiveReaders.ReadColorNullable(ref reader)",
            BasicType.DbNull => "BoisPrimitiveReaders.ReadDbNull(ref reader)",
            BasicType.Uri => "BoisPrimitiveReaders.ReadUri(ref reader)",
            BasicType.Version => "BoisPrimitiveReaders.ReadVersion(ref reader)",
            _ => throw new InvalidOperationException()
        };

        public bool TryGetCollectionInfo(ITypeSymbol type, out CollectionInfo info)
        {
            var named = Bare(type) as INamedTypeSymbol;
            var iface = named?.AllInterfaces.FirstOrDefault(i => Equal(i.OriginalDefinition, _collectionType))
                       ?? (named is not null && Equal(named.OriginalDefinition, _collectionType) ? named : null);
            if (iface is null || iface.TypeArguments.Length != 1)
            {
                info = default;
                return false;
            }
            info = new CollectionInfo(type, iface.TypeArguments[0]);
            return true;
        }

        public bool TryGetDictionaryInfo(ITypeSymbol type, out DictionaryInfo info)
        {
            var named = Bare(type) as INamedTypeSymbol;
            var iface = named?.AllInterfaces.FirstOrDefault(i => Equal(i.OriginalDefinition, _dictionaryType))
                       ?? (named is not null && Equal(named.OriginalDefinition, _dictionaryType) ? named : null);
            if (iface is null || iface.TypeArguments.Length != 2)
            {
                info = default;
                return false;
            }
            info = new DictionaryInfo(type, iface.TypeArguments[0], iface.TypeArguments[1]);
            return true;
        }

        public bool IsNameValueCollection(ITypeSymbol type) => EqualOrDerivedFrom(Bare(type), _nameValueCollectionType);
        public bool IsUnsupportedType(ITypeSymbol type)
        {
            var bare = Bare(type);
            return EqualOrDerivedFrom(bare, _dataTableType) || EqualOrDerivedFrom(bare, _dataSetType);
        }
        public bool IsEnum(ITypeSymbol type) => Bare(type).TypeKind == TypeKind.Enum;
        public bool IsExplicitStruct(ITypeSymbol type) => Bare(type).IsValueType && Bare(type).TypeKind != TypeKind.Enum && Bare(type).SpecialType == SpecialType.None;
        public bool IsNullable(ITypeSymbol type) => !Bare(type).IsValueType || IsNullableValueType(type);
        public bool IsNullableValueType(ITypeSymbol type) => type is INamedTypeSymbol named && Equal(named.OriginalDefinition, _nullableType);
        public ITypeSymbol StringType => _compilation.GetSpecialType(SpecialType.System_String);
        public bool IsNullableComplex(ITypeSymbol type) => IsNullableValueType(type) && !TryGetBasicType(type, out _) && !IsEnum(type);
        private ITypeSymbol Bare(ITypeSymbol type) => type is INamedTypeSymbol named && named.IsGenericType && named.ConstructedFrom.SpecialType == SpecialType.System_Nullable_T ? named.TypeArguments[0] : type;
        private bool EqualOrDerivedFrom(ITypeSymbol type, ITypeSymbol? baseType)
        {
            for (var current = type as INamedTypeSymbol; current is not null; current = current.BaseType)
            {
                if (Equal(current, baseType))
                    return true;
            }
            return false;
        }
        private bool Equal(ITypeSymbol? left, ITypeSymbol? right) => left is not null && right is not null && SymbolEqualityComparer.Default.Equals(left, right);
        private static string Literal(string value) => SymbolDisplay.FormatLiteral(value, true);
    }

    private sealed class GroupComparer : IEqualityComparer<(INamedTypeSymbol ContainingType, string FileName)>
    {
        public bool Equals((INamedTypeSymbol ContainingType, string FileName) x, (INamedTypeSymbol ContainingType, string FileName) y)
            => SymbolEqualityComparer.Default.Equals(x.ContainingType, y.ContainingType) && x.FileName == y.FileName;

        public int GetHashCode((INamedTypeSymbol ContainingType, string FileName) obj)
        {
            unchecked
            {
                var hash = SymbolEqualityComparer.Default.GetHashCode(obj.ContainingType);
                hash = (hash * 397) ^ StringComparer.Ordinal.GetHashCode(obj.FileName);
                return hash;
            }
        }
    }

    private sealed record GenerationMethod(IMethodSymbol Method, INamedTypeSymbol ContainingType, OperationKind Operation, ITypeSymbol RootType, MethodSignature Signature);
    private sealed record LocalFunctionModel(FunctionKind Kind, ITypeSymbol Type, string Name);
    private sealed record MemberModel(ISymbol Symbol, ITypeSymbol Type, int Index)
    {
        /// <summary>Non-versioned types only: how the generated code reaches the member.</summary>
        public MemberAccessors Access { get; init; } = MemberAccessors.Direct;
    }

    /// <summary>
    /// The accessors the generated code calls for a member it can't use directly. <paramref name="Read"/> gets the
    /// value, <paramref name="Write"/> sets it: a setter, or a field that is returned by ref when
    /// <paramref name="WriteIsRef"/>. Null means direct access. A struct is passed by ref. <paramref name="Unreachable"/>
    /// is the error when the target framework has no way to reach the member.
    /// </summary>
    private sealed record MemberAccessors(string? Read, string? Write, bool WriteIsRef, bool ByRef, string? Unreachable)
    {
        public static readonly MemberAccessors Direct = new(null, null, false, false, null);
    }

    private sealed record GenericAccessorClass(string Name, string Parameters, List<string> Lines);
    private sealed record SlotModel(int Slot, MemberModel? Member, ITypeSymbol? ReservedType);

    /// <summary>
    /// The slots of one versioned class in a hierarchy, the same as the shared <see cref="VersionedLevel"/>.
    /// <paramref name="FlatSlots"/> is every slot of the hierarchy in the member order of data written before the
    /// type became versioned: this class's slots, then its base class's.
    /// </summary>
    private sealed record LevelModel(
        string TypeName,
        ImmutableArray<SlotModel> Slots,
        int WrittenSlotCount,
        LevelModel? Base,
        ImmutableArray<SlotModel> FlatSlots,
        VersionedLevel Shared);
    private sealed record ContractOptions(AttributeData? Contract, bool ReadFields, bool ReadProps, bool Versioned, bool HasReservation);
    private sealed record CollectionInfo(ITypeSymbol Type, ITypeSymbol ElementType);
    private sealed record DictionaryInfo(ITypeSymbol Type, ITypeSymbol KeyType, ITypeSymbol ValueType);
    private abstract record MethodSignature(int? EncodingParameterIndex);
    private sealed record ReaderSignature(ReaderInputKind InputKind, int SourceParameterIndex, int PositionParameterIndex, int LengthParameterIndex, int? EncodingParameterIndex) : MethodSignature(EncodingParameterIndex);
    private sealed record WriterSignature(WriterOutputKind OutputKind, int ModelParameterIndex, int OutputParameterIndex, int PositionParameterIndex, int LengthParameterIndex, int? EncodingParameterIndex) : MethodSignature(EncodingParameterIndex);

    private enum OperationKind { Reader, Writer }
    private enum FunctionKind { Reader, Writer, Legacy, Skip }
    private enum AccessorKind { Get, Set, Field }
    private enum ReaderInputKind { Stream, BufferReader, ByteArray, ByteArraySegment, ReadOnlyByteSpan, ByteSpan }
    private enum WriterOutputKind { Stream, BufferWriter, ByteArray, ByteSpan }

    private enum BasicType
    {
        String,
        Bool,
        BoolNullable,
        Char,
        CharNullable,
        Int16,
        Int16Nullable,
        Int32,
        Int32Nullable,
        Int64,
        Int64Nullable,
        UInt16,
        UInt16Nullable,
        UInt32,
        UInt32Nullable,
        UInt64,
        UInt64Nullable,
        Single,
        SingleNullable,
        Double,
        DoubleNullable,
        Decimal,
        DecimalNullable,
        Byte,
        ByteNullable,
        SByte,
        SByteNullable,
        DateTime,
        DateTimeNullable,
        DateTimeOffset,
        DateTimeOffsetNullable,
        DateOnly,
        DateOnlyNullable,
        TimeOnly,
        TimeOnlyNullable,
        ByteArray,
        TimeSpan,
        TimeSpanNullable,
        Guid,
        GuidNullable,
        Color,
        ColorNullable,
        DbNull,
        Uri,
        Version,
    }

    private sealed class CodeBuilder
    {
        private readonly StringBuilder _builder = new();
        private int _indent;

        public CodeBuilder()
        {
        }

        private CodeBuilder(int indent) => _indent = indent;

        /// <summary>An empty builder at the same indent. Its text is added with <see cref="Append"/>, or dropped.</summary>
        public CodeBuilder Fork() => new(_indent);

        public void Append(CodeBuilder other) => _builder.Append(other._builder);

        public void Line(string text = "")
        {
            if (text.Length > 0)
                _builder.Append(new string(' ', _indent * 4));
            _builder.AppendLine(text);
        }

        public void MultiLine(string text)
        {
            if (text.Length == 0)
                return;

            var indentText = new string(' ', _indent * 4);
            var normalizedText = text.Replace("\r\n", "\n").Replace('\r', '\n');
            var lines = normalizedText.Split('\n');

            foreach (var line in lines)
            {
                _builder.Append(indentText);
                _builder.AppendLine(line);
            }
        }

        public void Indent() => _indent++;

        public void Unindent() => _indent--;

        public override string ToString() => _builder.ToString();
    }
}
