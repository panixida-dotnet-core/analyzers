using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

using PANiXiDA.Core.Analyzers.Shared.Arguments;

using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace PANiXiDA.Core.Analyzers.CodeFixes.Conventions.Arguments;

internal static class NamedArgumentEdits
{
    private const string IdentifierEscape = "@";

    internal static Func<SyntaxNode, SyntaxNode>? Create(SyntaxNode node, SemanticModel model, CancellationToken token)
    {
        if (node is ArgumentSyntax { NameColon: null } argument &&
            model.GetOperation(argument, token) is IArgumentOperation { Parameter: { } parameter } operation &&
            ((CSharpParseOptions)argument.SyntaxTree.Options).LanguageVersion >= LanguageVersion.CSharp7_2 &&
            !ArgumentConventions.RequiresPositionalArguments(operation, model.Compilation))
        {
            var name = ParameterName(parameter);
            return rewritten => WithName((ArgumentSyntax)rewritten, name);
        }

        return null;
    }

    internal static ArgumentSyntax WithName(ArgumentSyntax argument, NameColonSyntax name) =>
        argument.WithoutLeadingTrivia().WithNameColon(name).WithLeadingTrivia(argument.GetLeadingTrivia());

    internal static NameColonSyntax ParameterName(IParameterSymbol parameter) =>
        NameColon((IdentifierNameSyntax)ParseName(Escape(parameter.Name))).WithTrailingTrivia(Space);

    internal static string Escape(string name) =>
        SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None || SyntaxFacts.GetContextualKeywordKind(name) != SyntaxKind.None
            ? IdentifierEscape + name : name;
}
