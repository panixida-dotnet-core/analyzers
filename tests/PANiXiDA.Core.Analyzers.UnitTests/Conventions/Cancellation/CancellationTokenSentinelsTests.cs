using PANiXiDA.Core.Analyzers.Shared.Diagnostics;

using static PANiXiDA.Core.Analyzers.UnitTests.Workspace.ConventionWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions.Cancellation;

public sealed class CancellationTokenSentinelsTests
{
    [Fact(DisplayName = "Token sentinels include optional defaults, aliases and target-typed defaults")]
    public async Task Sentinels()
    {
        const string code = """
            using CT = System.Threading.CancellationToken;
            using static System.Threading.CancellationToken;
            interface I { void Run(CT token = default); }
            class C
            {
                CT Get() => default;
                void Run(CT token = default(CT))
                {
                    _ = token;
                    _ = default(CT);
                    _ = CT.None;
                    _ = None;
                    _ = default(int);
                    CT? nullable = default;
                    _ = Task.Delay(1, default(CT));
                }
            }
            """;

        var diagnostics = await Analyze(code, "/repo/tools/A.cs");

        diagnostics.ShouldAllBe(item => item.Id == CoreDiagnosticIds.Sentinel);
        diagnostics.Select(Text).ShouldBe(["default", "default", "default(CT)", "default(CT)", "CT.None", "None", "default(CT)"]);
    }

    [Fact(DisplayName = "Members named None on other types are not cancellation sentinels")]
    public async Task UnrelatedNone()
    {
        const string code = """
            class Other { public static int None => 0; }
            class C
            {
                int None => 1;
                void Run()
                {
                    _ = None;
                    _ = Other.None;
                    _ = ConsoleColor.Black;
                    _ = StringSplitOptions.None;
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.ShouldBeEmpty();
    }
}
