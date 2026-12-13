using PANiXiDA.Core.Analyzers.Shared.Diagnostics;

using static PANiXiDA.Core.Analyzers.UnitTests.Workspace.ConventionWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions.AsyncSafety;

public sealed class AsyncVoidCallablesTests
{
    [Fact(DisplayName = "Async void methods and nested local functions are reported at their async modifiers")]
    public async Task Methods()
    {
        const string code = """
            partial class C
            {
                partial void Partial();
                async partial void Partial() => await Task.Yield();
                async void Run()
                {
                    static async void Local() => await Task.Yield();
                    Local();
                    await Task.Yield();
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.ShouldAllBe(item => item.Id == CoreDiagnosticIds.AsyncVoid);
        diagnostics.Select(Text).ShouldBe(["async", "async", "async"]);
        diagnostics.Select(item => item.Location.GetLineSpan().StartLinePosition.Line).ShouldBe([4, 5, 7]);
    }

    [Fact(DisplayName = "Void delegate conversions include event handlers, arguments, explicit casts and anonymous methods")]
    public async Task VoidDelegates()
    {
        const string code = """
            class C
            {
                delegate void Callback();
                event EventHandler Changed;
                void Register(Action callback) { }
                void Run()
                {
                    Register(async () => await Task.Yield());
                    Action<int> single = async x => await Task.Yield();
                    Callback callback = async delegate { await Task.Yield(); };
                    var cast = (Action)(async () => await Task.Yield());
                    Changed += async (_, _) => await Task.Yield();
                    var action = new Action(async delegate() { await Task.Yield(); });
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.ShouldAllBe(item => item.Id == CoreDiagnosticIds.AsyncVoid);
        diagnostics.Select(Text).ShouldBe(["async", "async", "async", "async", "async", "async"]);
    }

    [Fact(DisplayName = "Task-returning callables and synchronous void delegates remain valid")]
    public async Task TaskReturning()
    {
        const string code = """
            class C
            {
                void Register(Action callback) { }
                void Register(Func<Task> callback) { }
                async Task Run()
                {
                    static async ValueTask<int> Local() { await Task.Yield(); return 1; }
                    Func<Task> lambda = async () => await Task.Yield();
                    Func<Task> method = async delegate { await Task.Yield(); };
                    Func<int, Task<int>> single = async value => { await Task.Yield(); return value; };
                    Register(async () => await Task.Yield());
                    Action sync = () => { };
                    await Local();
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.ShouldBeEmpty();
    }
}
