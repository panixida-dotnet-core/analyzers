using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

using PANiXiDA.Core.Analyzers.Shared.Cancellation;
using PANiXiDA.Core.Analyzers.Sources;

namespace PANiXiDA.Core.Analyzers.Conventions.Cancellation;

internal static class CancellationTokenForwarding
{
    private const string ParameterSeparator = ", ";

    internal static void Analyze(SyntaxNodeAnalysisContext context, SourceScope scope, IMethodSymbol method,
        ImmutableArray<IArgumentOperation> arguments)
    {
        var missing = CancellationTokenFacts.OmittedTokens(method, arguments).ToArray();
        if (missing.Length != 0)
        {
            var available = CancellationTokenFacts.TokensInScope(context.SemanticModel, context.Node.SpanStart).Any();
            if (available || scope == SourceScope.Production)
            {
                Report(context, available ? CoreRules.ForwardToken : CoreRules.RequireToken, method, missing);
            }
        }

        if (scope != SourceScope.Production || TokenSources.IsLink(method))
        {
            return;
        }

        var unrelated = arguments.Where(argument => argument.ArgumentKind == ArgumentKind.Explicit &&
                argument.Parameter is { RefKind: not RefKind.Out } parameter && CancellationTokenFacts.IsToken(parameter.Type) &&
                !TokenOrigin.IsForwarded(argument.Value, context.CancellationToken))
            .Select(argument => argument.Parameter!).ToArray();
        if (unrelated.Length != 0)
        {
            Report(context, CoreRules.RequireToken, method, unrelated);
        }
    }

    private static void Report(SyntaxNodeAnalysisContext context, DiagnosticDescriptor rule, IMethodSymbol method,
        IEnumerable<IParameterSymbol> parameters) =>
        context.ReportDiagnostic(Diagnostic.Create(rule, context.Node.GetLocation(),
            method.MethodKind == MethodKind.Constructor ? method.ContainingType.Name : method.Name,
            string.Join(ParameterSeparator, parameters.Select(parameter => parameter.Name))));
}
