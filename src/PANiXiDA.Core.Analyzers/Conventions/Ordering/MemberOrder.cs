using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace PANiXiDA.Core.Analyzers.Conventions.Ordering;

internal static class MemberOrder
{
    private const string KindOrder = "member kind";
    private const string AccessibilityOrder = "accessibility";
    private const string StaticOrder = "static";
    private const string ReadonlyOrder = "readonly";

    internal static void Analyze(SyntaxNodeAnalysisContext context, TypeDeclarationSyntax type)
    {
        var members = type.Members;
        for (var index = 1; index < members.Count; index++)
        {
            var previous = members[index - 1];
            var current = members[index];
            if (previous is IncompleteMemberSyntax || current is IncompleteMemberSyntax)
            {
                continue;
            }

            var before = MemberRank.Get(previous, type);
            var after = MemberRank.Get(current, type);
            if (before.CompareTo(after) <= 0)
            {
                continue;
            }

            var reason = ReadonlyOrder;
            if (before.Kind != after.Kind)
            {
                reason = KindOrder;
            }
            else if (before.Access != after.Access)
            {
                reason = AccessibilityOrder;
            }
            else if (before.Instance != after.Instance)
            {
                reason = StaticOrder;
            }

            var line = previous.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            context.ReportDiagnostic(Diagnostic.Create(CoreRules.MemberOrder, current.GetFirstToken().GetLocation(),
                current.Kind(), previous.Kind(), line, reason));
        }
    }
}
