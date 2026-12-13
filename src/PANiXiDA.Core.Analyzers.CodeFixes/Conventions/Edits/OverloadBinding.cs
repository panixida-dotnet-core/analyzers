using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace PANiXiDA.Core.Analyzers.CodeFixes.Conventions.Edits;

internal static class OverloadBinding
{
    internal static async Task RemoveUnsafeEditsAsync(Document document, SemanticModel model, SyntaxNode root,
        Dictionary<SyntaxNode, Func<SyntaxNode, SyntaxNode>> edits, CancellationToken token)
    {
        int previousCount;
        do
        {
            token.ThrowIfCancellationRequested();
            previousCount = edits.Count;
            await RemoveReboundCallsAsync(document, model, root, edits, token).ConfigureAwait(false);
        }
        while (edits.Count > 0 && edits.Count < previousCount);
    }

    private static async Task RemoveReboundCallsAsync(Document document, SemanticModel model, SyntaxNode root,
        Dictionary<SyntaxNode, Func<SyntaxNode, SyntaxNode>> edits, CancellationToken token)
    {
        var byCall = edits.Keys.ToLookup(EditedCall);
        var markers = byCall.Where(group => group.Key is not null)
            .ToDictionary(group => group.Key!, _ => new SyntaxAnnotation());
        if (markers.Count == 0)
        {
            return;
        }

        var proposed = root.ReplaceNodes(edits.Keys.Union(markers.Keys), (original, updated) =>
        {
            var changed = edits.TryGetValue(original, out var edit) ? edit(updated) : updated;
            return markers.TryGetValue(original, out var marker) ? changed.WithAdditionalAnnotations(marker) : changed;
        });
        var updatedModel = (await document.WithSyntaxRoot(proposed).GetSemanticModelAsync(token).ConfigureAwait(false))!;
        var updatedRoot = await updatedModel.SyntaxTree.GetRootAsync(token).ConfigureAwait(false);
        foreach (var marker in markers)
        {
            var updated = updatedRoot.GetAnnotatedNodes(marker.Value).Single();
            var before = model.GetSymbolInfo(marker.Key, token).Symbol;
            var after = updatedModel.GetSymbolInfo(updated, token).Symbol;
            if (before is null || before.ToDisplayString() != after?.ToDisplayString())
            {
                foreach (var node in byCall[marker.Key])
                {
                    edits.Remove(node);
                }
            }
        }
    }

    private static SyntaxNode? EditedCall(SyntaxNode node) => node switch
    {
        ArgumentSyntax argument => argument.Parent!.Parent,
        InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax => node,
        { Parent: ArgumentSyntax { Parent: BaseArgumentListSyntax list } } => list.Parent,
        _ => null
    };
}
