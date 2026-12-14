using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

using PANiXiDA.Core.Analyzers.Conventions.Cancellation;
using PANiXiDA.Core.Analyzers.Shared.Cancellation;

namespace PANiXiDA.Core.Analyzers.Conventions.Ordering;

internal static class CancellationTokenOrder
{
    internal static void AnalyzeParameter(SyntaxNodeAnalysisContext context, ParameterSyntax syntax)
    {
        if (context.SemanticModel.GetDeclaredSymbol(syntax, context.CancellationToken) is IParameterSymbol
            {
                ContainingSymbol: IMethodSymbol method
            } parameter &&
            parameter.Ordinal < method.Parameters.Length - 1 &&
            CancellationTokenFacts.IsToken(parameter.Type) &&
            !CancellationTokenParameters.HasFixedSignature(method))
        {
            context.ReportDiagnostic(Diagnostic.Create(CoreRules.TokenParameterOrder, syntax.Identifier.GetLocation(), parameter.Name));
        }
    }

    internal static void AnalyzeArguments(SyntaxNodeAnalysisContext context, ArgumentListSyntax list)
    {
        if (list.Arguments.Count < 2 ||
            list.Parent is not (InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax or ConstructorInitializerSyntax))
        {
            return;
        }

        var operation = context.SemanticModel.GetOperation(list.Parent, context.CancellationToken);
        var (_, arguments) = CancellationTokenFacts.GetCall(operation);
        var last = list.Arguments[list.Arguments.Count - 1];
        foreach (var argument in arguments)
        {
            if (argument.Parameter is { } parameter && CancellationTokenFacts.IsToken(parameter.Type) &&
                argument.Syntax.SpanStart < last.SpanStart &&
                list.Arguments.Any(source => source.Span.Contains(argument.Syntax.Span)))
            {
                context.ReportDiagnostic(Diagnostic.Create(CoreRules.TokenArgumentOrder, argument.Syntax.GetLocation(), parameter.Name));
                return;
            }
        }
    }
}
