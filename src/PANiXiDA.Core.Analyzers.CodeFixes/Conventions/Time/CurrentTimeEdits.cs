using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

using PANiXiDA.Core.Analyzers.Shared.Time;

using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace PANiXiDA.Core.Analyzers.CodeFixes.Conventions.Time;

internal static class CurrentTimeEdits
{
    private const string SystemUtc = "global::" + TimeProviderNames.MetadataName + ".System." + TimeProviderNames.GetUtcNow + "()";
    private const string UtcDateTime = "." + nameof(DateTimeOffset.UtcDateTime);

    internal static Func<SyntaxNode, SyntaxNode>? Create(ExpressionSyntax expression, SemanticModel model, CancellationToken token)
    {
        if (model.GetSymbolInfo(expression, token).Symbol is IPropertySymbol { Name: TimeProviderNames.UtcNow } property &&
            model.Compilation.GetTypeByMetadataName(TimeProviderNames.MetadataName) is not null &&
            !HasInferredName(expression) &&
            !expression.Ancestors().OfType<InvocationExpressionSyntax>().Any(call => model.GetOperation(call, token) is INameOfOperation))
        {
            var suffix = property.Type.SpecialType == SpecialType.System_DateTime ? UtcDateTime : string.Empty;
            var utc = ParseExpression(SystemUtc + suffix);
            return rewritten => utc.WithTriviaFrom(rewritten);
        }

        return null;
    }

    private static bool HasInferredName(ExpressionSyntax expression)
    {
        while (expression.Parent is ParenthesizedExpressionSyntax parentheses)
        {
            expression = parentheses;
        }

        return expression.Parent is AnonymousObjectMemberDeclaratorSyntax { NameEquals: null }
            or ArgumentSyntax { NameColon: null, Parent: TupleExpressionSyntax };
    }
}
