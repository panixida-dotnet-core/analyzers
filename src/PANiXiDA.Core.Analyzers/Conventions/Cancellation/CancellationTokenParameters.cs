using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

using PANiXiDA.Core.Analyzers.Shared.Cancellation;

namespace PANiXiDA.Core.Analyzers.Conventions.Cancellation;

internal static class CancellationTokenParameters
{
    internal static void Analyze(SyntaxNodeAnalysisContext context, ParameterSyntax syntax)
    {
        var model = context.SemanticModel;
        var token = context.CancellationToken;
        if (model.GetDeclaredSymbol(syntax, token) is not IParameterSymbol parameter ||
            !CancellationTokenFacts.IsToken(parameter.Type) ||
            parameter.ContainingSymbol is not IMethodSymbol method || HasFixedSignature(method))
        {
            return;
        }

        var callable = syntax.Parent is ParameterListSyntax list ? list.Parent : syntax.Parent;
        if (callable is BaseMethodDeclarationSyntax { Body: not null } or BaseMethodDeclarationSyntax { ExpressionBody: not null }
            or LocalFunctionStatementSyntax { Body: not null } or LocalFunctionStatementSyntax { ExpressionBody: not null }
            or AnonymousFunctionExpressionSyntax &&
            !callable.DescendantNodes().OfType<IdentifierNameSyntax>().Any(identifier =>
                identifier.Identifier.ValueText == parameter.Name &&
                SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(identifier, token).Symbol, parameter)))
        {
            context.ReportDiagnostic(Diagnostic.Create(CoreRules.UseToken, syntax.Identifier.GetLocation(), parameter.Name));
        }
    }

    internal static bool HasFixedSignature(IMethodSymbol method) =>
        method.IsOverride || !method.ExplicitInterfaceImplementations.IsEmpty ||
        method.ContainingType.AllInterfaces.SelectMany(type => type.GetMembers(method.Name)).Any(member =>
            SymbolEqualityComparer.Default.Equals(method.ContainingType.FindImplementationForInterfaceMember(member), method));
}
