using static PANiXiDA.Core.Analyzers.UnitTests.Workspace.ConventionWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions.Cancellation;

public sealed class TokenControlFlowTests
{
    [Fact(DisplayName = "Every path reaching a call must supply an incoming token")]
    public async Task Branches()
    {
        const string code = """
            class C
            {
                void Run(CancellationToken first, CancellationToken second, bool replace)
                {
                    CancellationToken token;
                    if (replace) token = first;
                    else if (false) token = new CancellationToken();
                    else token = second;
                    _ = Task.Delay(1, token);
                    if (replace) token = new CancellationToken();
                    _ = Task.Delay(2, token);
                    token = first;
                    _ = Task.Delay(3, token);
                    if (replace)
                    {
                        token = new CancellationToken();
                        return;
                    }
                    _ = Task.Delay(4, token);
                    var other = new CancellationToken();
                    if (replace) other = first;
                    _ = Task.Delay(5, other);
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.Select(Text).ShouldBe(["Task.Delay(2, token)", "Task.Delay(5, other)"]);
    }

    [Fact(DisplayName = "Loop back edges and exception handlers can replace previously valid tokens")]
    public async Task NonLinearFlow()
    {
        const string code = """
            class C
            {
                void Loop(CancellationToken ct, bool repeat)
                {
                    var token = ct;
                    while (repeat)
                    {
                        _ = Task.Delay(1, token);
                        token = new CancellationToken();
                    }
                }
                void Finally(CancellationToken ct)
                {
                    try { _ = Task.Yield(); }
                    finally { ct = new CancellationToken(); }
                    _ = Task.Delay(2, ct);
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.Select(Text).ShouldBe(["Task.Delay(1, token)", "Task.Delay(2, ct)"]);
    }

    [Fact(DisplayName = "Writes in a closure invalidate a captured token even when the callback runs later")]
    public async Task ClosureWrites()
    {
        const string code = """
            class C
            {
                void M(CancellationToken ct, CancellationToken backup, object value)
                {
                    void Replace() => ct = new CancellationToken();
                    Replace();
                    _ = Task.Delay(1, ct);
                    var local = new CancellationToken();
                    Action pending = () => Task.Delay(3, local);
                    local = backup;
                    Action read = () => Task.Delay(2, backup);
                    backup = new CancellationToken();
                    read();
                    if (value is CancellationToken unknown)
                    {
                        Action use = () => Task.Delay(4, unknown);
                        use();
                        unknown = backup;
                    }
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.Select(Text).ShouldBe(["Task.Delay(1, ct)", "Task.Delay(3, local)", "Task.Delay(2, backup)", "Task.Delay(4, unknown)"]);
    }

    [Fact(DisplayName = "Reinitializing an alias in a loop and capturing a definitely assigned local preserve the caller")]
    public async Task FreshLocal()
    {
        const string code = """
            class C
            {
                void Run(CancellationToken ct, bool repeat)
                {
                    CancellationToken supplied;
                    supplied = ct;
                    Action read = () => Task.Delay(1, supplied);
                    while (repeat)
                    {
                        var copy = ct;
                        _ = Task.Delay(2, copy);
                        copy = new CancellationToken();
                    }
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.ShouldBeEmpty();
    }

    [Fact(DisplayName = "A nested local lifetime cannot hide token replacement inside a finally block")]
    public async Task NestedFinally()
    {
        const string code = """
            class C
            {
                void Run(CancellationToken ct)
                {
                    try { _ = Task.Yield(); }
                    finally
                    {
                        var replacement = new CancellationToken();
                        ct = replacement;
                    }
                    _ = Task.Delay(1, ct);
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.Select(Text).ShouldBe(["Task.Delay(1, ct)"]);
    }

    [Fact(DisplayName = "A catch with a nested local observes changes made before the exception")]
    public async Task NestedCatch()
    {
        const string code = """
            class C
            {
                void Run(CancellationToken ct)
                {
                    try
                    {
                        ct = new CancellationToken();
                        throw new Exception();
                    }
                    catch
                    {
                        var copy = ct;
                        _ = Task.Delay(1, copy);
                    }
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.Select(Text).ShouldBe(["Task.Delay(1, copy)"]);
    }

    [Fact(DisplayName = "A read inside finally sees the replaced input while unrelated disposal preserves normal flow")]
    public async Task FinallyReads()
    {
        const string code = """
            class C
            {
                void Run(CancellationToken ct)
                {
                    try { ct = new CancellationToken(); }
                    finally { _ = Task.Delay(1, ct); }
                }
                void Dispose(CancellationToken ct)
                {
                    using var timeout = new CancellationTokenSource();
                    var token = timeout.Token;
                    token = ct;
                    _ = Task.Delay(2, token);
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.Select(Text).ShouldBe(["Task.Delay(1, ct)"]);
    }
}
