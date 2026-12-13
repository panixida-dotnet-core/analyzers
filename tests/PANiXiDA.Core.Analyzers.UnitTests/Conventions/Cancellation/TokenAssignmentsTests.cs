using PANiXiDA.Core.Analyzers.Shared.Diagnostics;

using static PANiXiDA.Core.Analyzers.UnitTests.Workspace.ConventionWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions.Cancellation;

public sealed class TokenAssignmentsTests
{
    [Fact(DisplayName = "An alias snapshots the token before a parameter is overwritten")]
    public async Task Reassignment()
    {
        const string code = """
            class C
            {
                void Run(CancellationToken ct)
                {
                    var copy = ct;
                    _ = Task.Delay(1, ct);
                    ct = new CancellationTokenSource().Token;
                    _ = Task.Delay(2, ct);
                    _ = Task.Delay(3, copy);
                    _ = Task.Delay(4, ct = copy);
                    _ = Task.Delay(5, ct);
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.Select(Text).ShouldBe(["Task.Delay(2, ct)"]);
    }

    [Fact(DisplayName = "Mutable references, deconstruction and out values cannot prove the caller origin")]
    public async Task IndirectWrites()
    {
        const string code = """
            class C
            {
                static void Replace(ref CancellationToken ct) => ct = new CancellationToken();
                static void Set(out CancellationToken ct) => ct = new CancellationToken();
                void Run(CancellationToken a, CancellationToken b, CancellationToken c)
                {
                    var local = a;
                    Replace(ref local);
                    Set(out var other);
                    ref var alias = ref b;
                    alias = new CancellationToken();
                    (c, _) = (new CancellationToken(), 1);
                    _ = Task.Delay(1, local);
                    _ = Task.Delay(1, other);
                    _ = Task.Delay(1, b);
                    _ = Task.Delay(1, c);
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.Where(item => item.Id == CoreDiagnosticIds.Missing)
            .Select(Text).ShouldBe(["Task.Delay(1, local)", "Task.Delay(1, other)", "Task.Delay(1, b)", "Task.Delay(1, c)"]);
    }

    [Fact(DisplayName = "A conditional source assignment must preserve cancellation on the fallback path")]
    public async Task CoalescingAssignments()
    {
        const string code = """
            #nullable enable
            class C
            {
                void Run(CancellationTokenSource? source, CancellationTokenSource? linked, CancellationToken ct)
                {
                    source ??= new CancellationTokenSource();
                    _ = Task.Delay(1, source.Token);
                    linked ??= CancellationTokenSource.CreateLinkedTokenSource(ct);
                    _ = Task.Delay(2, linked.Token);
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.Select(Text).ShouldBe(["Task.Delay(1, source.Token)"]);
    }
}
