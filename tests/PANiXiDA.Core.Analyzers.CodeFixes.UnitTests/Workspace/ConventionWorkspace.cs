using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

using PANiXiDA.Core.Analyzers.Conventions;

namespace PANiXiDA.Core.Analyzers.CodeFixes.UnitTests.Workspace;

internal sealed partial class ConventionWorkspace : IDisposable
{
    private const string TrustedPlatformAssemblies = "TRUSTED_PLATFORM_ASSEMBLIES";
    private const string DefaultPath = "/repo/src/Example.cs";
    private const string DefaultProject = "Example";
    private const string Prelude = "using System; using System.Threading; using System.Threading.Tasks; using System.IO;\n";

    private static readonly MetadataReference[] References =
    [
        .. ((string)AppContext.GetData(TrustedPlatformAssemblies)!)
            .Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path))
    ];

    private readonly AdhocWorkspace workspace = new();
    private readonly Dictionary<string, ProjectId> projects = [];

    internal static CancellationToken Token => TestContext.Current.CancellationToken;
    internal Solution Solution => workspace.CurrentSolution;

    internal Document Add(string code, string path = DefaultPath, string project = DefaultProject)
    {
        if (!projects.TryGetValue(project, out var id))
        {
            id = ProjectId.CreateNewId();
            projects.Add(project, id);
            workspace.AddProject(ProjectInfo.Create(id, VersionStamp.Create(), project, project, LanguageNames.CSharp,
                compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary),
                metadataReferences: References));
        }

        var text = SourceText.From(Prelude + code);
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

    internal static async Task<string> TextAsync(Solution solution, Document original) =>
        (await solution.GetDocument(original.Id)!.GetTextAsync(Token)).ToString();

    public void Dispose() => workspace.Dispose();
}
