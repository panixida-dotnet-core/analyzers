using Microsoft.CodeAnalysis.Text;

using PANiXiDA.Core.Analyzers.Shared.Diagnostics;
using PANiXiDA.Core.Analyzers.UnitTests.Workspace;

using static PANiXiDA.Core.Analyzers.UnitTests.Workspace.ConventionWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests.Sources;

public sealed class AuthorSourcesTests
{
    [Theory(DisplayName = "Author roots distinguish production from test and tool checks and exclude generated files")]
    [InlineData("/repo/src/Service.cs", CoreDiagnosticIds.NamedArgument, CoreDiagnosticIds.CurrentTime, CoreDiagnosticIds.Sentinel, CoreDiagnosticIds.Unused, CoreDiagnosticIds.Forward, CoreDiagnosticIds.Missing, CoreDiagnosticIds.BlockingAsyncCall, CoreDiagnosticIds.AsyncVoid)]
    [InlineData(@"C:\repo\TeStS\Test.cs", CoreDiagnosticIds.Sentinel, CoreDiagnosticIds.Unused, CoreDiagnosticIds.Forward)]
    [InlineData("/repo/tools/Tool.cs", CoreDiagnosticIds.Sentinel, CoreDiagnosticIds.Unused, CoreDiagnosticIds.Forward)]
    [InlineData("/repo/src/obj/A.cs")]
    [InlineData("/repo/src/BIN/A.cs")]
    [InlineData("/repo/src/Generated/A.cs")]
    [InlineData("/repo/tests/BIN/A.cs")]
    [InlineData("/repo/src/Ef/Migrations/A.cs")]
    [InlineData("/repo/tools/Generated/A.cs")]
    [InlineData("/repo/src/A.g.cs")]
    [InlineData("/repo/srctest/A.cs")]
    public async Task Scope(string path, params string[] expected)
    {
        const string code = """
            class C
            {
                void Run(Stream stream, CancellationToken unused)
                {
                    Console.WriteLine(true);
                    _ = DateTime.Now;
                    _ = CancellationToken.None;
                    _ = stream.ReadAsync(Memory<byte>.Empty);
                }

                void Missing(Stream stream) => _ = stream.ReadAsync(Memory<byte>.Empty);
                async void Block(Task task) { task.Wait(); await Task.Yield(); }
            }
            """;

        var diagnostics = await Analyze(code, path);

        diagnostics.Select(item => item.Id).Order().ShouldBe(expected);
    }

    [Theory(DisplayName = "MSBuild root options constrain both project and linked file paths")]
    [InlineData("/src/repo/", "", "/src/repo/src/App/", "/src/repo/src/App/Tests/Code.cs", 2)]
    [InlineData("/src/repo", "", "/src/repo/tests/App/", "/src/repo/tests/App/src/Code.cs", 1)]
    [InlineData("/src/repo", "", "/src/repo/other/", "/src/repo/src/App/Code.cs", 0)]
    [InlineData("/src/repo", "", "/src/repo/src/", "/src/repo2/src/App/Code.cs", 0)]
    [InlineData("*Undefined*", "/repo/Directory.Build.props", "/repo/src/App/", "/repo/src/App/Code.cs", 2)]
    [InlineData("", @"C:\Work\Directory.Build.props", "C:/WORK/tools/", "C:/Work/tools/Tool.cs", 1)]
    [InlineData("", "Directory.Build.props", "/repo/src/App/", "/repo/src/App/Code.cs", 2)]
    [InlineData("", "", "/src/repo/src/App/", "/src/repo/src/App/Tests/Code.cs", 2)]
    [InlineData("", "", "/repo/tests/App/", "/repo/tests/App/src/Code.cs", 1)]
    [InlineData("", "", "/repo/tools/App/", "/repo/tools/App/Code.cs", 1)]
    [InlineData("", "", "/repo/other/", "/repo/src/App/Code.cs", 0)]
    [InlineData("", "", "/repo/src/App/", "/elsewhere/src/Linked.cs", 0)]
    [InlineData("", "", "src/App/", "src/App/Code.cs", 2)]
    public async Task SourceRoots(string solution, string props, string projectDir, string file, int expected)
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("class C { void Run() { _ = DateTime.Now; _ = CancellationToken.None; } }", file);
        const string configName = ".globalconfig";
        var config = SourceText.From($"""
            is_global = true
            build_property.SolutionDir = {solution}
            build_property.DirectoryBuildPropsPath = {props}
            build_property.ProjectDir = {projectDir}
            """);
        var project = document.Project.AddAnalyzerConfigDocument(configName, config, filePath: "/repo/" + configName).Project;

        var diagnostics = await AnalyzeAsync(project);

        diagnostics.Length.ShouldBe(expected);
    }
}
