using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

using static PANiXiDA.Core.Analyzers.UnitTests.ConventionWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests;

public sealed class ScopeTests
{
    [Theory(DisplayName = "MSBuild root options constrain both project and linked file paths")]
    [InlineData("/src/repo/", "", "/src/repo/src/App/", "/src/repo/src/App/Tests/Code.cs", 2)]
    [InlineData("/src/repo", "", "/src/repo/tests/App/", "/src/repo/tests/App/src/Code.cs", 1)]
    [InlineData("/src/repo", "", "/src/repo/other/", "/src/repo/src/App/Code.cs", 0)]
    [InlineData("/src/repo", "", "/src/repo/src/", "/src/repo2/src/App/Code.cs", 0)]
    [InlineData("*Undefined*", "/repo/Directory.Build.props", "/repo/src/App/", "/repo/src/App/Code.cs", 2)]
    [InlineData("", @"C:\Work\Directory.Build.props", "C:/WORK/tools/", "C:/Work/tools/Tool.cs", 1)]
    [InlineData("", "Directory.Build.props", "/repo/src/App/", "/repo/src/App/Code.cs", 2)]
    public async Task SourceRoots(string solution, string props, string projectDir, string file, int expected)
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("class C { void Run() { _ = DateTime.Now; _ = CancellationToken.None; } }", file);
        var config = SourceText.From($"""
            is_global = true
            build_property.SolutionDir = {solution}
            build_property.DirectoryBuildPropsPath = {props}
            build_property.ProjectDir = {projectDir}
            """);
        var project = document.Project.AddAnalyzerConfigDocument(".globalconfig", config, filePath: "/repo/.globalconfig").Project;

        var diagnostics = await AnalyzeAsync(project);

        diagnostics.Length.ShouldBe(expected);
    }

    [Fact(DisplayName = "Postfix operators and unimplemented or expression-bodied local functions are distinguished")]
    public async Task LocalFunctions()
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            class C(CancellationToken primary)
            {
                void M(int index)
                {
                    Console.WriteLine(index++);
                    void Local(CancellationToken unused) => Console.WriteLine(index);
                    static extern void External(CancellationToken unused);
                }
            }
            """);

        var diagnostics = await AnalyzeAsync(document.Project);

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe("PCORE004");
    }

    [Fact(DisplayName = "Unresolved and dynamic calls report ambiguous arguments without guessing parameter names")]
    public async Task UnboundArguments()
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            class C
            {
                static void Invalid(int value) {}
                static void Many(int value, params string[] args) {}
                void Run(dynamic target)
                {
                    Invalid(true);
                    Many(true);
                    target.F(false);
                }
            }
            """);

        var compilation = (await document.Project.GetCompilationAsync(Token))!;
        var diagnostics = await compilation.WithAnalyzers([new CoreAnalyzer()]).GetAnalyzerDiagnosticsAsync(Token);

        diagnostics.Length.ShouldBe(2);
        foreach (var diagnostic in diagnostics)
        {
            diagnostic.Id.ShouldBe("PCORE001");
            (await ActionsAsync(document, diagnostic)).ShouldBeEmpty();
        }
    }
}
