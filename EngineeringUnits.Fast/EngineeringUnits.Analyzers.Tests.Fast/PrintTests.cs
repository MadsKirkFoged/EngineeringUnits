using System.Collections.Immutable;
using System.Reflection;
using EngineeringUnits.Analyzers.Fast;
using EngineeringUnits.CodeFixes.Fast;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using static EngineeringUnits.Analyzers.Tests.Fast.AnalyzerVerifier;

namespace EngineeringUnits.Analyzers.Tests.Fast;

/// <summary>
/// EUF0010: an UnknownUnit that is printed without its unit. unknown.ToString(...) with a known unit is redirected by the
/// generator (see <see cref="PrintGeneratorTests"/>) and is not reported.
/// </summary>
[TestClass]
public class PrintRuleTests // EUF0010 + EUF0011
{
    [TestMethod]
    public Task ToString_WithAKnownUnit_NoDiagnostic() => VerifyBodyAsync("""
        var heat = massFlow * enthalpy;
        UnknownUnit? maybe = flag ? massFlow * enthalpy : null;

        _ = heat.ToString();
        _ = heat.ToString("F2");
        _ = heat.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _ = heat.ToString("F2", null);
        _ = (massFlow * enthalpy).ToString();
        _ = maybe.ToString();
        _ = maybe.ToString("F2");
        _ = maybe?.ToString();
        _ = maybe?.ToString("F2");
        """);

    [TestMethod]
    public Task NamedQuantities_AreNeverReported() => VerifyBodyAsync("""
        _ = $"{power} {length:F2} {maybePower}";
        _ = "P = " + power;
        Console.WriteLine(power);
        _ = string.Format("{0}", power);
        _ = power.ToString();
        """);

    [TestMethod]
    public Task Interpolation_Reported() => VerifyBodyAsync("""
        var heat = massFlow * enthalpy;
        UnknownUnit? maybe = flag ? massFlow * enthalpy : null;

        _ = $"Q = {{|EUF0010:heat|}}";
        _ = $"Q = {{|EUF0010:heat|}:F2}";
        _ = $"Q = {{|EUF0010:massFlow * enthalpy|},10}";
        _ = $"Q = {({|EUF0010:massFlow * enthalpy|}):F2}";
        _ = $"Q = {{|EUF0010:maybe|}}";
        _ = $"Q = {heat.ToString()} {heat.ToString("F2")} {maybe.ToString()}";
        """);

    [TestMethod]
    public Task Concatenation_Reported() => VerifyBodyAsync("""
        var heat = massFlow * enthalpy;
        string text = "Q = " + {|EUF0010:heat|};
        text = {|EUF0010:heat|} + " is the heat";
        text = "Q = " + {|EUF0010:massFlow * enthalpy|} + " now";
        text += {|EUF0010:heat|};
        text = "Q = " + heat.ToString();
        """);

    [TestMethod]
    public Task FormattingMethods_Reported() => VerifyBodyAsync("""
        var heat = massFlow * enthalpy;
        var sb = new System.Text.StringBuilder();
        var writer = new System.IO.StringWriter();

        Console.WriteLine({|EUF0010:heat|});
        Console.WriteLine("{0} {1}", {|EUF0010:heat|}, power);
        _ = string.Format("{0}", {|EUF0010:heat|});
        _ = string.Format("{0} {1} {2} {3} {4}", 1, 2, 3, {|EUF0010:heat|}, {|EUF0010:massFlow * enthalpy|});
        _ = string.Concat({|EUF0010:heat|}, "W");
        sb.Append({|EUF0010:heat|});
        sb.AppendFormat("{0}", {|EUF0010:heat|});
        writer.Write({|EUF0010:heat|});
        System.Diagnostics.Debug.WriteLine({|EUF0010:heat|});
        Console.WriteLine(heat.ToString());
        """);

    [TestMethod]
    public Task ParamsObjectArray_Reported() => VerifyAsync("""
        using EngineeringUnits.Fast;

        public static class Snippet
        {
            static void Log(string message, params object[] args) { }

            public static void Run(MassFlow massFlow, Enthalpy enthalpy, Power power)
            {
                var heat = massFlow * enthalpy;
                Log("{Heat} {Power}", {|EUF0010:heat|}, power);
                Log("{Heat}", new object[] { {|EUF0010:heat|} });
                Log("{Heat}", heat.ToString());
            }
        }
        """);

    // A method that takes an object may never print it (Assert.IsNull, a dictionary) - and what it does print is an honest [?]
    [TestMethod]
    public Task OtherObjectParameters_NotReported() => VerifyAsync("""
        using System.Collections.Generic;
        using EngineeringUnits.Fast;

        public static class Snippet
        {
            static void IsNull(object? value) { }

            public static void Run(MassFlow massFlow, Enthalpy enthalpy, bool flag)
            {
                var heat = massFlow * enthalpy;
                UnknownUnit? maybe = flag ? massFlow * enthalpy : null;

                IsNull(maybe);
                object boxed = heat;
                var values = new Dictionary<string, object> { ["heat"] = heat };
                _ = object.Equals(heat, heat);
            }
        }
        """);

    // Not even ToString() can print a unit the analyzer can't follow: these print [?]
    [TestMethod]
    public Task UnprovenUnit_Reported() => VerifyAsync("""
        using EngineeringUnits.Fast;

        public static class Snippet
        {
            static string Show(UnknownUnit value) => {|EUF0010:value.ToString()|};
            static string ShowFormat(UnknownUnit value) => {|EUF0010:value.ToString("F2")|};
            static string ShowNullable(UnknownUnit? value) => {|EUF0010:value.ToString()|};
            static string ShowNullableFormat(UnknownUnit? value) => {|EUF0010:value.ToString("F2")|};
            static string ShowHole(UnknownUnit value) => $"{{|EUF0010:value|}}";

            static string Tagged([UnitDimension(BaseunitType.mass, 1)] UnknownUnit value) => value.ToString();
        }
        """);

    [TestMethod]
    public async Task Message_NamesTheUnitThatToStringPrints()
    {
        var diagnostics = await GetDiagnosticsAsync("""
            var heat = massFlow * enthalpy;
            _ = $"{heat}";
            _ = "" + (length / length2);
            Console.WriteLine(power * length * length * length);
            """);

        var messages = diagnostics.OrderBy(d => d.Location.SourceSpan.Start).Select(d => d.GetMessage()).ToList();
        Assert.AreEqual(3, messages.Count, string.Join(Environment.NewLine, messages));
        Assert.AreEqual("This UnknownUnit prints as '[?]': a string interpolation doesn't know its unit - call .ToString() on it to print [W]", messages[0]);
        Assert.AreEqual("This UnknownUnit prints as '[?]': string concatenation doesn't know its unit - call .ToString() on it to print it as a plain number", messages[1]);
        Assert.AreEqual("This UnknownUnit prints as '[?]': passed as 'object' its unit is lost - call .ToString() on it to print [(m⁵·kg)/s³]", messages[2]);
        Assert.IsTrue(diagnostics.All(d => d.Severity == DiagnosticSeverity.Warning));
    }

    // ---------- EUF0011: ToStringWithUnit, what the generated interceptors call ----------

    [TestMethod]
    public Task ToStringWithUnit_MustBeGivenTheUnitOfTheValue() => VerifyBodyAsync("""
        var heat = massFlow * enthalpy;
        string unit = "W";

        _ = heat.ToStringWithUnit("W", null, null);
        _ = (length * length * length * length * length).ToStringWithUnit("m⁵", "F2", null);
        _ = (length / length2).ToStringWithUnit("", null, null);

        _ = heat.ToStringWithUnit({|EUF0011:"kW"|}, null, null);
        _ = heat.ToStringWithUnit({|EUF0011:"J"|}, null, null);
        _ = heat.ToStringWithUnit({|EUF0011:unit|}, null, null);
        _ = (length * length).ToStringWithUnit({|EUF0011:"m"|}, null, null);
        """);

    [TestMethod]
    public Task ToStringWithUnit_OnAnUnprovenUnit_Reported() => VerifyAsync("""
        using EngineeringUnits.Fast;

        public static class Snippet
        {
            static string Show(UnknownUnit value) => {|EUF0007:value|}.ToStringWithUnit("W", null, null);
        }
        """);
}

/// <summary>
/// The generator that makes unknown.ToString() print its unit. The snippets are compiled WITH the generated interceptors
/// and then run, so these tests see the text a user would see.
/// </summary>
[TestClass]
public class PrintGeneratorTests
{
    private const string Values = """
        var massFlow = MassFlow.FromKilogramPerSecond(2);
        var enthalpy = Enthalpy.FromJoulePerKilogram(3);
        var length = Length.FromMeter(2);
        var time = Duration.FromSecond(4);
        var power = Power.FromWatt(3);
        """;

    [TestMethod]
    public void EveryKindOfToStringCall_PrintsTheUnit()
    {
        var text = Run("""
            var heat = massFlow * enthalpy;
            var da = System.Globalization.CultureInfo.GetCultureInfo("da-DK");
            UnknownUnit? maybe = Flag(true) ? massFlow * enthalpy : null;
            UnknownUnit? none = Flag(false) ? massFlow * enthalpy : null;

            return string.Join("|",
                heat.ToString(),
                heat.ToString("F1"),
                heat.ToString(da),
                heat.ToString("F1", da),
                (length * length).ToString(),
                (length / time).ToString("F2"),
                maybe.ToString(),
                maybe.ToString("F1"),
                maybe.ToString(da),
                maybe.ToString("F1", da),
                maybe?.ToString(),
                none.ToString(),
                none.ToString("F1"),
                none?.ToString() ?? "null");
            """);

        Assert.AreEqual("6 W|6.0 W|6 W|6,0 W|4 m²|0.50 m/s|6 W|6.0 W|6 W|6,0 W|6 W|||null", text);
    }

    [TestMethod]
    public void DimensionsWithoutANamedQuantity_PrintSIBaseUnits()
    {
        var text = Run("""
            return string.Join("|",
                (power * length * length * length).ToString(),
                (length * length * length * length * length).ToString(),
                (16 / (length * length * time)).ToString(),
                (length / length).ToString());
            """);

        Assert.AreEqual("24 (m⁵·kg)/s³|32 m⁵|1 s⁻¹·m⁻²|1", text);
    }

    [TestMethod]
    public void CallsWithTheSameUnit_ShareOneInterceptor()
    {
        var generated = Generate(Program("""
            var heat = massFlow * enthalpy;
            return heat.ToString() + (massFlow * enthalpy * 2).ToString() + (length * length).ToString();
            """)).Generated!;

        // Both heats are W: one method, two call sites
        Assert.AreEqual(2, Count(generated, "public static string Print"), generated);
        Assert.AreEqual(3, Count(generated, "InterceptsLocation("), generated);
        StringAssert.Contains(generated, """value.ToStringWithUnit("W", null, null)""");
        StringAssert.Contains(generated, """value.ToStringWithUnit("m²", null, null)""");
        StringAssert.Contains(generated, "// Snippet.cs(");
    }

    [TestMethod]
    public void UnprovenUnit_IsLeftAlone_AndPrintsQuestionMark()
    {
        var source = """
            using EngineeringUnits.Fast;

            public static class Snippet
            {
                static string Show(UnknownUnit value) => value.ToString();

                public static string Run() => Show(MassFlow.FromKilogramPerSecond(2) * Enthalpy.FromJoulePerKilogram(3));
            }
            """;

        Assert.IsNull(Generate(source).Generated);
        Assert.AreEqual("6 [?]", Execute(source));
    }

    [TestMethod]
    public void NamedQuantitiesAndOtherTypes_AreNotTouched()
    {
        var generated = Generate(Program("""
            return power.ToString() + 5.ToString() + "text".ToString() + power.ToUnit(EngineeringUnits.Units.Fast.PowerUnit.Kilowatt).ToString();
            """)).Generated;

        Assert.IsNull(generated);
    }

    [TestMethod]
    public void WithoutEngineeringUnitsFast_NothingIsGenerated()
    {
        var generated = Generate("""
            public static class Snippet
            {
                public static string Run() => 5.ToString();
            }
            """, AnalyzerVerifier.ReferencesExceptFast).Generated;

        Assert.IsNull(generated);
    }

    // Generated code is not exempt: the analyzer checks the unit text of every interceptor (EUF0011)
    [TestMethod]
    public async Task GeneratedCode_PassesTheAnalyzer()
    {
        var (compilation, generated) = Generate(Program("""
            var heat = massFlow * enthalpy;
            UnknownUnit? maybe = Flag(true) ? massFlow * enthalpy : null;
            return heat.ToString() + heat.ToString("F1") + maybe.ToString() + maybe.ToString("F1") + maybe?.ToString()
                + (power * length * length * length).ToString() + (length / length).ToString();
            """));

        Assert.IsNotNull(generated);
        var diagnostics = await compilation.WithAnalyzers([new FastDimensionAnalyzer()]).GetAnalyzerDiagnosticsAsync();
        Assert.AreEqual(0, diagnostics.Length, string.Join(Environment.NewLine, diagnostics));
    }

    // ---------- helpers ----------

    private static string Program(string body) => $$"""
        using System;
        using EngineeringUnits.Fast;

        public static class Snippet
        {
            static bool Flag(bool value) => value;

            public static string Run()
            {
                {{Values}}
                {{body}}
            }
        }
        """;

    private static string Run(string body) => Execute(Program(body));

    private static (CSharpCompilation Compilation, string? Generated) Generate(string source, ImmutableArray<MetadataReference>? references = null)
    {
        // What the package's .targets file sets for a real project: <InterceptorsNamespaces>
        var options = new CSharpParseOptions(LanguageVersion.Latest)
            .WithFeatures([new KeyValuePair<string, string>("InterceptorsNamespaces", UnknownUnitPrintGenerator.InterceptorsNamespace)]);

        var compilation = CSharpCompilation.Create(
            "GeneratorTest" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(source, options, path: "Snippet.cs", encoding: System.Text.Encoding.UTF8)],
            references ?? AnalyzerVerifier.References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        CSharpGeneratorDriver
            .Create([new UnknownUnitPrintGenerator().AsSourceGenerator()], parseOptions: options)
            .RunGeneratorsAndUpdateCompilation(compilation, out var output, out var generatorDiagnostics);

        Assert.AreEqual(0, generatorDiagnostics.Length, string.Join(Environment.NewLine, generatorDiagnostics));

        var errors = output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        Assert.AreEqual(0, errors.Count, "Does not compile with the generated code:" + Environment.NewLine + string.Join(Environment.NewLine, errors));

        var generated = output.SyntaxTrees.Skip(1).SingleOrDefault()?.ToString();
        return ((CSharpCompilation)output, generated);
    }

    /// <summary>Compiles the source with the generator and calls Snippet.Run().</summary>
    private static string Execute(string source)
    {
        using var stream = new MemoryStream();
        var emitted = Generate(source).Compilation.Emit(stream);
        Assert.IsTrue(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));

        var assembly = Assembly.Load(stream.ToArray());
        return (string)assembly.GetType("Snippet")!.GetMethod("Run", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null)!;
    }

    private static int Count(string text, string part)
    {
        var count = 0;
        for (var i = text.IndexOf(part, StringComparison.Ordinal); i >= 0; i = text.IndexOf(part, i + part.Length, StringComparison.Ordinal))
            count++;
        return count;
    }
}

/// <summary>The code fix for EUF0010: call .ToString() on the value, so the generator can redirect it.</summary>
[TestClass]
public class PrintFixTests
{
    [TestMethod]
    public async Task Fix_CallsToString_AndMovesTheFormatIntoTheCall()
    {
        var fixedSource = await FixAllAsync(WrapBody("""
            var heat = massFlow * enthalpy;
            _ = $"Q = {heat}";
            _ = $"Q = {heat:F2}";
            _ = $"Q = {heat,8:F2}";
            _ = $"Q = {massFlow * enthalpy}";
            _ = $"Q = {(massFlow * enthalpy):S2}";
            _ = "Q = " + heat;
            _ = "Q = " + massFlow * enthalpy;
            Console.WriteLine(heat);
            _ = string.Format("{0}", massFlow * enthalpy);
            """));

        StringAssert.Contains(fixedSource, """_ = $"Q = {heat.ToString()}";""");
        StringAssert.Contains(fixedSource, """_ = $"Q = {heat.ToString("F2")}";""");
        StringAssert.Contains(fixedSource, """_ = $"Q = {heat.ToString("F2"),8}";""");
        StringAssert.Contains(fixedSource, """_ = $"Q = {(massFlow * enthalpy).ToString()}";""");
        StringAssert.Contains(fixedSource, """_ = $"Q = {(massFlow * enthalpy).ToString("S2")}";""");
        StringAssert.Contains(fixedSource, """_ = "Q = " + heat.ToString();""");
        StringAssert.Contains(fixedSource, """_ = "Q = " + (massFlow * enthalpy).ToString();""");
        StringAssert.Contains(fixedSource, "Console.WriteLine(heat.ToString());");
        StringAssert.Contains(fixedSource, """_ = string.Format("{0}", (massFlow * enthalpy).ToString());""");

        // Fixed means fixed: it compiles and nothing is reported any more
        await VerifyAsync(fixedSource);
    }

    [TestMethod]
    public async Task NoFix_WhenTheUnitIsNotKnown()
    {
        var source = """
            using EngineeringUnits.Fast;

            public static class Snippet
            {
                static string Show(UnknownUnit value) => $"{value}";
            }
            """;

        Assert.AreEqual(source, await FixAllAsync(source));
    }

    /// <summary>Applies the fix to one EUF0010 at a time until none is left that has one.</summary>
    private static async Task<string> FixAllAsync(string source)
    {
        using var workspace = new AdhocWorkspace();
        var document = workspace
            .AddProject("FixTest", LanguageNames.CSharp)
            .WithMetadataReferences(AnalyzerVerifier.References)
            .WithCompilationOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable))
            .WithParseOptions(new CSharpParseOptions(LanguageVersion.Latest))
            .AddDocument("Snippet.cs", source);

        var provider = new PrintUnitCodeFixProvider();

        for (var round = 0; round < 50; round++)
        {
            var compilation = await document.Project.GetCompilationAsync();
            var diagnostics = (await compilation!.WithAnalyzers([new FastDimensionAnalyzer()]).GetAnalyzerDiagnosticsAsync())
                .Where(d => provider.FixableDiagnosticIds.Contains(d.Id))
                .OrderBy(d => d.Location.SourceSpan.Start);

            CodeAction? action = null;
            foreach (var diagnostic in diagnostics)
            {
                await provider.RegisterCodeFixesAsync(new CodeFixContext(document, diagnostic, (a, _) => action ??= a, CancellationToken.None));
                if (action is not null)
                    break;
            }

            if (action is null)
                return (await document.GetTextAsync()).ToString();

            var operations = await action.GetOperationsAsync(CancellationToken.None);
            document = operations.OfType<ApplyChangesOperation>().Single().ChangedSolution.GetDocument(document.Id)!;
        }

        Assert.Fail("The fix keeps finding something to fix");
        return "";
    }
}
