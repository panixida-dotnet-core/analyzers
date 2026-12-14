using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

using PANiXiDA.Core.Analyzers.Sources;

namespace PANiXiDA.Core.Analyzers.Conventions.Nullability;

/// <summary>Checks the source of a null-forgiving expression through parentheses, casts and nested suppressions.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NullForgivingAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [CoreRules.SuppressedNull];

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var sources = new AuthorSources(start.Options.AnalyzerConfigOptionsProvider.GlobalOptions);
            var exceptions = new InitializationExceptions(start.Compilation);
            start.RegisterSyntaxNodeAction(node =>
            {
                var suppression = (PostfixUnaryExpressionSyntax)node.Node;
                if (sources.IsProductionDocument(suppression.SyntaxTree.FilePath) &&
                    HasNullSource(suppression.Operand, node.SemanticModel, node.CancellationToken) &&
                    !exceptions.Allows(suppression, node.SemanticModel, node.CancellationToken))
                {
                    node.ReportDiagnostic(Diagnostic.Create(CoreRules.SuppressedNull, suppression.GetLocation()));
                }
            }, SyntaxKind.SuppressNullableWarningExpression);
        });
    }

    private static bool HasNullSource(ExpressionSyntax operand, SemanticModel model, CancellationToken token) =>
        operand switch
        {
            ParenthesizedExpressionSyntax parentheses => HasNullSource(parentheses.Expression, model, token),
            CastExpressionSyntax cast => HasNullSource(cast.Expression, model, token),
            PostfixUnaryExpressionSyntax nested when nested.IsKind(SyntaxKind.SuppressNullableWarningExpression) =>
                HasNullSource(nested.Operand, model, token),
            DefaultExpressionSyntax => CanBeNull(model.GetTypeInfo(operand, token).Type),
            LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.DefaultLiteralExpression) =>
                CanBeNull(model.GetTypeInfo(operand, token).ConvertedType),
            _ => model.GetConstantValue(operand, token) is { HasValue: true, Value: null }
        };

    private static bool CanBeNull(ITypeSymbol? type) =>
        type is not { IsValueType: true } || type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;
}
