using Microsoft.CodeAnalysis.CodeFixes;

using PANiXiDA.Core.Analyzers.CodeFixes.Conventions;
using PANiXiDA.Core.Analyzers.Shared.Diagnostics;
using PANiXiDA.Core.Analyzers.CodeFixes.UnitTests.Workspace;

using static PANiXiDA.Core.Analyzers.CodeFixes.UnitTests.Workspace.ConventionWorkspace;

namespace PANiXiDA.Core.Analyzers.CodeFixes.UnitTests.Conventions;

public sealed class CoreCodeFixProviderTests
{
    [Fact(DisplayName = "Options checks never add registrations, change startup or move source files automatically")]
    public void OptionsRequireManualChanges()
    {
        var provider = new CoreCodeFixProvider();

        var fixable = provider.FixableDiagnosticIds;

        fixable.ShouldNotContain(CoreDiagnosticIds.OptionsValidator);
        fixable.ShouldNotContain(CoreDiagnosticIds.OptionsStartup);
        fixable.ShouldNotContain(CoreDiagnosticIds.OptionsDirectory);
    }

    [Fact(DisplayName = "Ordering diagnostics never change signatures, evaluation or initialization order automatically")]
    public void OrderingRequiresManualChanges()
    {
        var provider = new CoreCodeFixProvider();

        var fixable = provider.FixableDiagnosticIds;

        fixable.ShouldNotContain(CoreDiagnosticIds.TokenParameterOrder);
        fixable.ShouldNotContain(CoreDiagnosticIds.TokenArgumentOrder);
        fixable.ShouldNotContain(CoreDiagnosticIds.MemberOrder);
    }

    [Fact(DisplayName = "Test names, descriptions and assertions require author decisions")]
    public void TestConventionsRequireManualChanges()
    {
        var provider = new CoreCodeFixProvider();

        var fixable = provider.FixableDiagnosticIds;

        fixable.ShouldNotContain(CoreDiagnosticIds.TestDisplayName);
        fixable.ShouldNotContain(CoreDiagnosticIds.TestDescription);
        fixable.ShouldNotContain(CoreDiagnosticIds.TestMethodName);
        fixable.ShouldNotContain(CoreDiagnosticIds.TestBody);
    }

    [Fact(DisplayName = "Suppressions require an explicit choice of value or nullability contract")]
    public void SuppressedNullRequiresManualChanges()
    {
        var provider = new CoreCodeFixProvider();

        provider.FixableDiagnosticIds.ShouldNotContain(CoreDiagnosticIds.SuppressedNull);
    }

    [Theory(DisplayName = "Fix All edits only requested documents and preserves nested changes")]
    [InlineData(FixAllScope.Document, 2)]
    [InlineData(FixAllScope.Project, 1)]
    [InlineData(FixAllScope.Solution, 0)]
    public async Task FixScope(FixAllScope scope, int remaining)
    {
        using var workspace = new ConventionWorkspace();
        const string template = """
            class Example
            {
                static bool F(bool @class, int count = 0, int max = 0) => @class;
                void Run() => F(F(/*keep*/true), 1, 2);
            }
            """;
        var first = workspace.Add(template);
        workspace.Add(template.Replace("Example", "Second"), "/repo/src/Second.cs");
        workspace.Add(template, project: "Other");

        var solution = await FixAllAsync(workspace.Solution.GetDocument(first.Id)!, CoreDiagnosticIds.NamedArgument, scope);

        var results = await Task.WhenAll(solution.Projects.Select(AnalyzeAsync));
        results.Sum(result => result.Length).ShouldBe(remaining * 4);
        var text = await TextAsync(solution, first);
        text.ShouldContain("F(@class: F(/*keep*/@class: true), count: 1, max: 2)");
    }

    [Theory(DisplayName = "CLI and IDE Fix All scopes respect the selected diagnostic IDs and action")]
    [InlineData(null, 0)]
    [InlineData(CoreDiagnosticIds.NamedArgument, 1)]
    [InlineData(CoreDiagnosticIds.CurrentTime, 1)]
    public async Task MixedDiagnostics(string? key, int remaining)
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("class C { void M() { Console.WriteLine(true); _ = DateTime.UtcNow; } }");

        var solution = await FixAllAsync(document, [CoreDiagnosticIds.NamedArgument, CoreDiagnosticIds.CurrentTime], key, FixAllScope.Document);

        var diagnostics = await AnalyzeAsync(solution.Projects.Single());
        diagnostics.Length.ShouldBe(remaining);
        diagnostics.ShouldAllBe(item => item.Id != key);
    }

    [Theory(DisplayName = "Unsafe changes are left for the author")]
    [InlineData(CoreDiagnosticIds.CurrentTime, "void M() => _ = DateTime.Now;")]
    [InlineData(CoreDiagnosticIds.CurrentTime, "void M() => _ = new { DateTimeOffset.UtcNow };")]
    [InlineData(CoreDiagnosticIds.CurrentTime, "void M() => _ = (DateTime.UtcNow, 1).UtcNow;")]
    [InlineData(CoreDiagnosticIds.Forward, "void M(Stream s, CancellationToken ct) => _ = s?.ReadAsync(Memory<byte>.Empty);")]
    [InlineData(CoreDiagnosticIds.CurrentTime, "void M() => _ = TimeProvider.System.GetLocalNow();")]
    [InlineData(CoreDiagnosticIds.CurrentTime, "void M() => _ = nameof(DateTime.UtcNow);")]
    [InlineData(CoreDiagnosticIds.CurrentTime, "void M() => _ = DateTime./*keep*/UtcNow;")]
    [InlineData(CoreDiagnosticIds.CurrentTime, "void M(dynamic receiver) => receiver.Run(DateTime.UtcNow);")]
    [InlineData(CoreDiagnosticIds.Sentinel, "void M(CancellationToken t = default) => _ = t;")]
    [InlineData(CoreDiagnosticIds.Sentinel, "void M(CancellationToken a, CancellationToken b) => _ = Task.Delay(1, CancellationToken.None);")]
    [InlineData(CoreDiagnosticIds.Sentinel, "void M(CancellationToken t) => _ = t == CancellationToken.None;")]
    [InlineData(CoreDiagnosticIds.Sentinel, "void M(CancellationToken t) { Action a = static () => Task.Delay(1, CancellationToken.None); }")]
    [InlineData(CoreDiagnosticIds.Forward, "void M(Stream s, CancellationToken a, CancellationToken b) => _ = s.ReadAsync(Memory<byte>.Empty);")]
    [InlineData(CoreDiagnosticIds.Forward, "CancellationToken T => throw new Exception(); void M(Stream s) => _ = s.ReadAsync(Memory<byte>.Empty);")]
    [InlineData(CoreDiagnosticIds.Forward, "void M(Stream s) { CancellationToken ct; _ = s.ReadAsync(Memory<byte>.Empty); }")]
    [InlineData(CoreDiagnosticIds.Forward, "void M(Stream s, CancellationToken ct) { Action a = static () => s_static.ReadAsync(Memory<byte>.Empty); } static Stream s_static;")]
    [InlineData(CoreDiagnosticIds.Unused, "void M(CancellationToken t) {}")]
    [InlineData(CoreDiagnosticIds.Missing, "void M(Stream s) => _ = s.ReadAsync(Memory<byte>.Empty);")]
    [InlineData(CoreDiagnosticIds.BlockingAsyncCall, "async Task M(Task task) { await Task.Yield(); task.Wait(); }")]
    [InlineData(CoreDiagnosticIds.AsyncVoid, "async void M() => await Task.Yield();")]
    public async Task UnsafeEdit(string id, string member)
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("class C { " + member + " }");
        var diagnostic = (await AnalyzeAsync(document.Project)).Single(item => item.Id == id);

        var actions = await ActionsAsync(document, diagnostic);

        actions.ShouldBeEmpty();
        if (id is CoreDiagnosticIds.Unused or CoreDiagnosticIds.Missing or CoreDiagnosticIds.BlockingAsyncCall or CoreDiagnosticIds.AsyncVoid)
        {
            new CoreCodeFixProvider().FixableDiagnosticIds.ShouldNotContain(id);
        }
    }
}
