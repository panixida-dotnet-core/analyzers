using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

using PANiXiDA.Core.Analyzers.Shared.Cancellation;

namespace PANiXiDA.Core.Analyzers.Conventions.Cancellation;

internal static class CancellationTokenSentinels
{
    internal static void AnalyzeNone(SyntaxNodeAnalysisContext context, IdentifierNameSyntax identifier)
    {
        if (context.SemanticModel.GetSymbolInfo(identifier, context.CancellationToken).Symbol is IPropertySymbol { IsStatic: true } property &&
            CancellationTokenFacts.IsToken(property.ContainingType))
        {
            var access = identifier.Parent is MemberAccessExpressionSyntax member && member.Name == identifier
                ? (ExpressionSyntax)member : identifier;
            context.ReportDiagnostic(Diagnostic.Create(CoreRules.AvoidSentinel, access.GetLocation(), access));
        }
    }

    internal static void AnalyzeDefault(SyntaxNodeAnalysisContext context, ExpressionSyntax expression)
    {
        var info = context.SemanticModel.GetTypeInfo(expression, context.CancellationToken);
        if (CancellationTokenFacts.IsToken(info.ConvertedType) || CancellationTokenFacts.IsToken(info.Type))
        {
            context.ReportDiagnostic(Diagnostic.Create(CoreRules.AvoidSentinel, expression.GetLocation(), expression));
        }
    }
}
