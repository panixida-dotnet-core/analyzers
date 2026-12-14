using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace PANiXiDA.Core.Analyzers.Conventions.Testing;

internal static class TestSections
{
    private const int SectionBreaks = 2;
    private const string Should = "Should";
    private const string Assert = "Assert";
    private const string Check = "Check";
    private const string Received = "Received";
    private const string DidNotReceive = "DidNotReceive";

    internal static bool HasFinalAssertion(BlockSyntax? body, CancellationToken token)
    {
        if (body is null)
        {
            return false;
        }

        var text = body.SyntaxTree.GetText(token);
        var statements = body.Statements;
        var asserted = false;
        for (var index = statements.Count - 1; index > 0; index--)
        {
            var statement = statements[index];
            asserted |= statement.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().Any(IsAssertion);
            var separator = TextSpan.FromBounds(statements[index - 1].Span.End, statement.SpanStart);
            if (text.ToString(separator).Count(character => character == '\n') >= SectionBreaks)
            {
                return asserted;
            }
        }

        return false;
    }

    private static bool IsAssertion(InvocationExpressionSyntax invocation)
    {
        var name = invocation.Expression switch
        {
            MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
            _ => string.Empty
        };

        return name.IndexOf(Should, StringComparison.Ordinal) >= 0 ||
            name.StartsWith(Assert, StringComparison.Ordinal) ||
            invocation.Expression is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: Assert } } ||
            name is Check or Received or DidNotReceive;
    }
}
