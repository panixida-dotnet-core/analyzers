using Microsoft.CodeAnalysis.Text;

namespace PANiXiDA.Core.Analyzers.UnitTests.Workspace;

internal static class XunitWorkspace
{
    internal const string Method = "Read_Should_ReturnData_When_RequestIsValid";
    internal const string Description = "Reader should return data when request is valid";
    internal const string ValidBody = "{ var value = true;\n\nAssert.True(value); }";
    internal const string ProjectDirectory = "/repo/tests/Example/";
    internal const string Document = ProjectDirectory + "ReadTests.cs";

    internal static async Task<string[]> Check(string source, string? option = "true", string path = Document,
        string? projectDirectory = ProjectDirectory)
    {
        using var workspace = new ConventionWorkspace();
        var project = workspace.Add("", path).WithText(SourceText.From(source)).Project;
        if (option is not null)
        {
            var config = SourceText.From($"[*.cs]\npanixida_xunit_conventions = {option}");
            project = project.AddAnalyzerConfigDocument(".editorconfig", config, filePath: "/repo/.editorconfig").Project;
        }

        if (projectDirectory is not null)
        {
            var global = SourceText.From($"""
                is_global = true
                build_property.ProjectDir = {projectDirectory}
                build_property.SolutionDir = /repo/
                """);
            project = project.AddAnalyzerConfigDocument(".globalconfig", global, filePath: "/repo/.globalconfig").Project;
        }

        var diagnostics = await ConventionWorkspace.AnalyzeAsync(project);
        return [.. diagnostics.Select(item => item.Id).Order()];
    }

    internal static Task<string[]> CheckMethod(string name = Method, string description = Description, string body = ValidBody) =>
        Check($$"""
            using Xunit;
            using Shouldly;
            class Sample
            {
                [Fact(DisplayName = {{Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(description, quote: true)}})]
                public void {{name}}() {{body}}
            }
            """);
}
