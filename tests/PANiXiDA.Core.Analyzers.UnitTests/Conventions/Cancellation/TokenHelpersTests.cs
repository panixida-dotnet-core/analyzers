using PANiXiDA.Core.Analyzers.Shared.Diagnostics;
using PANiXiDA.Core.Analyzers.UnitTests.Workspace;

using static PANiXiDA.Core.Analyzers.UnitTests.Workspace.ConventionWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions.Cancellation;

public sealed class TokenHelpersTests
{
    [Fact(DisplayName = "Return values follow the bound overload and actual inputs across source files")]
    public async Task HelperReturns()
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            class C
            {
                void Run(CancellationToken incoming)
                {
                    _ = Task.Delay(1, Helpers.Select(incoming));
                    _ = Task.Delay(1, Helpers.Select(42));
                    _ = Task.Delay(1, incoming.Identity());
                    _ = Task.Delay(1, Helpers.Identity(Helpers.Identity(incoming)));
                    _ = Task.Delay(1, Helpers.Replace(incoming));
                    _ = Task.Delay(1, Helpers.Select(new CancellationToken()));
                }
            }
            """);
        var project = document.Project.AddDocument("Helpers.cs", """
            using System.Threading;
            static class Helpers
            {
                public static CancellationToken Identity(this CancellationToken token) => token;
                public static CancellationToken Select(CancellationToken token)
                {
                    var copy = token;
                    CancellationToken Other() => new CancellationToken();
                    return copy;
                }
                public static CancellationToken Select(int number) => new CancellationToken();
                public static CancellationToken Replace(CancellationToken token)
                {
                    if (token.IsCancellationRequested) return token;
                    return new CancellationTokenSource().Token;
                }
            }
            """, filePath: "/repo/src/Helpers.cs").Project;

        var diagnostics = await AnalyzeAsync(project);

        diagnostics.ShouldAllBe(item => item.Id == CoreDiagnosticIds.Missing);
        diagnostics.Select(Text).ShouldBe([
            "Task.Delay(1, Helpers.Select(42))", "Task.Delay(1, Helpers.Replace(incoming))",
            "Task.Delay(1, Helpers.Select(new CancellationToken()))", "Helpers.Select(new CancellationToken())"
        ]);
    }

    [Fact(DisplayName = "Unknown dispatch, unavailable bodies and recursive calls do not prove a source")]
    public async Task UnknownSources()
    {
        const string code = """
            interface I { CancellationToken Get(); }
            class C
            {
                virtual protected CancellationToken Choose(CancellationToken ct) => ct;
                static CancellationToken Cycle(CancellationToken ct) => Cycle(ct);
                static CancellationToken Fail() => throw new Exception();
                static extern CancellationToken Native();
                static CancellationToken VarArg(__arglist) => new CancellationToken();
                void Run(CancellationToken ct, I service, Func<CancellationToken> other)
                {
                    _ = Task.Delay(1, Choose(ct));
                    _ = Task.Delay(1, Cycle(ct));
                    _ = Task.Delay(1, service.Get());
                    _ = Task.Delay(1, other());
                    _ = Task.Delay(1, Fail());
                    _ = Task.Delay(1, Native());
                    _ = Task.Delay(1, VarArg(__arglist(ct)));
                    _ = Task.Delay(1, System.Linq.Enumerable.First(new[] { ct }));
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.ShouldAllBe(item => item.Id == CoreDiagnosticIds.Missing);
        diagnostics.Select(Text).ShouldBe(["Task.Delay(1, Choose(ct))", "Task.Delay(1, Cycle(ct))", "Task.Delay(1, service.Get())",
            "Task.Delay(1, other())", "Task.Delay(1, Fail())", "Task.Delay(1, Native())", "Task.Delay(1, VarArg(__arglist(ct)))",
            "Task.Delay(1, System.Linq.Enumerable.First(new[] { ct }))"]);
    }

    [Fact(DisplayName = "Local helpers and callbacks can capture caller aliases or receive their own token")]
    public async Task LocalFunctions()
    {
        const string code = """
            class C
            {
                void Run(CancellationToken stoppingToken)
                {
                    var copy = stoppingToken;
                    CancellationToken Read() => copy;
                    CancellationToken Pass(CancellationToken value) => value;
                    CancellationToken Make() => new CancellationToken();
                    void Send() => _ = Task.Delay(1, Read());
                    Action capture = () => Task.Delay(1, Pass(copy));
                    Action<CancellationToken> receive = value => Task.Delay(1, value);
                    Action unrelated = () => Task.Delay(1, Make());
                    void Drop() => _ = Task.Delay(1, Make());
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.Select(Text).ShouldBe(["Task.Delay(1, Make())", "Task.Delay(1, Make())"]);
    }

    [Fact(DisplayName = "A project reference with source symbols still belongs to a separate compilation")]
    public async Task ProjectReference()
    {
        using var workspace = new ConventionWorkspace();
        var library = workspace.Add("""
            public static class External
            {
                public static CancellationToken Pass(CancellationToken ct) => ct;
            }
            """, "/repo/src/External.cs").Project.WithAssemblyName("ExternalHelpers");
        var compilation = await library.GetCompilationAsync(Token);
        var caller = workspace.Add("""
            class C
            {
                void M(CancellationToken incoming) => _ = Task.Delay(1, External.Pass(incoming));
            }
            """).Project.AddMetadataReference(compilation!.ToMetadataReference());

        var diagnostics = await AnalyzeAsync(caller);

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.Missing);
    }

    [Fact(DisplayName = "Partial helpers bind arguments by ordinal to the implementation across documents")]
    public async Task PartialMethods()
    {
        using var workspace = new ConventionWorkspace();
        var caller = workspace.Add("""
            static partial class C
            {
                private static partial CancellationToken Pass(CancellationToken input);
                private static partial CancellationToken Replace(CancellationToken input);
                static void Run(CancellationToken ct)
                {
                    _ = Task.Delay(1, Pass(input: ct));
                    _ = Task.Delay(2, Pass(new CancellationToken()));
                    _ = Task.Delay(3, Replace(ct));
                }
            }
            """);
        var project = caller.Project.AddDocument("Implementation.cs", """
            using System.Threading;
            static partial class C
            {
                private static partial CancellationToken Pass(CancellationToken token) => token;
                private static partial CancellationToken Replace(CancellationToken token)
                {
                    token.ThrowIfCancellationRequested();
                    return new CancellationToken();
                }
            }
            """, filePath: "/repo/src/Implementation.cs").Project;

        var diagnostics = await AnalyzeAsync(project);

        diagnostics.Where(item => item.Id == CoreDiagnosticIds.Missing).Select(Text).ShouldBe([
            "Task.Delay(2, Pass(new CancellationToken()))", "Pass(new CancellationToken())", "Task.Delay(3, Replace(ct))"
        ]);
    }
}
