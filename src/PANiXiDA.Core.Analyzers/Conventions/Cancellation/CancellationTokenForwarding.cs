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
        var invocation = context.Node;
        var missing = CancellationTokenFacts.OmittedTokens(method, arguments).Select(parameter => parameter.Name).ToArray();
        if (missing.Length == 0)
        {
            return;
        }

        var available = CancellationTokenFacts.TokensInScope(context.SemanticModel, invocation.SpanStart).Any();
        if (available || scope == SourceScope.Production)
        {
            context.ReportDiagnostic(Diagnostic.Create(available ? CoreRules.ForwardToken : CoreRules.RequireToken,
                invocation.GetLocation(), method.MethodKind == MethodKind.Constructor ? method.ContainingType.Name : method.Name,
                string.Join(ParameterSeparator, missing)));
        }
    }
}
