using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Simplification;

namespace EngineeringUnits.CodeFixes.Fast;

/// <summary>
/// The fix for EUF0010 (an UnknownUnit printed as [?]): call .ToString() on the value.<br></br>
/// <c>$"{heat}"</c>, <c>"Q = " + heat</c> and <c>Console.WriteLine(heat)</c> are not calls on the UnknownUnit, so the
/// analyzer can't redirect them to print the unit. <c>heat.ToString()</c> is one. A format in an interpolation moves
/// into the call: <c>$"{heat:F2}"</c> becomes <c>$"{heat.ToString("F2")}"</c>.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(PrintUnitCodeFixProvider)), Shared]
public sealed class PrintUnitCodeFixProvider : CodeFixProvider
{
    // The same texts as in FastDimensionAnalyzer - this assembly doesn't reference the analyzer
    private const string DiagnosticId = "EUF0010";
    private const string FixProperty = "EUFix";
    private const string FixWithToString = "ToString";

    private const string Title = "Call ToString() to print the unit";

    public override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create(DiagnosticId);

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (root is null)
            return;

        foreach (var diagnostic in context.Diagnostics)
        {
            // Only where .ToString() helps: not for a value whose unit the analyzer can't follow
            if (!diagnostic.Properties.TryGetValue(FixProperty, out var fix) || fix != FixWithToString)
                continue;

            if (root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true) is not ExpressionSyntax value)
                continue;

            context.RegisterCodeFix(
                CodeAction.Create(Title, cancellationToken => CallToStringAsync(context.Document, value, cancellationToken), equivalenceKey: Title),
                diagnostic);
        }
    }

    private static async Task<Document> CallToStringAsync(Document document, ExpressionSyntax value, CancellationToken cancellationToken)
    {
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (root is null)
            return document;

        // {(a * b)}: the brackets around the value are replaced with it
        while (value.Parent is ParenthesizedExpressionSyntax outer)
            value = outer;

        var inner = value;
        while (inner is ParenthesizedExpressionSyntax { Expression: var expression })
            inner = expression;

        // (a * b).ToString() needs its brackets, heat.ToString() doesn't: the simplifier removes the ones that aren't needed
        var receiver = SyntaxFactory.ParenthesizedExpression(inner.WithoutTrivia()).WithAdditionalAnnotations(Simplifier.Annotation);
        var toString = SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, receiver, SyntaxFactory.IdentifierName("ToString"));

        // $"{heat:F2}" -> $"{heat.ToString("F2")}": inside the call, the format is an argument
        if (value.Parent is InterpolationSyntax { FormatClause: { } format } hole && hole.Expression == value)
        {
            var argument = SyntaxFactory.Argument(SyntaxFactory.LiteralExpression(
                SyntaxKind.StringLiteralExpression,
                SyntaxFactory.Literal(format.FormatStringToken.ValueText)));

            var call = SyntaxFactory.InvocationExpression(toString, SyntaxFactory.ArgumentList(SyntaxFactory.SingletonSeparatedList(argument)));
            var newHole = hole.WithExpression(call.WithTriviaFrom(value)).WithFormatClause(null);
            return document.WithSyntaxRoot(root.ReplaceNode(hole, newHole));
        }

        return document.WithSyntaxRoot(root.ReplaceNode(value, SyntaxFactory.InvocationExpression(toString).WithTriviaFrom(value)));
    }
}
