using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace PANiXiDA.Core.Analyzers.Conventions.Testing;

internal sealed class XunitAttributes(Compilation compilation)
{
    private const string Fact = "Xunit.FactAttribute";
    private const string Theory = "Xunit.TheoryAttribute";
    private const string Core = "xunit.core";
    private const string CoreV3 = "xunit.v3.core";
    private const string DisplayNameProperty = "DisplayName";

    private static readonly ImmutableArray<byte> PublicKeyToken = [0x8d, 0x05, 0xb1, 0xbb, 0x7a, 0x6f, 0xdb, 0x6c];

    private readonly ImmutableHashSet<ISymbol> testAttributes = compilation.GetTypesByMetadataName(Fact)
        .Concat(compilation.GetTypesByMetadataName(Theory))
        .Where(type => type.ContainingAssembly.Name is Core or CoreV3 &&
            type.ContainingAssembly.Identity.PublicKeyToken.SequenceEqual(PublicKeyToken))
        .ToImmutableHashSet<ISymbol>(SymbolEqualityComparer.Default);

    internal AttributeSyntax? Find(MethodDeclarationSyntax method, SemanticModel model, CancellationToken token)
    {
        foreach (var attribute in method.AttributeLists.SelectMany(list => list.Attributes))
        {
            for (var type = model.GetTypeInfo(attribute, token).Type as INamedTypeSymbol; type is not null; type = type.BaseType)
            {
                if (testAttributes.Contains(type))
                {
                    return attribute;
                }
            }
        }

        return null;
    }

    internal static string? DisplayName(AttributeSyntax attribute)
    {
        var argument = attribute.ArgumentList?.Arguments.FirstOrDefault(item =>
            item.NameEquals?.Name.Identifier.ValueText == DisplayNameProperty);
        return argument?.Expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression)
            ? literal.Token.ValueText : null;
    }
}
