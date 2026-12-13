using System.Composition;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Host;
using Microsoft.CodeAnalysis.Host.Mef;
using Microsoft.CodeAnalysis.Text;

using static PANiXiDA.Core.Analyzers.UnitTests.ConventionWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests;

public sealed class FixHostTests
{
    [Theory(DisplayName = "CLI and IDE Fix All scopes respect the selected diagnostic IDs and action")]
    [InlineData(null, 0)]
    [InlineData("PCORE001", 1)]
    [InlineData("PCORE002", 1)]
    public async Task MixedDiagnostics(string? key, int remaining)
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("class C { void M() { Console.WriteLine(true); _ = DateTime.UtcNow; } }");

        var solution = await FixAllAsync(document, ["PCORE001", "PCORE002"], key, FixAllScope.Document);

        var diagnostics = await AnalyzeAsync(solution.Projects.Single());
        diagnostics.Length.ShouldBe(remaining);
        diagnostics.ShouldAllBe(item => item.Id != key);
    }

    [Fact(DisplayName = "Single argument fix ignores stale diagnostics after a document edit")]
    public async Task StaleDiagnostic()
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("class C { void M() => Console.WriteLine(false); }");
        var diagnostic = (await AnalyzeAsync(document.Project)).ShouldHaveSingleItem();
        var changed = document.WithText((await document.GetTextAsync(Token)).Replace(diagnostic.Location.SourceSpan, "true "));

        var action = (await ActionsAsync(document, diagnostic)).ShouldHaveSingleItem();
        var result = await ApplyAsync(action);

        (await AnalyzeAsync(result.Projects.Single())).ShouldBeEmpty();
        (await ActionsAsync(changed, diagnostic)).ShouldBeEmpty();
    }

    [Fact(DisplayName = "Text-only workspaces have no compiler services for a code action")]
    public async Task TextOnlyWorkspace()
    {
        using var workspace = new AdhocWorkspace(MefHostServices.Create(
            MefHostServices.DefaultAssemblies.Add(typeof(TextService).Assembly)));
        var project = workspace.AddProject("Notes", TextService.Language);
        var document = workspace.AddDocument(project.Id, "Notes.txt", SourceText.From("true"));
        var descriptor = new CoreAnalyzer().SupportedDiagnostics.Single(rule => rule.Id == "PCORE001");
        var diagnostic = Diagnostic.Create(descriptor, Location.Create("Notes.txt", new TextSpan(0, 4), default));

        var actions = await ActionsAsync(document, diagnostic);

        actions.ShouldBeEmpty();
    }

    [Theory(DisplayName = "Argument fixes respect language support and ordinary delegate conversions")]
    [InlineData(LanguageVersion.CSharp7_1, 0)]
    [InlineData(LanguageVersion.CSharp13, 1)]
    public async Task LanguageVersionSupport(LanguageVersion version, int expected)
    {
        using var workspace = new ConventionWorkspace();
        var original = workspace.Add("class C { Action M() => () => Console.WriteLine(true); }");
        var document = original.Project.WithParseOptions(new CSharpParseOptions(version)).GetDocument(original.Id)!;
        var diagnostic = (await AnalyzeAsync(document.Project)).ShouldHaveSingleItem();

        var actions = await ActionsAsync(document, diagnostic);

        actions.Count.ShouldBe(expected);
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
        var diagnostic = (await AnalyzeAsync(document.Project)).Single(item => item.Id == "PCORE005");

        var actions = await ActionsAsync(document, diagnostic);

        actions.ShouldBeEmpty();
    }

    [Fact(DisplayName = "Extension receivers stay in place when the third explicit argument is added")]
    public async Task ExtensionReceiver()
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            static class Extensions
            {
                public static void Send(this string message, int left, int right, CancellationToken @event = default)
                    => @event.ThrowIfCancellationRequested();
            }
            class C
            {
                void M(CancellationToken @class) => "message".Send(1, 2);
            }
            """);

        var solution = await FixAllAsync(document, "PCORE005", FixAllScope.Document);

        (await AnalyzeAsync(solution.Projects.Single())).ShouldHaveSingleItem().Id.ShouldBe("PCORE003");
        (await solution.GetDocument(document.Id)!.GetTextAsync(Token)).ToString()
            .ShouldContain("Send(left: 1, right: 2, @event: @class)");
    }

    [Fact(DisplayName = "Named members, tuple labels and existing argument names survive a fix")]
    public async Task ExplicitNames()
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            interface IService { void Run(int a, int b, CancellationToken token = default); }
            class C
            {
                void Run(IService service, CancellationToken ct)
                {
                    _ = new { Now = (DateTime.UtcNow) };
                    _ = (Now: DateTimeOffset.UtcNow, 1).Now;
                    service.Run(a: 1, b: 2);
                }
            }
            """);

        var solution = await FixAllAsync(document, ["PCORE002", "PCORE005"], null, FixAllScope.Document);

        (await AnalyzeAsync(solution.Projects.Single())).ShouldHaveSingleItem().Id.ShouldBe("PCORE003");
    }
}

[ExportLanguageService(typeof(TextService), Language), Shared]
internal sealed class TextService : ILanguageService
{
    internal const string Language = "Core.Tests.Text";
}
