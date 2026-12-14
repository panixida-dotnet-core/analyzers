using Microsoft.CodeAnalysis.Text;

using PANiXiDA.Core.Analyzers.Shared.Diagnostics;
using PANiXiDA.Core.Analyzers.UnitTests.Workspace;

using static PANiXiDA.Core.Analyzers.UnitTests.Workspace.ConventionWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions.Nullability;

public sealed class NullForgivingAnalyzerTests
{
    [Theory(DisplayName = "Only constant null and defaults that can be null are reported at the suppression")]
    [InlineData("public static string Get() => null!;", true)]
    [InlineData("public static string Get() => default!;", true)]
    [InlineData("public static string Get() => default(string)!;", true)]
    [InlineData("public static string Get() => (null)!;", true)]
    [InlineData("public static string Get() => (default(string))!;", true)]
    [InlineData("public static string Get() => ((string?)null)!;", true)]
    [InlineData("public static string Get() { const string? missing = null; return missing!; }", true)]
    [InlineData("public static string Get() { string value = null!; return value; }", true)]
    [InlineData("public static string Get() { string value; value = default!; return value; }", true)]
    [InlineData("public string Value { get; } = null!;", true)]
    [InlineData("public readonly string Value = default!;", true)]
    [InlineData("public static int Get() => int.Parse(null!);", true)]
    [InlineData("public static object Get() => new System.IO.StringReader(default!);", true)]
    [InlineData("public static string Get(string value = null!) => value;", true)]
    [InlineData("public static string[] Get() => [null!];", true)]
    [InlineData("public static string[] Get() => new[] { default(string)! };", true)]
    [InlineData("public static System.Func<string> Get() => () => default!;", true)]
    [InlineData("public static string Get() { string Inner() => null!; return Inner(); }", true)]
    [InlineData("public static System.Collections.Generic.IEnumerable<string> Get() { yield return null!; }", true)]
    [InlineData("public static T Get<T>() => default!;", true)]
    [InlineData("public static T Get<T>() where T : class => default(T)!;", true)]
    [InlineData("public static T Get<T>() where T : notnull => default!;", true)]
    [InlineData("public static int? Get() => default(int?)!;", true)]
    [InlineData("public static string? Get() => null!;", true)]
    [InlineData("public static string? Get() => default!;", true)]
    [InlineData("public static Hero Get() => default!;", true)]
    [InlineData("public static HeroCombatStats Get() => null!;", true)]
    [InlineData("public static string? Get() => default;", false)]
    [InlineData("public static string? Get() => null;", false)]
    [InlineData("public static int Get() => default!;", false)]
    [InlineData("public static T Get<T>() where T : struct => default!;", false)]
    [InlineData("public static object Get() => ((object)default(int))!;", false)]
    [InlineData("public static string Get(string? value) => value!;", false)]
    [InlineData("public static string Get() => string.Empty!;", false)]
    [InlineData("public static int? Get() => default!;", true)]
    [InlineData("public static int? Get() => default(int)!;", false)]
    [InlineData("public static T Get<T>() where T : unmanaged => default(T)!;", false)]
    [InlineData("public static T? Get<T>() where T : struct => default(T?)!;", true)]
    [InlineData("public static T Get<T>() where T : IDisposable => default(T)!;", true)]
    [InlineData("public static string Get() => ((string?)default)!;", true)]
    [InlineData("public static string Get() => Placeholder!; const string? Placeholder = null;", true)]
    [InlineData("public static string Get() => Placeholder!; static readonly string? Placeholder = null;", false)]
    [InlineData("public static string Get() => ((string?)GetValue())!; static string? GetValue() => null;", false)]
    [InlineData("public static int Get(int value) => (value++)!;", false)]
    public async Task Expressions(string member, bool expected)
    {
        var source = $$"""
            #nullable enable
            public class Hero;
            public class HeroCombatStats;
            public sealed class Sample
            {
                {{member}}
            }
            """;

        var diagnostics = await Analyze(source);

        diagnostics.Count(item => item.Id == CoreDiagnosticIds.SuppressedNull).ShouldBe(expected ? 1 : 0);
    }

    [Theory(DisplayName = "Casts are checked by their source even when a conversion operator creates an object")]
    [InlineData("new Wrapper()", "default(string)", true)]
    [InlineData("null", "default(string)", true)]
    [InlineData("new Wrapper()", "input", false)]
    [InlineData("null", "input", false)]
    public async Task UserDefinedCastSources(string result, string operand, bool expected)
    {
        var source = $$"""
            #nullable enable
            public sealed class Wrapper
            {
                public static explicit operator Wrapper?(string? value) => {{result}};
                public static Wrapper Create(string? input) => ((Wrapper){{operand}})!;
            }
            """;

        var diagnostics = await Analyze(source);

        diagnostics.Select(item => item.Id).ShouldBe(expected ? [CoreDiagnosticIds.SuppressedNull] : Array.Empty<string>());
    }

    [Fact(DisplayName = "Each suppression is reported at its own source expression")]
    public async Task Locations()
    {
        const string source = """
            class Sample
            {
                string First => ((string)null!)!;
                string Second => (default(string))!;
                string Third => null!;
            }
            """;

        var diagnostics = await Analyze(source);

        diagnostics.ShouldAllBe(item => item.Id == CoreDiagnosticIds.SuppressedNull);
        diagnostics.Select(Text).ShouldBe(["((string)null!)!", "null!", "(default(string))!", "null!"]);
    }

    [Theory(DisplayName = "The project and physical document must both be production sources")]
    [InlineData("src", "Example.cs", true)]
    [InlineData("src", "Example.g.cs", true)]
    [InlineData("src", "Example.designer.cs", true)]
    [InlineData("src", "../Shared/Example.g.cs", true)]
    [InlineData("src", "../../Outside/Example.cs", false)]
    [InlineData("src", "Generated/Example.cs", false)]
    [InlineData("src", "Migrations/Example.g.cs", false)]
    [InlineData("src", "bin/Example.cs", false)]
    [InlineData("src", "obj/Example.g.cs", false)]
    [InlineData("tests", "Example.cs", false)]
    [InlineData("tools", "Example.cs", false)]
    [InlineData("tests", "../../src/Shared/Example.g.cs", false)]
    public async Task ProductionScope(string scope, string path, bool expected)
    {
        using var workspace = new ConventionWorkspace();
        var root = $"/repo/{scope}/Project/";
        var document = workspace.Add("class Sample { string Value => null!; }", root + path);
        var config = SourceText.From($"is_global = true\nbuild_property.ProjectDir = {root}");
        var project = document.Project.AddAnalyzerConfigDocument(".globalconfig", config, filePath: "/repo/.globalconfig").Project;

        var diagnostics = await AnalyzeAsync(project);

        diagnostics.Select(item => item.Id).ShouldBe(expected ? [CoreDiagnosticIds.SuppressedNull] : Array.Empty<string>());
    }

    [Theory(DisplayName = "Generated code markers do not enable unrelated checks")]
    [InlineData("// <auto-generated/>")]
    [InlineData("[System.CodeDom.Compiler.GeneratedCode(\"Probe\", \"1.0\")]")]
    [InlineData("#line hidden")]
    public async Task GeneratedMarkers(string marker)
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("").WithText(SourceText.From($$"""
            {{marker}}
            class Sample
            {
                System.DateTime Now => System.DateTime.Now;
                string Value => default!;
            }
            """));

        var diagnostics = await AnalyzeAsync(document.Project);

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.SuppressedNull);
    }
}
