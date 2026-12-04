using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace EngineeringUnits.Analyzers.Fast;

/// <summary>
/// Makes <c>unknown.ToString(...)</c> print the unit instead of [?].<br></br>
/// At runtime an UnknownUnit is only a double, so it can't know its unit. The compiler can: the analyzer works out the unit of
/// every expression. This generator redirects each ToString call on an UnknownUnit whose unit is proven (C# interceptors) to
/// <c>ToStringWithUnit</c> with that unit as a constant text. Nothing is added to the value and no arithmetic changes, so it
/// costs no speed.<br></br>
/// A call whose unit can't be proven is left alone: it prints [?] and the analyzer reports EUF0010.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class UnknownUnitPrintGenerator : IIncrementalGenerator
{
    /// <summary>The namespace of the generated interceptors. A project must list it in &lt;InterceptorsNamespaces&gt; (the package's .targets file does).</summary>
    public const string InterceptorsNamespace = "EngineeringUnits.Fast.Generated";

    private const string Fast = "global::" + FastDimensionAnalyzer.Namespace;

    // Per compilation: the inference caches what it learns about types, methods and locals
    private static readonly ConditionalWeakTable<Compilation, Services> Cache = new();

    private sealed class Services(FastDimensionAnalyzer.Inference? inference, UnitText? text)
    {
        public FastDimensionAnalyzer.Inference? Inference { get; } = inference;
        public UnitText? Text { get; } = text;

        public static Services Create(Compilation compilation)
        {
            var inference = FastDimensionAnalyzer.CreateInference(compilation);
            return new Services(inference, inference is null ? null : UnitText.Create(compilation, inference));
        }
    }

    /// <summary>One ToString call to redirect. Only plain values: the incremental pipeline compares these to skip work.</summary>
    private sealed class PrintCall(int version, string data, string display, PrintKind kind, string symbol, string dimension) : IEquatable<PrintCall>
    {
        public int Version { get; } = version;
        public string Data { get; } = data;
        public string Display { get; } = display;
        public PrintKind Kind { get; } = kind;
        public string Symbol { get; } = symbol;
        /// <summary>The arguments of [UnitDimension(...)] for the value's unit.</summary>
        public string Dimension { get; } = dimension;

        public bool Equals(PrintCall? other)
            => other is not null && Version == other.Version && Data == other.Data && Display == other.Display
               && Kind == other.Kind && Symbol == other.Symbol && Dimension == other.Dimension;

        public override bool Equals(object? obj) => Equals(obj as PrintCall);

        public override int GetHashCode()
        {
            unchecked
            {
                var h = Data.GetHashCode();
                h = h * 31 + (int)Kind;
                h = h * 31 + Symbol.GetHashCode();
                return h * 31 + Dimension.GetHashCode();
            }
        }
    }

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var calls = context.SyntaxProvider
            .CreateSyntaxProvider(IsToStringCall, Find)
            .Where(static call => call is not null)
            .Collect();

        context.RegisterSourceOutput(calls, Emit);
    }

    // x.ToString(...) and x?.ToString(...)
    private static bool IsToStringCall(SyntaxNode node, CancellationToken cancellationToken)
        => node is InvocationExpressionSyntax
        {
            Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ToString" }
                or MemberBindingExpressionSyntax { Name.Identifier.ValueText: "ToString" }
        };

    private static PrintCall? Find(GeneratorSyntaxContext context, CancellationToken cancellationToken)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        var model = context.SemanticModel;

        if (model.GetSymbolInfo(invocation, cancellationToken).Symbol is not IMethodSymbol method)
            return null;

        var services = Cache.GetValue(model.Compilation, Services.Create);
        if (services.Inference is not { } inference || services.Text is not { } text)
            return null;

        var kind = PrintCalls.Classify(method, inference);
        if (kind is PrintKind.None or PrintKind.WithUnit)
            return null;

        if (model.GetOperation(invocation, cancellationToken) is not IInvocationOperation operation)
            return null;

        // "this" is only possible inside UnknownUnit itself
        var receiver = PrintCalls.Receiver(operation);
        if (receiver is null or IInstanceReferenceOperation)
            return null;

        // Not proven: the call stays as it is and prints [?] (EUF0010)
        var unit = inference.Infer(receiver);
        if (unit.Kind != FastDimensionAnalyzer.Kind.Known)
            return null;

        var location = model.GetInterceptableLocation(invocation, cancellationToken);
        if (location is null)
            return null;

        return new PrintCall(location.Version, location.Data, FileAndPosition(location.GetDisplayLocation()), kind, text.For(unit.Dim), text.AttributeArguments(unit.Dim));
    }

    // "C:\src\App\Report.cs(12,34)" -> "Report.cs(12,34)": a comment for the reader. Without the folder the generated
    // file is the same on every machine.
    private static string FileAndPosition(string displayLocation)
    {
        var slash = displayLocation.LastIndexOfAny(['\\', '/']);
        return slash < 0 ? displayLocation : displayLocation.Substring(slash + 1);
    }

    private static void Emit(SourceProductionContext context, ImmutableArray<PrintCall?> calls)
    {
        if (calls.IsDefaultOrEmpty)
            return;

        var sb = new StringBuilder();
        sb.AppendLine($$"""
            // <auto-generated/>
            // Generated by EngineeringUnits.Fast - changes will be overwritten!
            //
            // At runtime an UnknownUnit is only a double: it does not know its unit. The analyzer does, at compile time. Every
            // unknown.ToString(...) call listed here is redirected (C# interceptors) to print that unit instead of [?].
            #nullable enable

            namespace System.Runtime.CompilerServices
            {
                [global::System.AttributeUsage(global::System.AttributeTargets.Method, AllowMultiple = true)]
                file sealed class InterceptsLocationAttribute : global::System.Attribute
                {
                    public InterceptsLocationAttribute(int version, string data) { }
                }
            }

            namespace {{InterceptorsNamespace}}
            {
                file static class UnknownUnitPrinting
                {
            """);

        // One method per unit and kind of call; every call site of it is one attribute
        var groups = calls
            .Where(call => call is not null)
            .GroupBy(call => (call!.Kind, call.Dimension, call.Symbol))
            .OrderBy(g => g.Key.Symbol, StringComparer.Ordinal)
            .ThenBy(g => g.Key.Dimension, StringComparer.Ordinal)
            .ThenBy(g => (int)g.Key.Kind);

        var index = 0;
        foreach (var group in groups)
        {
            if (index > 0)
                sb.AppendLine();

            foreach (var call in group.OrderBy(call => call!.Display, StringComparer.Ordinal).ThenBy(call => call!.Data, StringComparer.Ordinal))
                sb.AppendLine($"        [global::System.Runtime.CompilerServices.InterceptsLocation({call!.Version}, {Literal(call.Data)})] // {call.Display}");

            sb.AppendLine(Method(index++, group.Key.Kind, group.Key.Dimension, Literal(group.Key.Symbol)));
        }

        sb.AppendLine("""
                }
            }
            """);

        // One kind of line ending, whatever this file was checked out with
        context.AddSource("UnknownUnitPrinting.g.cs", sb.ToString().Replace("\r\n", "\n"));
    }

    // The signature of each one must match the method it replaces. [UnitDimension] on the value lets the analyzer check
    // the unit text here like anywhere else (EUF0011): generated code is not exempt.
    private static string Method(int index, PrintKind kind, string dimension, string symbol)
    {
        var value = $"[{Fast}.UnitDimension({dimension})] this in {Fast}.UnknownUnit value";
        var nullableRef = $"[{Fast}.UnitDimension({dimension})] this ref {Fast}.UnknownUnit? value";
        var nullable = $"[{Fast}.UnitDimension({dimension})] this {Fast}.UnknownUnit? value";
        const string format = "string? format";
        const string provider = "global::System.IFormatProvider formatProvider";
        const string nullableProvider = "global::System.IFormatProvider? formatProvider";

        var (parameters, arguments, isNullable) = kind switch
        {
            PrintKind.Value => (value, "null, null", false),
            PrintKind.ValueFormat => ($"{value}, {format}", "format, null", false),
            PrintKind.ValueProvider => ($"{value}, {provider}", "null, formatProvider", false),
            PrintKind.ValueFormatProvider => ($"{value}, {format}, {nullableProvider}", "format, formatProvider", false),
            PrintKind.Nullable => (nullableRef, "null, null", true),
            PrintKind.NullableFormat => ($"{nullable}, {format}", "format, null", true),
            PrintKind.NullableProvider => ($"{nullable}, {provider}", "null, formatProvider", true),
            _ => ($"{nullable}, {format}, {nullableProvider}", "format, formatProvider", true),
        };

        // "" for null, like Nullable<T>.ToString()
        var body = isNullable
            ? $"value.HasValue ? value.GetValueOrDefault().{PrintCalls.WithUnitName}({symbol}, {arguments}) : \"\""
            : $"value.{PrintCalls.WithUnitName}({symbol}, {arguments})";

        return $"        public static string Print{index}({parameters})\n            => {body};";
    }

    private static string Literal(string text) => SymbolDisplay.FormatLiteral(text, quote: true);
}
