using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Host.Mef;
using Microsoft.CodeAnalysis.Text;

using PANiXiDA.Core.Analyzers.Conventions;
using PANiXiDA.Core.Analyzers.Shared.Diagnostics;
using PANiXiDA.Core.Analyzers.CodeFixes.UnitTests.Workspace;

using static PANiXiDA.Core.Analyzers.CodeFixes.UnitTests.Workspace.ConventionWorkspace;

namespace PANiXiDA.Core.Analyzers.CodeFixes.UnitTests.Conventions.Edits;

public sealed class ConventionEditsTests
{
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
        var descriptor = new CoreAnalyzer().SupportedDiagnostics.Single(rule => rule.Id == CoreDiagnosticIds.NamedArgument);
        var diagnostic = Diagnostic.Create(descriptor, Location.Create("Notes.txt", new TextSpan(0, 4), default));

        var actions = await ActionsAsync(document, diagnostic);

        actions.ShouldBeEmpty();
    }

    [Theory(DisplayName = "Each fix works for repeated occurrences without changing types or contracts")]
    [InlineData(CoreDiagnosticIds.CurrentTime, "_ = DateTime.UtcNow; _ = DateTimeOffset.UtcNow;", "GetUtcNow().UtcDateTime", "GetUtcNow();")]
    [InlineData(CoreDiagnosticIds.Sentinel, "_ = Task.Delay(1, CancellationToken.None); _ = Task.Delay(2, default(CancellationToken));", "Delay(1, ct)", "Delay(2, ct)")]
    [InlineData(CoreDiagnosticIds.Forward, "_ = s.ReadAsync(Memory<byte>.Empty); _ = s.WriteAsync(ReadOnlyMemory<byte>.Empty);", "ReadAsync(Memory<byte>.Empty, cancellationToken: ct)", "WriteAsync(ReadOnlyMemory<byte>.Empty, cancellationToken: ct)")]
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
}
