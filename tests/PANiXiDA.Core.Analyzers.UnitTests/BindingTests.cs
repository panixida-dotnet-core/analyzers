using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;

using static PANiXiDA.Core.Analyzers.UnitTests.ConventionWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests;

public sealed class BindingTests
{
    [Fact(DisplayName = "A cancellation token used as an extension receiver is already supplied")]
    public async Task TokenReceiver()
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            static class C
            {
                static void Check(this CancellationToken token) => token.ThrowIfCancellationRequested();
                static void M(CancellationToken ct) { ct.Check(); Check(ct); }
            }
            """);

        var diagnostics = await AnalyzeAsync(document.Project);

        diagnostics.ShouldBeEmpty();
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

        diagnostics.Select(item => item.Id).ShouldBe(["PCORE002", "PCORE002", "PCORE002"]);
    }

    [Fact(DisplayName = "Function pointers do not permit named arguments")]
    public async Task PointerCall()
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            unsafe class C
            {
                void Run(delegate*<int, int, bool, void> callback) => callback(1, 2, true);
            }
            """);
        var project = document.Project.WithCompilationOptions(
            ((CSharpCompilationOptions)document.Project.CompilationOptions!).WithAllowUnsafe(true));

        var diagnostics = await AnalyzeAsync(project);

        diagnostics.ShouldBeEmpty();
    }

    [Fact(DisplayName = "Fix All skips calls that become ambiguous after combining individually valid labels")]
    public async Task CompetingOverloads()
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            class C
            {
                static void F(bool enabled, object state) {}
                static void F(object state, bool enabled) {}
                void Run()
                {
                    F(true, null);
                    Console.WriteLine(false);
                }
            }
            """);

        var solution = await FixAllAsync(document, "PCORE001", FixAllScope.Document);

        var updated = solution.GetDocument(document.Id)!;
        var text = (await updated.GetTextAsync(Token)).ToString();
        text.ShouldContain("F(true, null)");
        text.ShouldContain("Console.WriteLine(value: false)");
        (await AnalyzeAsync(updated.Project)).Length.ShouldBe(2);
    }
}
