using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using PANiXiDA.Core.Analyzers.CodeFixes.Conventions.Arguments;
using PANiXiDA.Core.Analyzers.CodeFixes.Conventions.Cancellation;
using PANiXiDA.Core.Analyzers.CodeFixes.Conventions.Time;
using PANiXiDA.Core.Analyzers.Shared.Diagnostics;

namespace PANiXiDA.Core.Analyzers.CodeFixes.Conventions.Edits;

internal static class ConventionEdits
{
    internal static async Task<Document?> ApplyAsync(Document document, IEnumerable<Diagnostic> diagnostics, CancellationToken token)
    {
        var model = await document.GetSemanticModelAsync(token).ConfigureAwait(false);
        if (model is null)
        {
            return null;
        }

        var root = await model.SyntaxTree.GetRootAsync(token).ConfigureAwait(false);
        var edits = new Dictionary<SyntaxNode, Func<SyntaxNode, SyntaxNode>>();
        foreach (var diagnostic in diagnostics)
        {
            token.ThrowIfCancellationRequested();
            if (diagnostic.Location.SourceTree != model.SyntaxTree)
            {
                continue;
            }

            var node = root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: diagnostic.Id != CoreDiagnosticIds.NamedArgument);
            if (GetEdit(diagnostic.Id, node, model, token) is { } edit)
            {
                edits[node] = edit;
            }
        }

        await OverloadBinding.RemoveUnsafeEditsAsync(document, model, root, edits, token).ConfigureAwait(false);
        if (edits.Count == 0)
        {
            return null;
        }

        var changed = root.ReplaceNodes(edits.Keys, (original, rewritten) => edits[original](rewritten));
        return document.WithSyntaxRoot(changed);
    }

    private static Func<SyntaxNode, SyntaxNode>? GetEdit(string id, SyntaxNode node, SemanticModel model, CancellationToken token)
    {
        if (id == CoreDiagnosticIds.NamedArgument)
        {
            return NamedArgumentEdits.Create(node, model, token);
        }

        if (node is not ExpressionSyntax expression || HasInteriorComments(expression))
        {
            return null;
        }

        return id == CoreDiagnosticIds.CurrentTime
            ? CurrentTimeEdits.Create(expression, model, token)
            : CancellationTokenEdits.Create(id, expression, model, token);
    }

    private static bool HasInteriorComments(ExpressionSyntax expression) =>
        expression.DescendantTrivia().Any(trivia => expression.Span.Contains(trivia.Span) &&
            !trivia.IsKind(SyntaxKind.WhitespaceTrivia) && !trivia.IsKind(SyntaxKind.EndOfLineTrivia));
}
