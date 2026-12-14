using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

using PANiXiDA.Core.Analyzers.Conventions.Ordering;

namespace PANiXiDA.Core.Analyzers.UnitTests.Workspace;

internal static class OrderingWorkspace
{
    internal static async Task<Diagnostic[]> Analyze(string source, string path = "/repo/src/Sample.cs",
        string? projectDirectory = null, bool expectErrors = false)
    {
        using var workspace = new ConventionWorkspace();
        var project = workspace.Add(source, path).Project;
        if (projectDirectory is not null)
        {
            var config = SourceText.From($"""
                is_global = true
                build_property.ProjectDir = {projectDirectory}
                build_property.SolutionDir = /repo/
                """);
            project = project.AddAnalyzerConfigDocument(".globalconfig", config, filePath: "/repo/.globalconfig").Project;
        }

        var token = ConventionWorkspace.Token;
        var compilation = (await project.GetCompilationAsync(token))!;
        compilation.GetDiagnostics(token).Any(item => item.Severity == DiagnosticSeverity.Error).ShouldBe(expectErrors);
        var diagnostics = await compilation.WithAnalyzers([new OrderingAnalyzer()], project.AnalyzerOptions)
            .GetAnalyzerDiagnosticsAsync(token);

        diagnostics.ShouldAllBe(item => item.Severity == DiagnosticSeverity.Error);
        return [.. diagnostics.OrderBy(item => item.Location.SourceSpan.Start)];
    }
}
