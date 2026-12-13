using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

using PANiXiDA.Core.Analyzers.CodeFixes.Conventions.Arguments;
using PANiXiDA.Core.Analyzers.Shared.Arguments;
using PANiXiDA.Core.Analyzers.Shared.Cancellation;
using PANiXiDA.Core.Analyzers.Shared.Diagnostics;

using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace PANiXiDA.Core.Analyzers.CodeFixes.Conventions.Cancellation;

internal static class CancellationTokenEdits
{
    private const int AmbiguousTokenCount = 2;

    internal static Func<SyntaxNode, SyntaxNode>? Create(
        string id, ExpressionSyntax expression, SemanticModel model, CancellationToken token)
    {
        if (id is not (CoreDiagnosticIds.Sentinel or CoreDiagnosticIds.Forward) ||
            AvailableToken(expression, model) is not { } value)
        {
            return null;
        }

        if (id == CoreDiagnosticIds.Sentinel &&
            expression.Parent is ArgumentSyntax argument &&
            model.GetOperation(argument, token) is IArgumentOperation { Parameter: { } parameter } &&
            CancellationTokenFacts.IsToken(parameter.Type))
        {
            return rewritten => value.WithTriviaFrom(rewritten);
        }

        if (id != CoreDiagnosticIds.Forward ||
            expression is InvocationExpressionSyntax { Expression: MemberBindingExpressionSyntax } ||
            expression.ChildNodes().OfType<ArgumentListSyntax>().SingleOrDefault() is not { } list)
        {
            return null;
        }

        var (method, arguments) = CancellationTokenFacts.GetCall(model.GetOperation(expression, token));
        if (method is null || method.Parameters.Count(item => CancellationTokenFacts.IsToken(item.Type)) != 1 ||
            CancellationTokenFacts.OmittedTokens(method, arguments).FirstOrDefault() is not { } omitted)
        {
            return null;
        }

        var extra = Argument(value).WithNameColon(NamedArgumentEdits.ParameterName(omitted));
        var names = ArgumentNames(list, arguments);
        return rewritten =>
        {
            var current = rewritten.ChildNodes().OfType<ArgumentListSyntax>().Single();
            var updated = current.Arguments;
            foreach (var pair in names)
            {
                var argument = updated[pair.Key];
                updated = updated.Replace(argument, NamedArgumentEdits.WithName(argument, pair.Value));
            }

            return rewritten.ReplaceNode(current, current.WithArguments(updated.Add(extra)));
        };
    }

    private static Dictionary<int, NameColonSyntax> ArgumentNames(ArgumentListSyntax list, ImmutableArray<IArgumentOperation> arguments)
    {
        var names = new Dictionary<int, NameColonSyntax>();
        if (list.Arguments.Count + 1 == ArgumentConventions.NamedArgumentThreshold)
        {
            foreach (var argument in arguments.Where(item => !item.IsImplicit))
            {
                var syntax = (ArgumentSyntax)argument.Syntax;
                if (syntax.NameColon is null)
                {
                    names.Add(list.Arguments.IndexOf(syntax), NamedArgumentEdits.ParameterName(argument.Parameter!));
                }
            }
        }

        return names;
    }

    private static IdentifierNameSyntax? AvailableToken(ExpressionSyntax expression, SemanticModel model)
    {
        var candidates = CancellationTokenFacts.TokensInScope(model, expression.SpanStart).Take(AmbiguousTokenCount).ToArray();
        if (candidates.Length != 1 ||
            candidates[0] is not (ILocalSymbol or IParameterSymbol) ||
            !SymbolEqualityComparer.Default.Equals(candidates[0].ContainingSymbol, model.GetEnclosingSymbol(expression.SpanStart)) ||
            model.AnalyzeDataFlow(expression) is not { Succeeded: true } flow ||
            !flow.DefinitelyAssignedOnEntry.Contains(candidates[0], SymbolEqualityComparer.Default))
        {
            return null;
        }

        return (IdentifierNameSyntax)ParseName(NamedArgumentEdits.Escape(candidates[0].Name));
    }
}
