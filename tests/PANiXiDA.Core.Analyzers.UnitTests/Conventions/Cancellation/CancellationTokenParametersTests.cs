using PANiXiDA.Core.Analyzers.Shared.Diagnostics;
using PANiXiDA.Core.Analyzers.UnitTests.Workspace;

using static PANiXiDA.Core.Analyzers.UnitTests.Workspace.ConventionWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions.Cancellation;

public sealed class CancellationTokenParametersTests
{
    [Fact(DisplayName = "Implemented parameters are checked by symbol including local functions, constructors and callbacks")]
    public async Task Parameters()
    {
        const string code = """
            interface I { void Run(CancellationToken t); }
            interface J { void Run(CancellationToken t); }
            abstract class Base { public abstract void M(CancellationToken token); }
            class C : Base, I, J
            {
                C(CancellationToken ctor) {}
                public override void M(CancellationToken token) {}
                public void Run(CancellationToken token) {}
                void J.Run(CancellationToken token) {}
                void Method(CancellationToken outer, CancellationToken captured)
                {
                    void Nested(CancellationToken local) => captured.ThrowIfCancellationRequested();
                    Action<CancellationToken> shadow = outer => outer.ThrowIfCancellationRequested();
                    Action<CancellationToken> lambda = arg => {};
                    Action<CancellationToken> anonymous = delegate(CancellationToken other) {};
                    Action<CancellationToken> typed = (CancellationToken explicitArg) => {};
                }
            }
            """;

        var diagnostics = await Analyze(code, "/repo/tests/A.cs");

        diagnostics.ShouldAllBe(item => item.Id == CoreDiagnosticIds.Unused);
        diagnostics.Select(Text).ShouldBe(["ctor", "outer", "local", "arg", "other", "explicitArg"]);
    }

    [Fact(DisplayName = "Postfix operators and unimplemented or expression-bodied local functions are distinguished")]
    public async Task LocalFunctions()
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            class C(CancellationToken primary)
            {
                void M(int index)
                {
                    Console.WriteLine(index++);
                    void Local(CancellationToken unused) => Console.WriteLine(index);
                    static extern void External(CancellationToken unused);
                }
            }
            """);

        var diagnostics = await AnalyzeAsync(document.Project);

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.Unused);
    }
}
