using PANiXiDA.Core.Analyzers.Shared.Diagnostics;
using PANiXiDA.Core.Analyzers.UnitTests.Workspace;

using static PANiXiDA.Core.Analyzers.UnitTests.Workspace.ConventionWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions.Time;

public sealed class CurrentTimeTests
{
    [Fact(DisplayName = "Only explicit constructors can read direct UTC and local clock access is always rejected")]
    public async Task CurrentTime()
    {
        const string code = """
            using Clock = System.DateTimeOffset;
            using static System.DateTime;
            class C
            {
                DateTime field = DateTime.UtcNow;
                static C() => _ = Clock.UtcNow;
                C(TimeProvider provider)
                {
                    _ = DateTime.UtcNow;
                    _ = DateTime.Now;
                    _ = Clock.Now;
                    _ = DateTime.Today;
                    _ = provider.GetLocalNow();
                }

                void Run(TimeProvider provider)
                {
                    _ = provider.GetUtcNow();
                    _ = Clock.UtcNow;
                    _ = UtcNow;
                    _ = provider?.GetLocalNow();
                    _ = Other.Now;
                }
            }
            class Other { public static int Now => 0; }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.ShouldAllBe(item => item.Id == CoreDiagnosticIds.CurrentTime);
        diagnostics.Select(Text).ShouldBe(["DateTime.UtcNow", "DateTime.Now", "Clock.Now", "DateTime.Today", "provider.GetLocalNow()", "Clock.UtcNow", "UtcNow", ".GetLocalNow()"]);
    }

    [Fact(DisplayName = "Constructor callbacks and local functions do not inherit the direct UTC exemption")]
    public async Task DeferredTime()
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            class C
            {
                C()
                {
                    _ = DateTime.UtcNow;
                    Func<DateTime> lambda = () => DateTime.UtcNow;
                    Func<DateTime> anonymous = delegate { return DateTime.UtcNow; };
                    DateTime Local() => DateTime.UtcNow;
                }
            }
            """);

        var diagnostics = await AnalyzeAsync(document.Project);

        diagnostics.Select(item => item.Id).ShouldBe([CoreDiagnosticIds.CurrentTime, CoreDiagnosticIds.CurrentTime, CoreDiagnosticIds.CurrentTime]);
    }

    [Fact(DisplayName = "Instance properties and fields named after clock members are ignored")]
    public async Task OtherProperties()
    {
        const string code = """
            class C
            {
                int Today => 1;
                const int Now = 2;
                int Read() => Now + Today;
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.ShouldBeEmpty();
    }
}
