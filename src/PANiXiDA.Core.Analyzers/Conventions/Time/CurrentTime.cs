using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

using PANiXiDA.Core.Analyzers.Shared.Time;

namespace PANiXiDA.Core.Analyzers.Conventions.Time;

internal static class CurrentTime
{
    private const string DateTimeType = "System.DateTime";
    private const string DateTimeOffsetType = "System.DateTimeOffset";

    internal static void AnalyzeProperty(SyntaxNodeAnalysisContext context, IdentifierNameSyntax identifier)
    {
        if (identifier.Identifier.ValueText is not (nameof(DateTime.Now) or nameof(DateTime.Today) or TimeProviderNames.UtcNow) ||
            context.SemanticModel.GetSymbolInfo(identifier, context.CancellationToken).Symbol is not IPropertySymbol { IsStatic: true } property ||
            property.ContainingType.ToDisplayString() is not (DateTimeType or DateTimeOffsetType) ||
            property.Name == TimeProviderNames.UtcNow && IsDirectConstructorRead(identifier))
        {
            return;
        }

        var access = identifier.Parent is MemberAccessExpressionSyntax member && member.Name == identifier
            ? (ExpressionSyntax)member : identifier;
        context.ReportDiagnostic(Diagnostic.Create(CoreRules.UseUtc, access.GetLocation(), access));
    }

    internal static void AnalyzeCall(SyntaxNodeAnalysisContext context, IMethodSymbol method)
    {
        if (method.Name == TimeProviderNames.GetLocalNow && method.ContainingType.ToDisplayString() == TimeProviderNames.MetadataName)
        {
            context.ReportDiagnostic(Diagnostic.Create(CoreRules.UseUtc, context.Node.GetLocation(), context.Node));
        }
    }

    private static bool IsDirectConstructorRead(IdentifierNameSyntax identifier) =>
        identifier.Ancestors().FirstOrDefault(node => node is BaseMethodDeclarationSyntax
            or LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax) is ConstructorDeclarationSyntax;
}
