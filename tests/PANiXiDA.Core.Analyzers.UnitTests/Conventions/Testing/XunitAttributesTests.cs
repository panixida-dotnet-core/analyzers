using PANiXiDA.Core.Analyzers.Shared.Diagnostics;

using static PANiXiDA.Core.Analyzers.UnitTests.Workspace.XunitWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions.Testing;

public sealed class XunitAttributesTests
{
    [Theory(DisplayName = "Framework attributes are recognized through qualification, aliases and derived test attributes")]
    [InlineData("Fact")]
    [InlineData("Xunit.TheoryAttribute")]
    [InlineData("global::Xunit.FactAttribute")]
    [InlineData("TestCase")]
    [InlineData("Tests::Theory")]
    [InlineData("CustomFact")]
    [InlineData("CustomTheory")]
    [InlineData("System.Obsolete, Fact")]
    public async Task TestAttributes(string attribute)
    {
        var code = $$"""
            using Xunit;
            using TestCase = Xunit.FactAttribute;
            using Tests = Xunit;
            class CustomFactAttribute : FactAttribute;
            class CustomTheoryAttribute : TheoryAttribute;
            class Sample
            {
                [{{attribute}}]
                public void {{Method}}() {{ValidBody}}
            }
            """;

        var diagnostics = await Check(code);

        diagnostics.ShouldBe([CoreDiagnosticIds.TestDisplayName]);
    }

    [Fact(DisplayName = "Unrelated attributes and lookalikes with matching metadata names are ignored")]
    public async Task OtherAttributes()
    {
        const string code = """
            namespace Xunit { class FactAttribute : System.Attribute; }
            class TheoryAttribute : System.Attribute;
            class Sample
            {
                [Xunit.Fact] public void First() { }
                [Theory] public void Second() { }
                [System.Obsolete] public void Third() { }
                public void Helper() { }
            }
            """;

        var diagnostics = await Check(code);

        diagnostics.ShouldBeEmpty();
    }

    [Theory(DisplayName = "DisplayName must be a literal on the test attribute itself")]
    [InlineData("Fact")]
    [InlineData("Fact()")]
    [InlineData("Fact(\"Example.cs\", 1)")]
    [InlineData("Theory(Skip = \"Pending\")")]
    [InlineData("Fact(DisplayName = null)")]
    [InlineData("Theory(DisplayName = Name)")]
    [InlineData("Fact(DisplayName = nameof(Name))")]
    [InlineData("Fact(DisplayName = \"Reader\" + \" should return data when request is valid\")")]
    [InlineData("Fact(DisplayName = $\"{Name}\")")]
    [InlineData("Fact(DisplayName = (Name))")]
    public async Task MissingLiteral(string attribute)
    {
        var code = $$"""
            using Xunit;
            class Sample
            {
                const string Name = "{{Description}}";
                [{{attribute}}]
                public void {{Method}}() {{ValidBody}}
            }
            """;

        var diagnostics = await Check(code);

        diagnostics.ShouldBe([CoreDiagnosticIds.TestDisplayName]);
    }

    [Theory(DisplayName = "Verbatim, escaped and raw literals use their decoded text")]
    [InlineData("@\"Reader should return data when request is valid\"")]
    [InlineData("\"Reader should return data when request is \\u0076alid\"")]
    [InlineData("\"\"\"Reader should return data when request is valid\"\"\"")]
    public async Task ValidLiteral(string expression)
    {
        var code = $$"""
            using Xunit;
            class Sample
            {
                [Theory(DisplayName = {{expression}})]
                public void {{Method}}() {{ValidBody}}
            }
            """;

        var diagnostics = await Check(code);

        diagnostics.ShouldBeEmpty();
    }

    [Theory(DisplayName = "A blank literal also fails the description check just as in source discovery")]
    [InlineData("")]
    [InlineData("  \t")]
    public async Task BlankLiteral(string name)
    {
        var diagnostics = await CheckMethod(description: name);

        diagnostics.ShouldBe([CoreDiagnosticIds.TestDisplayName, CoreDiagnosticIds.TestDescription]);
    }
}
