using Microsoft.CodeAnalysis.CodeFixes;

using PANiXiDA.Core.Analyzers.Shared.Diagnostics;
using PANiXiDA.Core.Analyzers.CodeFixes.UnitTests.Workspace;

using static PANiXiDA.Core.Analyzers.CodeFixes.UnitTests.Workspace.ConventionWorkspace;

namespace PANiXiDA.Core.Analyzers.CodeFixes.UnitTests.Conventions.Time;

public sealed class CurrentTimeEditsTests
{
    [Fact(DisplayName = "Named members, tuple labels and existing argument names survive a fix")]
    public async Task ExplicitNames()
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            interface IService { void Run(int a, int b, CancellationToken token = default); }
            class C
            {
                void Run(IService service, CancellationToken ct)
                {
                    _ = new { Now = (DateTime.UtcNow) };
                    _ = (Now: DateTimeOffset.UtcNow, 1).Now;
                    service.Run(a: 1, b: 2);
                }
            }
            """);

        var solution = await FixAllAsync(document, [CoreDiagnosticIds.CurrentTime, CoreDiagnosticIds.Forward], null, FixAllScope.Document);

        (await AnalyzeAsync(solution.Projects.Single())).ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.Sentinel);
    }
}
