using System.Collections.Immutable;
using System.Composition;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace PANiXiDA.Core.Analyzers.CodeFixes;

/// <summary>Offers local, signature-preserving fixes for Core conventions.</summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(CoreCodeFixProvider)), Shared]
public sealed class CoreCodeFixProvider : CodeFixProvider
{
    /// <inheritdoc />
    public override ImmutableArray<string> FixableDiagnosticIds =>
        [Conventions.NamedArgument, Conventions.CurrentTime, Conventions.Sentinel, Conventions.Forward];

    /// <inheritdoc />
    public override FixAllProvider GetFixAllProvider() =>
        FixAllProvider.Create((context, document, diagnostics) =>
            ApplyAsync(document, diagnostics.Where(item => Matches(context, item)), context.CancellationToken));

    // The CLI can request a single ID with a null or unrelated action key.
    // IDE scopes can include all provider IDs and specify one action by key.
    private static bool Matches(FixAllContext context, Diagnostic item) =>
        context.DiagnosticIds.Count == 1 || context.CodeActionEquivalenceKey is null || context.CodeActionEquivalenceKey == item.Id;

    /// <inheritdoc />
    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics)
        {
            var updated = await ApplyAsync(context.Document, [diagnostic], context.CancellationToken).ConfigureAwait(false);
            if (updated is null)
            {
                continue;
            }

            var title = diagnostic.Id switch
            {
                Conventions.NamedArgument => "Name the argument",
                Conventions.CurrentTime => "Read UTC time from TimeProvider.System",
                _ => "Pass the available cancellation token"
            };
            context.RegisterCodeFix(CodeAction.Create(title, _ => Task.FromResult(updated), diagnostic.Id), diagnostic);
        }
    }

    private static async Task<Document?> ApplyAsync(Document document, IEnumerable<Diagnostic> diagnostics, CancellationToken token)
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

            var node = root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: diagnostic.Id != Conventions.NamedArgument);
            if (GetEdit(diagnostic.Id, node, model, token) is { } edit)
            {
                edits[node] = edit;
            }
        }

        await CheckBindingsAsync(document, model, root, edits, token).ConfigureAwait(false);
        if (edits.Count == 0)
        {
            return null;
        }

        // Apply nested edits from the inside out, retaining rewritten child nodes.
        var changed = root.ReplaceNodes(edits.Keys, (original, rewritten) => edits[original](rewritten));
        return document.WithSyntaxRoot(changed);
    }

    // Labels can expose reordered overloads and replacing a target-typed default
    // can enable generic inference. Check all changes to each call together.
    private static async Task CheckBindingsAsync(Document document, SemanticModel model, SyntaxNode root,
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

    private static Func<SyntaxNode, SyntaxNode>? GetEdit(string id, SyntaxNode node, SemanticModel model, CancellationToken token)
    {
        if (id == Conventions.NamedArgument && node is ArgumentSyntax { NameColon: null } argument &&
            model.GetOperation(argument, token) is IArgumentOperation { Parameter: { } parameter } &&
            CanNameArgument(argument, model, token))
        {
            var name = ParameterName(parameter);
            return rewritten => WithName((ArgumentSyntax)rewritten, name);
        }

        if (node is not ExpressionSyntax expression || HasInteriorComments(expression))
        {
            return null;
        }

        if (id == Conventions.CurrentTime &&
            model.GetSymbolInfo(expression, token).Symbol is IPropertySymbol { Name: "UtcNow" } property &&
            model.Compilation.GetTypeByMetadataName("System.TimeProvider") is not null &&
            !HasInferredName(expression) &&
            !expression.Ancestors().OfType<InvocationExpressionSyntax>().Any(call => model.GetOperation(call, token) is INameOfOperation))
        {
            var suffix = property.Type.SpecialType == SpecialType.System_DateTime ? ".UtcDateTime" : "";
            var utc = ParseExpression("global::System.TimeProvider.System.GetUtcNow()" + suffix);
            return rewritten => utc.WithTriviaFrom(rewritten);
        }

        return TokenEdit(id, expression, model, token);
    }

    private static bool CanNameArgument(ArgumentSyntax argument, SemanticModel model, CancellationToken token)
    {
        var version = ((CSharpParseOptions)argument.SyntaxTree.Options).LanguageVersion;
        if (version < LanguageVersion.CSharp7_2)
        {
            return false;
        }

        return version >= LanguageVersion.CSharp14 ||
            !argument.Ancestors().OfType<LambdaExpressionSyntax>()
                .Select(lambda => model.GetTypeInfo(lambda, token).ConvertedType)
                .OfType<INamedTypeSymbol>()
                .Any(type => type.Name == "Expression");
    }

    private static bool HasInferredName(ExpressionSyntax expression)
    {
        while (expression.Parent is ParenthesizedExpressionSyntax parentheses)
        {
            expression = parentheses;
        }

        return expression.Parent is AnonymousObjectMemberDeclaratorSyntax { NameEquals: null }
            or ArgumentSyntax { NameColon: null, Parent: TupleExpressionSyntax };
    }

    private static bool HasInteriorComments(ExpressionSyntax expression) =>
        expression.DescendantTrivia().Any(trivia => expression.Span.Contains(trivia.Span) &&
            !trivia.IsKind(SyntaxKind.WhitespaceTrivia) && !trivia.IsKind(SyntaxKind.EndOfLineTrivia));

    private static Func<SyntaxNode, SyntaxNode>? TokenEdit(
        string id, ExpressionSyntax expression, SemanticModel model, CancellationToken token)
    {
        if (id is not (Conventions.Sentinel or Conventions.Forward) ||
            AvailableToken(expression, model) is not { } value)
        {
            return null;
        }

        if (id == Conventions.Sentinel &&
            expression.Parent is ArgumentSyntax argument &&
            model.GetOperation(argument, token) is IArgumentOperation { Parameter: { } parameter } &&
            Conventions.IsToken(parameter.Type))
        {
            return rewritten => value.WithTriviaFrom(rewritten);
        }

        if (id != Conventions.Forward ||
            expression is InvocationExpressionSyntax { Expression: MemberBindingExpressionSyntax } ||
            expression.ChildNodes().OfType<ArgumentListSyntax>().SingleOrDefault() is not { } list)
        {
            return null;
        }

        var (method, arguments) = Conventions.GetCall(model.GetOperation(expression, token));
        if (method is null || method.Parameters.Count(item => Conventions.IsToken(item.Type)) != 1 ||
            Conventions.OmittedTokens(method, arguments).FirstOrDefault() is not { } omitted)
        {
            return null;
        }

        var extra = Argument(value).WithNameColon(ParameterName(omitted));
        var names = ArgumentNames(list, arguments);
        return rewritten =>
        {
            var current = rewritten.ChildNodes().OfType<ArgumentListSyntax>().Single();
            var updated = current.Arguments;
            foreach (var pair in names)
            {
                var argument = updated[pair.Key];
                updated = updated.Replace(argument, WithName(argument, pair.Value));
            }

            return rewritten.ReplaceNode(current, current.WithArguments(updated.Add(extra)));
        };
    }

    private static Dictionary<int, NameColonSyntax> ArgumentNames(ArgumentListSyntax list, ImmutableArray<IArgumentOperation> arguments)
    {
        var names = new Dictionary<int, NameColonSyntax>();
        // Adding a third argument also triggers the named argument convention.
        if (list.Arguments.Count == 2)
        {
            foreach (var argument in arguments.Where(item => !item.IsImplicit))
            {
                var syntax = (ArgumentSyntax)argument.Syntax;
                if (syntax.NameColon is null)
                {
                    names.Add(list.Arguments.IndexOf(syntax), ParameterName(argument.Parameter!));
                }
            }
        }

        return names;
    }

    private static IdentifierNameSyntax? AvailableToken(ExpressionSyntax expression, SemanticModel model)
    {
        // Fields and properties participate in diagnostics, but a getter can have side effects.
        var candidates = Conventions.TokensInScope(model, expression.SpanStart).Take(2).ToArray();
        if (candidates.Length != 1 ||
            candidates[0] is not (ILocalSymbol or IParameterSymbol) ||
            !SymbolEqualityComparer.Default.Equals(candidates[0].ContainingSymbol, model.GetEnclosingSymbol(expression.SpanStart)) ||
            model.AnalyzeDataFlow(expression) is not { Succeeded: true } flow ||
            !flow.DefinitelyAssignedOnEntry.Contains(candidates[0], SymbolEqualityComparer.Default))
        {
            return null;
        }

        return (IdentifierNameSyntax)ParseName(Escape(candidates[0].Name));
    }

    private static ArgumentSyntax WithName(ArgumentSyntax argument, NameColonSyntax name) =>
        argument.WithoutLeadingTrivia().WithNameColon(name).WithLeadingTrivia(argument.GetLeadingTrivia());

    private static NameColonSyntax ParameterName(IParameterSymbol parameter) =>
        NameColon((IdentifierNameSyntax)ParseName(Escape(parameter.Name))).WithTrailingTrivia(Space);

    private static string Escape(string name) =>
        SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None || SyntaxFacts.GetContextualKeywordKind(name) != SyntaxKind.None
            ? "@" + name : name;
}
