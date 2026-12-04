using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace EngineeringUnits.Analyzers.Fast;

/// <summary>The calls that turn an UnknownUnit into text. Named after the receiver and the parameters of the call.</summary>
internal enum PrintKind
{
    None,

    // unknown.ToString(...)
    Value,
    ValueFormat,
    ValueProvider,
    ValueFormatProvider,

    // nullableUnknown.ToString(): Nullable<T>.ToString()
    Nullable,

    // nullableUnknown.ToString(...): UnknownUnitNullableExtensions
    NullableFormat,
    NullableProvider,
    NullableFormatProvider,

    // unknown.ToStringWithUnit("W", ...): what the interceptors call
    WithUnit,
}

/// <summary>
/// Shared by the analyzer (EUF0010, EUF0011) and the print generator, so both agree on which calls print an UnknownUnit
/// and on which value is being printed.
/// </summary>
internal static class PrintCalls
{
    public const string WithUnitName = "ToStringWithUnit";
    private const string NullableExtensionsName = "UnknownUnitNullableExtensions";

    public static PrintKind Classify(IMethodSymbol method, FastDimensionAnalyzer.Inference inference)
    {
        method = method.ReducedFrom ?? method;
        var type = method.ContainingType;
        if (type is null)
            return PrintKind.None;

        if (SymbolEqualityComparer.Default.Equals(type, inference.Unknown) && !method.IsStatic)
        {
            return method.Name switch
            {
                "ToString" => Shape(method.Parameters, 0, PrintKind.Value, PrintKind.ValueFormat, PrintKind.ValueProvider, PrintKind.ValueFormatProvider),
                WithUnitName => PrintKind.WithUnit,
                _ => PrintKind.None,
            };
        }

        if (method.Name != "ToString")
            return PrintKind.None;

        if (inference.IsNullableUnknown(type) && method.Parameters.Length == 0 && !method.IsStatic)
            return PrintKind.Nullable;

        if (type.Name == NullableExtensionsName && method.IsStatic && method.Parameters.Length >= 2
            && SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, inference.Unknown.ContainingAssembly)
            && inference.IsNullableUnknown(method.Parameters[0].Type))
            return Shape(method.Parameters, 1, PrintKind.None, PrintKind.NullableFormat, PrintKind.NullableProvider, PrintKind.NullableFormatProvider);

        return PrintKind.None;
    }

    // (), (string format), (IFormatProvider provider), (string format, IFormatProvider provider) - after the receiver
    private static PrintKind Shape(System.Collections.Immutable.ImmutableArray<IParameterSymbol> parameters, int skip, PrintKind none, PrintKind format, PrintKind provider, PrintKind both)
        => (parameters.Length - skip) switch
        {
            0 => none,
            1 => parameters[skip].Type.SpecialType == SpecialType.System_String ? format : provider,
            2 => both,
            _ => PrintKind.None,
        };

    /// <summary>The value that is printed: the instance, or the first argument of the extension methods.</summary>
    public static IOperation? Receiver(IInvocationOperation invocation)
    {
        if (invocation.Instance is not null)
            return invocation.Instance;

        foreach (var argument in invocation.Arguments)
        {
            if (argument.Parameter?.Ordinal == 0)
                return argument.Value;
        }

        return null;
    }
}
