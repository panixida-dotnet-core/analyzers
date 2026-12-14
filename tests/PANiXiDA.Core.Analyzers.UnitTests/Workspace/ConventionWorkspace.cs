using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

using PANiXiDA.Core.Analyzers.Conventions;
using PANiXiDA.Core.Analyzers.Conventions.Nullability;
using PANiXiDA.Core.Analyzers.Conventions.Options;
using PANiXiDA.Core.Analyzers.Conventions.Testing;

namespace PANiXiDA.Core.Analyzers.UnitTests.Workspace;

internal sealed class ConventionWorkspace : IDisposable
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

    internal static CancellationToken Token => TestContext.Current.CancellationToken;

    internal Document Add(string code, string path = DefaultPath)
    {
        var project = workspace.AddProject(DefaultProject, LanguageNames.CSharp)
            .WithCompilationOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
            .AddMetadataReferences(References);
        return project.AddDocument(Path.GetFileName(path), SourceText.From(Prelude + code), filePath: path);
    }

    internal static async Task<ImmutableArray<Diagnostic>> AnalyzeAsync(Project project)
    {
        var compilation = (await project.GetCompilationAsync(Token))!;
        compilation.GetDiagnostics(Token).Where(item => item.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        var diagnostics = await compilation.WithAnalyzers(
            [new CoreAnalyzer(), new GeneratedOptionsRegistrationAnalyzer(), new NullForgivingAnalyzer(), new XunitTestAnalyzer()],
            project.AnalyzerOptions)
            .GetAnalyzerDiagnosticsAsync(Token);
        diagnostics.ShouldAllBe(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        return [.. diagnostics.OrderBy(item => item.Location.SourceSpan.Start)];
    }

    internal static string Text(Diagnostic diagnostic) =>
        diagnostic.Location.SourceTree!.GetText(Token).ToString(diagnostic.Location.SourceSpan);

    internal static async Task<Diagnostic[]> Analyze(string code, string path = DefaultPath)
    {
        using var workspace = new ConventionWorkspace();
        return [.. await AnalyzeAsync(workspace.Add(code, path).Project)];
    }

    public void Dispose() => workspace.Dispose();
}
