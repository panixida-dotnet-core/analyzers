using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

using PANiXiDA.Core.Analyzers.CodeFixes;

namespace PANiXiDA.Core.Analyzers.UnitTests;

internal sealed class ConventionWorkspace : IDisposable
{
    private static readonly MetadataReference[] References =
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path))
    ];

    private readonly AdhocWorkspace workspace = new();
    private readonly Dictionary<string, ProjectId> projects = [];

    internal static CancellationToken Token => TestContext.Current.CancellationToken;
    internal Solution Solution => workspace.CurrentSolution;

    internal Document Add(string code, string path = "/repo/src/Example.cs", string project = "Example")
    {
        if (!projects.TryGetValue(project, out var id))
        {
            id = ProjectId.CreateNewId();
            projects.Add(project, id);
            workspace.AddProject(ProjectInfo.Create(id, VersionStamp.Create(), project, project, LanguageNames.CSharp,
                compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary),
                metadataReferences: References));
        }

        var text = SourceText.From("using System; using System.Threading; using System.Threading.Tasks; using System.IO;\n" + code);
        return workspace.AddDocument(DocumentInfo.Create(DocumentId.CreateNewId(id), Path.GetFileName(path),
            filePath: path, loader: TextLoader.From(TextAndVersion.Create(text, VersionStamp.Create()))));
    }

    internal static async Task<ImmutableArray<Diagnostic>> AnalyzeAsync(Project project)
    {
        var compilation = (await project.GetCompilationAsync(Token))!;
        compilation.GetDiagnostics(Token).Where(item => item.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        var diagnostics = await compilation.WithAnalyzers([new CoreAnalyzer()], project.AnalyzerOptions).GetAnalyzerDiagnosticsAsync(Token);
        diagnostics.ShouldAllBe(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        return [.. diagnostics.OrderBy(item => item.Location.SourceSpan.Start)];
    }

    internal static async Task<List<CodeAction>> ActionsAsync(Document document, Diagnostic diagnostic)
    {
        var actions = new List<CodeAction>();
        await new CoreCodeFixProvider().RegisterCodeFixesAsync(
            new CodeFixContext(document, diagnostic, (action, _) => actions.Add(action), Token));
        return actions;
    }

    internal static async Task<Solution> ApplyAsync(CodeAction action) =>
        (await action.GetOperationsAsync(Token)).OfType<ApplyChangesOperation>().Single().ChangedSolution;

    internal static async Task<Solution> FixAllAsync(Document document, string id, FixAllScope scope)
    {
        return await FixAllAsync(document, [id], id, scope);
    }

    internal static async Task<Solution> FixAllAsync(Document document, string[] ids, string? key, FixAllScope scope)
    {
        var context = new FixAllContext(document, new CoreCodeFixProvider(), scope, key, ids, new Diagnostics(), Token);
        var action = await context.CodeFixProvider.GetFixAllProvider()!.GetFixAsync(context);
        return await ApplyAsync(action.ShouldNotBeNull());
    }

    private sealed class Diagnostics : FixAllContext.DiagnosticProvider
    {
        public override async Task<IEnumerable<Diagnostic>> GetDocumentDiagnosticsAsync(Document document, CancellationToken cancellationToken)
        {
            var tree = await document.GetSyntaxTreeAsync(cancellationToken);
            return (await AnalyzeAsync(document.Project)).Where(diagnostic => diagnostic.Location.SourceTree == tree);
        }

        public override Task<IEnumerable<Diagnostic>> GetProjectDiagnosticsAsync(Project project, CancellationToken cancellationToken) =>
            Task.FromResult(Enumerable.Empty<Diagnostic>());

        public override async Task<IEnumerable<Diagnostic>> GetAllDiagnosticsAsync(Project project, CancellationToken cancellationToken) =>
            await AnalyzeAsync(project);
    }

    public void Dispose() => workspace.Dispose();
}
