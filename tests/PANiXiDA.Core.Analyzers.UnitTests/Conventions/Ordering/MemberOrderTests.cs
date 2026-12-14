using PANiXiDA.Core.Analyzers.Shared.Diagnostics;
using PANiXiDA.Core.Analyzers.UnitTests.Workspace;

using static PANiXiDA.Core.Analyzers.UnitTests.Workspace.OrderingWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions.Ordering;

public sealed class MemberOrderTests
{
    [Fact(DisplayName = "Only adjacent inversions are reported on the later declaration in each partial part")]
    public async Task AdjacentPairs()
    {
        const string source = """
            partial class C
            {
                private void Z() { }
                public void B() { }
                public void A() { }
            }

            partial class C
            {
                public int P => 1;
                private int number;
            }
            """;

        var diagnostics = await Analyze(source);

        diagnostics.Length.ShouldBe(2);
        diagnostics.ShouldAllBe(item => item.Id == CoreDiagnosticIds.MemberOrder);
        diagnostics.Select(ConventionWorkspace.Text).ShouldBe(["public", "private"]);
        diagnostics[0].GetMessage().ShouldContain("accessibility");
        diagnostics[1].GetMessage().ShouldContain("member kind");
    }

    [Fact(DisplayName = "An unfinished declaration does not participate in either adjacent comparison")]
    public async Task IncompleteMember()
    {
        const string source = "class C { private void M() { } public ; public int P => 1; }";

        var diagnostics = await Analyze(source, expectErrors: true);

        diagnostics.ShouldBeEmpty();
    }
}
