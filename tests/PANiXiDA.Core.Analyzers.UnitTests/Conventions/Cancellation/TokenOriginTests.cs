using PANiXiDA.Core.Analyzers.Shared.Diagnostics;

using static PANiXiDA.Core.Analyzers.UnitTests.Workspace.ConventionWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions.Cancellation;

public sealed class TokenOriginTests
{
    [Theory(DisplayName = "A supplied receiver is checked for caller origin only in authored production code")]
    [InlineData("/repo/src/Example.cs", 3)]
    [InlineData("/repo/tests/Example.cs", 0)]
    [InlineData("/repo/tools/Example.cs", 0)]
    [InlineData("/repo/src/Migrations/Example.cs", 0)]
    [InlineData("/repo/src/Generated/Example.cs", 0)]
    public async Task ExtensionReceivers(string path, int errors)
    {
        const string code = """
            static class Actions
            {
                static CancellationToken GetToken() => new CancellationTokenSource().Token;
                static void Run(this CancellationToken token) => token.ThrowIfCancellationRequested();
                static void Run(int value) { }
                static void M(CancellationToken incomingToken)
                {
                    incomingToken.Run();
                    Actions.Run(incomingToken);
                    Actions.Run(42);
                    GetToken().Run();
                    Actions.Run(GetToken());
                    new CancellationTokenSource().Token.Run();
                }
            }
            """;

        var diagnostics = await Analyze(code, path);

        diagnostics.Length.ShouldBe(errors);
        diagnostics.ShouldAllBe(item => item.Id == CoreDiagnosticIds.Missing);
    }

    [Fact(DisplayName = "Each named token argument needs its own caller source regardless of argument order")]
    public async Task MultipleArguments()
    {
        const string code = """
            interface I { void Copy(CancellationToken first, CancellationToken second); }
            class C
            {
                void Run(I target, CancellationToken a, CancellationToken b, bool choose)
                {
                    var other = new CancellationTokenSource().Token;
                    target.Copy(second: b, first: a);
                    target.Copy(second: other, first: b);
                    target.Copy(a, choose ? a : b);
                    target.Copy(a, choose ? a : other);
                    target.Copy(choose ? other : b, a);
                    target.Copy(choose switch { true => a, _ => b }, a);
                    target.Copy(choose switch { true => other, _ => b }, a);
                    target.Copy((CancellationToken)a, choose ? b : throw new Exception());
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.ShouldAllBe(item => item.Id == CoreDiagnosticIds.Missing);
        diagnostics.Select(item => item.GetMessage().Split(' ').Last()).ShouldBe(["second", "second", "first", "first"]);
    }

    [Fact(DisplayName = "Explicit arguments in constructors and initializers follow the same origin policy as calls")]
    public async Task ConstructorSources()
    {
        const string code = """
            class Resource
            {
                public Resource(CancellationToken ct) => ct.ThrowIfCancellationRequested();
                public Resource() : this(new CancellationToken()) { }
            }
            class Child : Resource
            {
                Child(CancellationToken ct) : base(ct) { }
                Child() : base(new CancellationToken()) { }
                void Run(CancellationToken ct)
                {
                    Resource good = new(ct);
                    Resource bad = new(new CancellationToken());
                    _ = new Resource(new CancellationTokenSource().Token);
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.ShouldAllBe(item => item.Id == CoreDiagnosticIds.Missing);
        diagnostics.Length.ShouldBe(4);
    }

    [Fact(DisplayName = "Sentinels stay under their dedicated rule while unrelated token values require manual review")]
    public async Task SentinelOwnership()
    {
        const string code = """
            class C
            {
                void Run()
                {
                    _ = Task.Delay(1, CancellationToken.None);
                    _ = Task.Delay(1, default(CancellationToken));
                    var empty = CancellationToken.None;
                    _ = Task.Delay(1, empty);
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.Count(item => item.Id == CoreDiagnosticIds.Sentinel).ShouldBe(3);
        diagnostics.Where(item => item.Id == CoreDiagnosticIds.Missing).Select(Text).ShouldBe(["Task.Delay(1, empty)"]);
    }

    [Fact(DisplayName = "Large expression trees have a bounded analysis cost and fail closed")]
    public async Task AnalysisBudget()
    {
        var aliases = string.Join(Environment.NewLine, Enumerable.Range(1, 270)
            .Select(index => $"var token{index} = token{index - 1};"));
        var code = $$"""
            class C
            {
                void Run(CancellationToken token0)
                {
                    {{aliases}}
                    _ = Task.Delay(1, token270);
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.Missing);
    }

    [Fact(DisplayName = "Inline coalescing requires both the existing token source and its fallback to carry cancellation")]
    public async Task CoalescingExpressions()
    {
        const string code = """
            #nullable enable
            class C
            {
                void Run(CancellationTokenSource? input, CancellationTokenSource backup)
                {
                    CancellationTokenSource? detached = new CancellationTokenSource();
                    _ = Task.Delay(1, (input ?? backup).Token);
                    _ = Task.Delay(2, (input ?? new CancellationTokenSource()).Token);
                    _ = Task.Delay(3, (detached ?? backup).Token);
                    _ = Task.Delay(4, (input ??= backup).Token);
                    _ = Task.Delay(5, (detached ??= backup).Token);
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.Select(Text).ShouldBe([
            "Task.Delay(2, (input ?? new CancellationTokenSource()).Token)",
            "Task.Delay(3, (detached ?? backup).Token)",
            "Task.Delay(5, (detached ??= backup).Token)"
        ]);
    }
}
