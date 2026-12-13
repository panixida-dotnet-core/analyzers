using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

using PANiXiDA.Core.Analyzers.Shared.Arguments;

namespace PANiXiDA.Core.Analyzers.Conventions.Arguments;

internal static class NamedArguments
{
    private const string NameOfOperator = "nameof";

    internal static void Analyze(SyntaxNodeAnalysisContext context, ArgumentListSyntax list)
    {
        if (list.Parent is InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: NameOfOperator } })
        {
            return;
        }

        var unnamed = list.Arguments.Where(arg => arg.NameColon is null &&
            (list.Arguments.Count >= ArgumentConventions.NamedArgumentThreshold || IsAmbiguous(arg.Expression))).ToArray();
        if (unnamed.Length == 0)
        {
            return;
        }

        var info = context.SemanticModel.GetSymbolInfo(list.Parent!, context.CancellationToken);
        var method = info.Symbol as IMethodSymbol ??
            (info.CandidateSymbols.Length == 1 ? info.CandidateSymbols[0] as IMethodSymbol : null);
        var operation = context.SemanticModel.GetOperation(list.Parent!, context.CancellationToken);
        if (operation is IFunctionPointerInvocationOperation ||
            ArgumentConventions.RequiresPositionalArguments(operation, context.Compilation) ||
            method?.ContainingType is { SpecialType: SpecialType.System_String } ||
            method?.Parameters.Any(parameter => parameter.IsParams) == true)
        {
            return;
        }

        foreach (var argument in unnamed)
        {
            context.ReportDiagnostic(Diagnostic.Create(CoreRules.NameArgument, argument.GetLocation()));
        }
    }

    private static bool IsAmbiguous(ExpressionSyntax expression) => expression switch
    {
        ParenthesizedExpressionSyntax parentheses => IsAmbiguous(parentheses.Expression),
        CastExpressionSyntax cast => IsAmbiguous(cast.Expression),
        PostfixUnaryExpressionSyntax postfix when postfix.IsKind(SyntaxKind.SuppressNullableWarningExpression)
            => IsAmbiguous(postfix.Operand),
        _ => expression.Kind() is SyntaxKind.NullLiteralExpression or SyntaxKind.DefaultLiteralExpression
            or SyntaxKind.DefaultExpression or SyntaxKind.TrueLiteralExpression or SyntaxKind.FalseLiteralExpression
    };
}
