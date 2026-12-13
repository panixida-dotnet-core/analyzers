using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace PANiXiDA.Core.Analyzers.CodeFixes.Conventions.Arguments;

internal static class NamedArgumentEdits
{
    private const string ExpressionTreeType = "Expression";
    private const string IdentifierEscape = "@";

    internal static Func<SyntaxNode, SyntaxNode>? Create(SyntaxNode node, SemanticModel model, CancellationToken token)
    {
        if (node is ArgumentSyntax { NameColon: null } argument &&
            model.GetOperation(argument, token) is IArgumentOperation { Parameter: { } parameter } &&
            CanNameArgument(argument, model, token))
        {
            var name = ParameterName(parameter);
            return rewritten => WithName((ArgumentSyntax)rewritten, name);
        }

        return null;
    }

    private static bool CanNameArgument(ArgumentSyntax argument, SemanticModel model, CancellationToken token)
    {
        var version = ((CSharpParseOptions)argument.SyntaxTree.Options).LanguageVersion;
        if (version < LanguageVersion.CSharp7_2)
        {
            return false;
        }

        return version >= LanguageVersion.CSharp14 ||
            !argument.Ancestors().OfType<LambdaExpressionSyntax>()
                .Select(lambda => model.GetTypeInfo(lambda, token).ConvertedType)
                .OfType<INamedTypeSymbol>()
                .Any(type => type.Name == ExpressionTreeType);
    }

    internal static ArgumentSyntax WithName(ArgumentSyntax argument, NameColonSyntax name) =>
        argument.WithoutLeadingTrivia().WithNameColon(name).WithLeadingTrivia(argument.GetLeadingTrivia());

    internal static NameColonSyntax ParameterName(IParameterSymbol parameter) =>
        NameColon((IdentifierNameSyntax)ParseName(Escape(parameter.Name))).WithTrailingTrivia(Space);

    internal static string Escape(string name) =>
        SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None || SyntaxFacts.GetContextualKeywordKind(name) != SyntaxKind.None
            ? IdentifierEscape + name : name;
}
