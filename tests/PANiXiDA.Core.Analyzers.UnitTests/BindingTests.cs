using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;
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
        var diagnostic = (await AnalyzeAsync(document.Project)).Single(item => item.Id == "PCORE003");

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
        string[] ids = nameArguments ? ["PCORE001", "PCORE003"] : ["PCORE003"];

        var solution = await FixAllAsync(document, ids, null, FixAllScope.Document);

        var updated = solution.GetDocument(document.Id)!;
        var text = (await updated.GetTextAsync(Token)).ToString();
        text.ShouldContain("F(default, default, ct)");
        text.ShouldContain("Task.Delay(1, ct)");
        (await AnalyzeAsync(updated.Project)).Count(item => item.Id == "PCORE003").ShouldBe(2);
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

        var solution = await FixAllAsync(workspace.Solution.GetDocument(first.Id)!, "PCORE003", FixAllScope.Solution);

        var caller = solution.GetDocument(first.Id)!;
        var constructors = solution.GetDocument(second.Id)!;
        (await caller.GetTextAsync(Token)).ToString().ShouldContain("Task.Delay(F(default, ct), ct)");
        var text = (await constructors.GetTextAsync(Token)).ToString();
        text.ShouldContain("new(ct)");
        text.ShouldContain("new C(ct)");
        (await AnalyzeAsync(constructors.Project)).ShouldBeEmpty();
        (await AnalyzeAsync(caller.Project)).Count(item => item.Id == "PCORE003").ShouldBe(1);
    }

    [Theory(DisplayName = "Token propagation includes constructed objects and explicit constructor initializers")]
    [InlineData("/repo/src/Consumer.cs", 4)]
    [InlineData("/repo/tools/Consumer.cs", 0)]
    public async Task ConstructorCalls(string path, int missing)
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            class Resource
            {
                public Resource(int id, CancellationToken ct = default) => ct.ThrowIfCancellationRequested();
                public Resource() : this(1) {}
            }
            class Consumer : Resource
            {
                Consumer() : base(1) {}
                Consumer(CancellationToken ct) : base(2) => ct.ThrowIfCancellationRequested();
                Consumer(int value, CancellationToken ct) : this(ct) {}
                void Missing()
                {
                    _ = new Resource(1);
                    Resource item = new(2);
                }
                void Forward(CancellationToken token)
                {
                    _ = new Resource(1);
                    Resource item = new(2);
                    _ = new Resource(1, token);
                }
            }
            """, path);

        var diagnostics = await AnalyzeAsync(document.Project);

        diagnostics.Count(item => item.Id == "PCORE005").ShouldBe(3);
        diagnostics.Count(item => item.Id == "PCORE006").ShouldBe(missing);
        diagnostics.ShouldNotContain(item => item.Id == "PCORE004");
        diagnostics.Count(item => item.Id == "PCORE003").ShouldBe(1);
    }

    [Fact(DisplayName = "Fix All forwards an unambiguous token in explicit and target-typed object creation")]
    public async Task ForwardToConstructors()
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            class Resource
            {
                public Resource(CancellationToken ct = default) => ct.ThrowIfCancellationRequested();
                void Run(CancellationToken token)
                {
                    _ = new Resource();
                    Resource item = new();
                    _ = item;
                }
            }
            """);

        var solution = await FixAllAsync(document, "PCORE005", FixAllScope.Document);

        var updated = solution.GetDocument(document.Id)!;
        var text = (await updated.GetTextAsync(Token)).ToString();
        text.ShouldContain("new Resource(ct: token)");
        text.ShouldContain("new(ct: token)");
        (await AnalyzeAsync(updated.Project)).ShouldHaveSingleItem().Id.ShouldBe("PCORE003");
    }

    [Fact(DisplayName = "Only a single omitted token on a bound call can be forwarded")]
    public async Task ValidateForwardingTarget()
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            interface I { void Run(CancellationToken primary, CancellationToken secondary = default); }
            class C
            {
                void Run(I service, CancellationToken ct)
                {
                    service.Run(ct);
                    _ = nameof(service);
                    _ = Task.Delay(1, ct);
                }
            }
            """);
        var descriptor = (await AnalyzeAsync(document.Project)).Single(item => item.Id == "PCORE005").Descriptor;
        var root = (await document.GetSyntaxRootAsync(Token))!;

        foreach (var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            var diagnostic = Diagnostic.Create(descriptor, call.GetLocation(), call.Expression, "ct");
            (await ActionsAsync(document, diagnostic)).ShouldBeEmpty();
        }
    }
}
