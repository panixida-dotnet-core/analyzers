using PANiXiDA.Core.Analyzers.Shared.Diagnostics;
using PANiXiDA.Core.Analyzers.UnitTests.Workspace;

using static PANiXiDA.Core.Analyzers.UnitTests.Workspace.ConventionWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions.AsyncSafety;

public sealed class BlockingAsyncCallsTests
{
    [Fact(DisplayName = "Every Task.Wait overload blocks including inherited and conditional calls")]
    public async Task WaitOverloads()
    {
        const string code = """
            class C
            {
                void Run(Task task, Task<int> other, CancellationToken ct)
                {
                    task.Wait();
                    task.Wait(10);
                    task.Wait(ct);
                    task.Wait(TimeSpan.Zero);
                    task.Wait(10, ct);
                    task.Wait(cancellationToken: ct, timeout: TimeSpan.Zero);
                    other.Wait();
                    task?.Wait();
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.ShouldAllBe(item => item.Id == CoreDiagnosticIds.BlockingAsyncCall);
        diagnostics.Select(Text).ShouldBe([
            "task.Wait()", "task.Wait(10)", "task.Wait(ct)", "task.Wait(TimeSpan.Zero)", "task.Wait(10, ct)",
            "task.Wait(cancellationToken: ct, timeout: TimeSpan.Zero)", "other.Wait()", ".Wait()"
        ]);
    }

    [Fact(DisplayName = "Result reads include conditional access, inherited properties and property patterns")]
    public async Task ResultReads()
    {
        const string code = """
            using Alias = System.Threading.Tasks.ValueTask<string>;
            class Derived : Task<int>
            {
                Derived() : base(() => 1) { }
                int Read() => Result;
                void Run(Task<int> task, Alias value)
                {
                    _ = task.Result;
                    _ = task?.Result;
                    _ = value.Result;
                    _ = task is { Result: 42 };
                    _ = nameof(task.Result);
                    _ = nameof(value.Result.Length);
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.ShouldAllBe(item => item.Id == CoreDiagnosticIds.BlockingAsyncCall);
        diagnostics.Select(Text).ShouldBe(["Result", "task.Result", ".Result", "value.Result", "Result"]);
    }

    [Theory(DisplayName = "Explicit GetResult is checked on raw and configured task awaiters even through a local")]
    [InlineData("Task")]
    [InlineData("Task<int>")]
    [InlineData("ValueTask")]
    [InlineData("ValueTask<int>")]
    public async Task Awaiters(string taskType)
    {
        var code = $$"""
            class C
            {
                void Run({{taskType}} task)
                {
                    task.GetAwaiter().GetResult();
                    task.ConfigureAwait(continueOnCapturedContext: false).GetAwaiter().GetResult();
                    var raw = task.GetAwaiter();
                    var configured = task.ConfigureAwait(continueOnCapturedContext: true).GetAwaiter();
                    raw.GetResult();
                    configured.GetResult();
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.ShouldAllBe(item => item.Id == CoreDiagnosticIds.BlockingAsyncCall);
        diagnostics.Select(Text).ShouldBe([
            "task.GetAwaiter().GetResult()",
            "task.ConfigureAwait(continueOnCapturedContext: false).GetAwaiter().GetResult()",
            "raw.GetResult()", "configured.GetResult()"
        ]);
    }

    [Fact(DisplayName = "Await, method groups, WaitAsync, WaitAll and WaitAny stay outside the blocking rule")]
    public async Task NonBlockingAndExcludedCalls()
    {
        const string code = """
            class C
            {
                async Task Run(Task task, ValueTask<int> value, CancellationToken ct)
                {
                    await task;
                    await task.ConfigureAwait(continueOnCapturedContext: false);
                    _ = await value;
                    _ = await value.ConfigureAwait(continueOnCapturedContext: true);
                    await task.WaitAsync(ct);
                    Action wait = task.Wait;
                    Action read = task.GetAwaiter().GetResult;
                    Task.WaitAll(task);
                    _ = Task.WaitAny(task);
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.ShouldBeEmpty();
    }

    [Fact(DisplayName = "Custom members, hidden members and lookalike awaiters are independent of framework symbols")]
    public async Task OtherSymbols()
    {
        const string code = """
            namespace System.Runtime.CompilerServices
            {
                public struct OtherTaskAwaiter { public void GetResult() { } }
                public struct TaskAwaiter { public void GetResult() { } }
            }
            class Derived : Task<int>
            {
                Derived() : base(() => 1) { }
                public new int Result => 42;
                public new void Wait() { }
                void Run()
                {
                    Wait();
                    _ = Result;
                    new System.Runtime.CompilerServices.OtherTaskAwaiter().GetResult();
                    new System.Runtime.CompilerServices.TaskAwaiter().GetResult();
                    ((Task)this).Wait();
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.BlockingAsyncCall);
        Text(diagnostics[0]).ShouldBe("((Task)this).Wait()");
    }

    [Fact(DisplayName = "An unsigned project with the task extensions assembly name cannot supply framework symbols")]
    public async Task LookalikeAssembly()
    {
        const string code = """
            namespace System.Runtime.CompilerServices
            {
                public struct ValueTaskAwaiter { public void GetResult() { } }
            }
            class C
            {
                void Run() => new System.Runtime.CompilerServices.ValueTaskAwaiter().GetResult();
            }
            """;
        using var workspace = new ConventionWorkspace();
        var project = workspace.Add(code).Project.WithAssemblyName("System.Threading.Tasks.Extensions");

        var diagnostics = await AnalyzeAsync(project);

        diagnostics.ShouldBeEmpty();
    }
}
