using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;

using PANiXiDA.Core.Analyzers.CodeFixes;

using static PANiXiDA.Core.Analyzers.UnitTests.ConventionWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests;

public sealed class CoreCodeFixTests
{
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

        var solution = await FixAllAsync(workspace.Solution.GetDocument(first.Id)!, "PCORE001", scope);

        var results = await Task.WhenAll(solution.Projects.Select(AnalyzeAsync));
        results.Sum(result => result.Length).ShouldBe(remaining * 4);
        var text = await TextAsync(solution, first);
        text.ShouldContain("F(@class: F(/*keep*/@class: true), count: 1, max: 2)");
    }

    [Fact(DisplayName = "Fix All names arguments for primary, chained, explicit and target-typed construction")]
    public async Task Constructors()
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            class Base(bool enabled);
            class Child() : Base(true);
            class C : Base
            {
                C(bool flag) : base(false) {}
                C() : this(true) {}
                void Run() { C x = new(false); _ = new C(true); }
            }
            """);

        var solution = await FixAllAsync(document, "PCORE001", FixAllScope.Document);

        (await AnalyzeAsync(solution.Projects.Single())).ShouldBeEmpty();
        var text = await TextAsync(solution, document);
        text.ShouldContain("Base(enabled: true)");
        text.ShouldContain("this(flag: true)");
    }

    [Theory(DisplayName = "Each fix works for repeated occurrences without changing types or contracts")]
    [InlineData("PCORE002", "_ = DateTime.UtcNow; _ = DateTimeOffset.UtcNow;", "GetUtcNow().UtcDateTime", "GetUtcNow();")]
    [InlineData("PCORE003", "_ = Task.Delay(1, CancellationToken.None); _ = Task.Delay(2, default(CancellationToken));", "Delay(1, ct)", "Delay(2, ct)")]
    [InlineData("PCORE005", "_ = s.ReadAsync(Memory<byte>.Empty); _ = s.WriteAsync(ReadOnlyMemory<byte>.Empty);", "ReadAsync(Memory<byte>.Empty, cancellationToken: ct)", "WriteAsync(ReadOnlyMemory<byte>.Empty, cancellationToken: ct)")]
    public async Task RepeatedEdits(string id, string statements, string first, string second)
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("class C { void Run(Stream s, CancellationToken ct) { _ = ct; " + statements + " } }");
        var diagnostics = await AnalyzeAsync(document.Project);
        diagnostics.Count(item => item.Id == id).ShouldBe(2);

        var action = (await ActionsAsync(document, diagnostics.First(item => item.Id == id))).ShouldHaveSingleItem();
        var single = await ApplyAsync(action);
        var all = await FixAllAsync(document, id, FixAllScope.Document);

        (await AnalyzeAsync(single.Projects.Single())).Count(item => item.Id == id).ShouldBe(1);
        (await AnalyzeAsync(all.Projects.Single())).Where(item => item.Id == id).ShouldBeEmpty();
        var text = await TextAsync(all, document);
        text.ShouldContain(first);
        text.ShouldContain(second);
    }

    [Fact(DisplayName = "Forwarding a local token names the resulting three arguments and preserves the overload")]
    public async Task ThirdArgument()
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            interface IService { void Run(int left, int right, CancellationToken token = default); }
            class C
            {
                void M(IService service, CancellationTokenSource source)
                {
                    var ct = source.Token;
                    service.Run(1, 2);
                }
            }
            """);

        var solution = await FixAllAsync(document, "PCORE005", FixAllScope.Document);

        (await TextAsync(solution, document)).ShouldContain("service.Run(left: 1, right: 2, token: ct)");
        (await AnalyzeAsync(solution.Projects.Single())).ShouldHaveSingleItem().Id.ShouldBe("PCORE003");
    }

    [Theory(DisplayName = "Unsafe changes are left for the author")]
    [InlineData("PCORE002", "void M() => _ = DateTime.Now;")]
    [InlineData("PCORE002", "void M() => _ = new { DateTimeOffset.UtcNow };")]
    [InlineData("PCORE002", "void M() => _ = (DateTime.UtcNow, 1).UtcNow;")]
    [InlineData("PCORE005", "void M(Stream s, CancellationToken ct) => _ = s?.ReadAsync(Memory<byte>.Empty);")]
    [InlineData("PCORE002", "void M() => _ = TimeProvider.System.GetLocalNow();")]
    [InlineData("PCORE002", "void M() => _ = nameof(DateTime.UtcNow);")]
    [InlineData("PCORE002", "void M() => _ = DateTime./*keep*/UtcNow;")]
    [InlineData("PCORE002", "void M(dynamic receiver) => receiver.Run(DateTime.UtcNow);")]
    [InlineData("PCORE003", "void M(CancellationToken t = default) => _ = t;")]
    [InlineData("PCORE003", "void M(CancellationToken a, CancellationToken b) => _ = Task.Delay(1, CancellationToken.None);")]
    [InlineData("PCORE003", "void M(CancellationToken t) => _ = t == CancellationToken.None;")]
    [InlineData("PCORE003", "void M(CancellationToken t) { Action a = static () => Task.Delay(1, CancellationToken.None); }")]
    [InlineData("PCORE005", "void M(Stream s, CancellationToken a, CancellationToken b) => _ = s.ReadAsync(Memory<byte>.Empty);")]
    [InlineData("PCORE005", "CancellationToken T => throw new Exception(); void M(Stream s) => _ = s.ReadAsync(Memory<byte>.Empty);")]
    [InlineData("PCORE005", "void M(Stream s) { CancellationToken ct; _ = s.ReadAsync(Memory<byte>.Empty); }")]
    [InlineData("PCORE005", "void M(Stream s, CancellationToken ct) { Action a = static () => s_static.ReadAsync(Memory<byte>.Empty); } static Stream s_static;")]
    [InlineData("PCORE004", "void M(CancellationToken t) {}")]
    [InlineData("PCORE006", "void M(Stream s) => _ = s.ReadAsync(Memory<byte>.Empty);")]
    public async Task UnsafeEdit(string id, string member)
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("class C { " + member + " }");
        var diagnostic = (await AnalyzeAsync(document.Project)).Single(item => item.Id == id);

        var actions = await ActionsAsync(document, diagnostic);

        actions.ShouldBeEmpty();
        if (id is "PCORE004" or "PCORE006")
        {
            new CoreCodeFixProvider().FixableDiagnosticIds.ShouldNotContain(id);
        }
    }

    [Fact(DisplayName = "Expression trees keep positional arguments on language versions without named arguments in trees")]
    public async Task LegacyExpressionTree()
    {
        using var workspace = new ConventionWorkspace();
        var original = workspace.Add("""
            using System.Linq.Expressions;
            class C
            {
                bool F(bool enabled) => enabled;
                Expression<Func<bool>> Run() => () => F(true);
            }
            """);
        var document = original.Project.WithParseOptions(new Microsoft.CodeAnalysis.CSharp.CSharpParseOptions(
            Microsoft.CodeAnalysis.CSharp.LanguageVersion.CSharp13)).GetDocument(original.Id)!;
        var diagnostic = (await AnalyzeAsync(document.Project)).ShouldHaveSingleItem();

        var actions = await ActionsAsync(document, diagnostic);

        actions.ShouldBeEmpty();
    }

    private static async Task<string> TextAsync(Solution solution, Document original) =>
        (await solution.GetDocument(original.Id)!.GetTextAsync(Token)).ToString();
}
