using Microsoft.CodeAnalysis;

namespace EngineeringUnits.Analyzers.Fast;

/// <summary>
/// The text an UnknownUnit of a given dimension is printed with - worked out at compile time, because at runtime the value
/// is only a double.<br></br>
/// A dimension that a named quantity has prints that quantity's SI symbol (W, J, Pa, ...): the library lists one per
/// dimension in [assembly: UnknownUnitSymbol], generated from what EngineeringUnits itself picks. Every other dimension
/// prints its SI base units the way EngineeringUnits does: "(m⁵·kg)/s³".
/// </summary>
internal sealed class UnitText
{
    private const string SymbolAttributeName = FastDimensionAnalyzer.Namespace + ".UnknownUnitSymbolAttribute";

    private readonly Dictionary<DimVector, string> _named;
    private readonly Dictionary<int, string> _baseNames;

    private UnitText(Dictionary<DimVector, string> named, Dictionary<int, string> baseNames)
    {
        _named = named;
        _baseNames = baseNames;
    }

    public static UnitText Create(Compilation compilation, FastDimensionAnalyzer.Inference inference)
    {
        var named = new Dictionary<DimVector, string>();
        var attributeType = compilation.GetTypeByMetadataName(SymbolAttributeName);

        if (attributeType is not null)
        {
            foreach (var attribute in inference.Unknown.ContainingAssembly.GetAttributes())
            {
                if (!SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, attributeType))
                    continue;

                // [assembly: UnknownUnitSymbol(typeof(Power), "W")] - the first one of a dimension wins
                var args = attribute.ConstructorArguments;
                if (args.Length == 2 && args[0].Value is ITypeSymbol quantity && args[1].Value is string symbol
                    && inference.TryGetTypeDimension(quantity, out var dim) && !named.ContainsKey(dim))
                    named.Add(dim, symbol);
            }
        }

        return new UnitText(named, SiUnitFormatter.BuildEnumValueToNameMap(compilation));
    }

    public string For(DimVector dim) => _named.TryGetValue(dim, out var symbol) ? symbol : PrettyFraction(dim);

    /// <summary>The (BaseunitType, exponent) pairs as the arguments of a [UnitDimension(...)] attribute.</summary>
    public string AttributeArguments(DimVector dim)
        => string.Join(", ", dim.Terms.Select(t =>
            (_baseNames.TryGetValue(t.BaseUnit, out var name)
                ? $"global::{FastDimensionAnalyzer.Namespace}.BaseunitType.{name}"
                : $"(global::{FastDimensionAnalyzer.Namespace}.BaseunitType){t.BaseUnit}")
            + ", " + t.Exponent));

    // Port of EngineeringUnits' UnitSystem.ToPrettyFraction for SI base units, so both libraries print the same text:
    // a simple fraction (at most two units above and two below the line), otherwise a product with signed exponents.
    private string PrettyFraction(DimVector dim)
    {
        var terms = dim.Terms; // ordered by BaseunitType, like EngineeringUnits orders them
        if (terms.Length == 0)
            return "";

        var above = terms.Where(t => t.Exponent > 0).ToList();
        var below = terms.Where(t => t.Exponent < 0).ToList();

        if (above.Count == 0 || below.Count == 0 || above.Count > 2 || below.Count > 2)
            return string.Join("·", terms.Select(t => Symbol(t.BaseUnit) + Superscript(t.Exponent)));

        var numerator = string.Join("·", above.Select(t => Symbol(t.BaseUnit) + Superscript(t.Exponent)));
        var denominator = string.Join("·", below.Select(t => Symbol(t.BaseUnit) + Superscript(-t.Exponent)));

        if (above.Count == 2)
            numerator = "(" + numerator + ")";
        if (below.Count == 2)
            denominator = "(" + denominator + ")";

        return numerator + "/" + denominator;
    }

    private string Symbol(int baseUnit) => SiUnitFormatter.ResolveSiSymbol(baseUnit, _baseNames);

    private static string Superscript(int exponent) => exponent == 1 ? "" : SiUnitFormatter.ToSuperscript(exponent);
}
