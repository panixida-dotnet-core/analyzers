using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Operations;

namespace PANiXiDA.Core.Analyzers.Shared.Arguments;

internal static class ArgumentConventions
{
    internal const int NamedArgumentThreshold = 3;
    private const string ExpressionTreeType = "System.Linq.Expressions.Expression`1";

    internal static bool RequiresPositionalArguments(IOperation? operation, Compilation compilation)
    {
        if (((CSharpCompilation)compilation).LanguageVersion >= LanguageVersion.CSharp14)
        {
            return false;
        }

        for (var current = operation; current is not null; current = current.Parent)
        {
            if (current is IAnonymousFunctionOperation { Parent: IConversionOperation { Type: INamedTypeSymbol type } } &&
                SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, compilation.GetTypeByMetadataName(ExpressionTreeType)))
            {
                return true;
            }
        }

        return false;
    }
}
