using PANiXiDA.Core.Analyzers.Shared.Diagnostics;

using static PANiXiDA.Core.Analyzers.UnitTests.Workspace.OrderingWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions.Ordering;

public sealed class OrderingAnalyzerTests
{
    private const string Project = "/repo/src/Example/";
    private const string Sample = """
        class Sample
        {
            void Execute(CancellationToken token, int value) { }
            public void Run(CancellationToken ct) => Execute(ct, 1);
        }
        """;

    [Theory(DisplayName = "Both project and physical document must be in author roots regardless of link and generated markers")]
    [InlineData(Project, "/repo/src/Example/File.cs", true)]
    [InlineData(Project, "/repo/src/Example/File.g.cs", true)]
    [InlineData(Project, "/repo/tools/File.cs", true)]
    [InlineData("/repo/tests/Example/", "/repo/src/Shared/File.cs", true)]
    [InlineData("/repo/tools/Example/", "/repo/tests/Shared/File.cs", true)]
    [InlineData("/repo/src/Generated/Project/", "/repo/tests/Shared/File.cs", true)]
    [InlineData(Project, "/repo/src/Example/../../shared/File.cs", false)]
    [InlineData(Project, "/repo/src/Example/GENErated/File.cs", false)]
    [InlineData(Project, "/repo/tools/obj/File.cs", false)]
    [InlineData(Project, "/repo/tests/Bin/File.cs", false)]
    [InlineData(Project, "/repo/src/Example/Migrations/File.cs", false)]
    [InlineData(Project, "/repo/other/tests/File.cs", false)]
    [InlineData(Project, "/other/src/File.cs", false)]
    [InlineData("/repo/other/", "/repo/src/File.cs", false)]
    [InlineData("/outside/src/", "/repo/src/File.cs", false)]
    [InlineData(null, "Generator/Generated.g.cs", false)]
    [InlineData(null, "/repo/src/Source.g.cs", true)]
    [InlineData(null, "/repo/tests/Source.cs", true)]
    [InlineData(null, "/repo/tools/Source.cs", true)]
    [InlineData(null, "/repo/srcBackup/File.cs", false)]
    public async Task Scope(string? project, string path, bool included)
    {
        var diagnostics = await Analyze(Sample, path, project);

        string[] expected = included
            ? [CoreDiagnosticIds.TokenParameterOrder, CoreDiagnosticIds.MemberOrder, CoreDiagnosticIds.TokenArgumentOrder]
            : [];
        diagnostics.Select(item => item.Id).ShouldBe(expected);
    }
}
