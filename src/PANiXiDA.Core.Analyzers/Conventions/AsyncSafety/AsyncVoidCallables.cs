using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace PANiXiDA.Core.Analyzers.Conventions.AsyncSafety;

internal static class AsyncVoidCallables
{
    internal static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var keyword = context.Node.ChildTokens().FirstOrDefault(token => token.IsKind(SyntaxKind.AsyncKeyword));
        var model = context.SemanticModel;
        var cancellationToken = context.CancellationToken;
        var method = context.Node switch
        {
            _ when keyword.IsKind(SyntaxKind.None) => null,
            AnonymousFunctionExpressionSyntax anonymous => model.GetSymbolInfo(anonymous, cancellationToken).Symbol,
            _ => model.GetDeclaredSymbol(context.Node, cancellationToken)
        };

        if (method is IMethodSymbol { ReturnsVoid: true })
        {
            context.ReportDiagnostic(Diagnostic.Create(CoreRules.AsyncVoid, keyword.GetLocation()));
        }
    }
}
