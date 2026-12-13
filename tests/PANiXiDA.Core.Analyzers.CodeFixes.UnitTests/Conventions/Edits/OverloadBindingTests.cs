using Microsoft.CodeAnalysis.CodeFixes;

using PANiXiDA.Core.Analyzers.Shared.Diagnostics;
using PANiXiDA.Core.Analyzers.CodeFixes.UnitTests.Workspace;

using static PANiXiDA.Core.Analyzers.CodeFixes.UnitTests.Workspace.ConventionWorkspace;

namespace PANiXiDA.Core.Analyzers.CodeFixes.UnitTests.Conventions.Edits;

public sealed class OverloadBindingTests
{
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

        var solution = await FixAllAsync(document, CoreDiagnosticIds.NamedArgument, FixAllScope.Document);

        var updated = solution.GetDocument(document.Id)!;
        var text = (await updated.GetTextAsync(Token)).ToString();
        text.ShouldContain("F(true, null)");
        text.ShouldContain("Console.WriteLine(value: false)");
        (await AnalyzeAsync(updated.Project)).Length.ShouldBe(2);
    }

    [Fact(DisplayName = "Replacing a token default must not make a generic overload win")]
    public async Task SentinelOverload()
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            class C
            {
                static void F(CancellationToken first, object second) {}
                static void F<T>(T first, CancellationToken second) {}
                void Run(CancellationToken ct) => F(default, ct);
            }
            """);
        var diagnostic = (await AnalyzeAsync(document.Project)).Single(item => item.Id == CoreDiagnosticIds.Sentinel);

        var actions = await ActionsAsync(document, diagnostic);

        actions.ShouldBeEmpty();
    }

    [Theory(DisplayName = "Fix All rebinds combined token edits and keeps unrelated safe replacements")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CombinedTokenEdits(bool nameArguments)
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            class C
            {
                static void F(CancellationToken first, CancellationToken second, object third) {}
                static void F<T, U>(T first, U second, CancellationToken third) {}
                void Run(CancellationToken ct)
                {
                    F(default, default, ct);
                    _ = Task.Delay(1, CancellationToken.None);
                }
            }
            """);
        string[] ids = nameArguments ? [CoreDiagnosticIds.NamedArgument, CoreDiagnosticIds.Sentinel] : [CoreDiagnosticIds.Sentinel];

        var solution = await FixAllAsync(document, ids, null, FixAllScope.Document);

        var updated = solution.GetDocument(document.Id)!;
        var text = (await updated.GetTextAsync(Token)).ToString();
        text.ShouldContain("F(default, default, ct)");
        text.ShouldContain("Task.Delay(1, ct)");
        (await AnalyzeAsync(updated.Project)).Count(item => item.Id == CoreDiagnosticIds.Sentinel).ShouldBe(2);
    }

    [Fact(DisplayName = "Solution fixes preserve a nested overload and apply safe token changes in both projects")]
    public async Task TokenOverloadsAcrossProjects()
    {
        using var workspace = new ConventionWorkspace();
        var first = workspace.Add("""
            class C
            {
                static int F(CancellationToken first, object second) => 1;
                static int F<T>(T first, CancellationToken second) => 2;
                void Run(CancellationToken ct)
                {
                    _ = Task.Delay(F(default, ct), default);
                }
            }
            """);
        var second = workspace.Add("""
            class C
            {
                C(CancellationToken token) => token.ThrowIfCancellationRequested();
                void Run(CancellationToken ct)
                {
                    C instance = new(default);
                    _ = new C(CancellationToken.None);
                }
            }
            """, "/repo/src/Other/Constructors.cs", project: "Other");

        var solution = await FixAllAsync(workspace.Solution.GetDocument(first.Id)!, CoreDiagnosticIds.Sentinel, FixAllScope.Solution);

        var caller = solution.GetDocument(first.Id)!;
        var constructors = solution.GetDocument(second.Id)!;
        (await caller.GetTextAsync(Token)).ToString().ShouldContain("Task.Delay(F(default, ct), ct)");
        var text = (await constructors.GetTextAsync(Token)).ToString();
        text.ShouldContain("new(ct)");
        text.ShouldContain("new C(ct)");
        (await AnalyzeAsync(constructors.Project)).ShouldBeEmpty();
        (await AnalyzeAsync(caller.Project)).Count(item => item.Id == CoreDiagnosticIds.Sentinel).ShouldBe(1);
    }

    [Fact(DisplayName = "Fix All rechecks the outer overload after rejecting an inner token replacement")]
    public async Task RejectedInnerCall()
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            class C
            {
                static int F(CancellationToken first, object second) => 1;
                static string F<T>(T first, CancellationToken second) => "other";
                static void G(object first, CancellationToken second) {}
                static void G<T>(int first, T second) {}
                void Run(CancellationToken ct)
                {
                    G(F(default, ct), default);
                    _ = Task.Delay(1, CancellationToken.None);
                }
            }
            """);

        var solution = await FixAllAsync(document, CoreDiagnosticIds.Sentinel, FixAllScope.Document);

        var text = await TextAsync(solution, document);
        text.ShouldContain("G(F(default, ct), default)");
        text.ShouldContain("Task.Delay(1, ct)");
        (await AnalyzeAsync(solution.Projects.Single())).Count(item => item.Id == CoreDiagnosticIds.Sentinel).ShouldBe(2);
    }

    [Fact(DisplayName = "Explicit token forwarding is refused when a competing overload would win")]
    public async Task Rebinding()
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            interface IService
            {
                void Run(object value, CancellationToken token = default);
                void Run(int value, CancellationToken token, int count = 0);
            }
            class C { void M(IService service, CancellationToken ct) => service.Run(1); }
            """);
        var diagnostic = (await AnalyzeAsync(document.Project)).Single(item => item.Id == CoreDiagnosticIds.Forward);

        var actions = await ActionsAsync(document, diagnostic);

        actions.ShouldBeEmpty();
    }
}
