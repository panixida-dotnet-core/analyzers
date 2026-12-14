using PANiXiDA.Core.Analyzers.Shared.Diagnostics;

using static PANiXiDA.Core.Analyzers.UnitTests.Workspace.XunitWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions.Testing;

public sealed class TestSectionsTests
{
    [Theory(DisplayName = "A test needs two top-level sections with an assertion somewhere in its final section")]
    [InlineData("=> Assert.True(true);")]
    [InlineData("{ }")]
    [InlineData("{ Assert.True(true); }")]
    [InlineData("{ var value = true; Assert.True(value); }")]
    [InlineData("{ var value = true;\n    Assert.True(value); }")]
    [InlineData("{ var value = true; /* space */\nAssert.True(value); }")]
    [InlineData("{ var value = true;\n\n_ = value; }")]
    [InlineData("{ var value = true;\n\nAssert.True(value);\n\n_ = value; }")]
    [InlineData("{ if (true) { var value = true;\n\nAssert.True(value); } }")]
    [InlineData("{ var value = true;\n\nXunit.Assert.True(value); }")]
    [InlineData("{ var value = true;\n\nvalue.ToString(); }")]
    public async Task InvalidBody(string body)
    {
        var diagnostics = await CheckMethod(body: body);

        diagnostics.ShouldBe([CoreDiagnosticIds.TestBody]);
    }

    [Theory(DisplayName = "The separator counts line feeds between statements including comment and whitespace lines")]
    [InlineData("\n\n")]
    [InlineData("\n \t\n")]
    [InlineData("\r\n\r\n")]
    [InlineData("\n// assertion\n")]
    [InlineData(" /* first\nsecond\nthird */ ")]
    public async Task Separators(string separator)
    {
        var diagnostics = await CheckMethod(body: "{ var value = true;" + separator + "Assert.True(value); }");

        diagnostics.ShouldBeEmpty();
    }

    [Theory(DisplayName = "Assertions include nested invocations and the existing case-sensitive wrapper names")]
    [InlineData("Assert.True(value);", true)]
    [InlineData("Assert.Equal<bool>(true, value);", true)]
    [InlineData("value.ShouldBeTrue();", true)]
    [InlineData("if (value) { Assert.True(value); }", true)]
    [InlineData("System.Action action = () => Assert.True(value);", true)]
    [InlineData("Assert.True(value);\n_ = value;", true)]
    [InlineData("AssertResult();", true)]
    [InlineData("ItShouldPass();", true)]
    [InlineData("Check();", true)]
    [InlineData("this.Check();", true)]
    [InlineData("Received().Call();", true)]
    [InlineData("this.DidNotReceive().Call();", true)]
    [InlineData("check();", false)]
    [InlineData("CanAssert();", false)]
    [InlineData("Check<int>();", false)]
    [InlineData("this.Check<int>();", true)]
    [InlineData("((System.Action)Call)();", false)]
    public async Task AssertionNames(string statement, bool expected)
    {
        var code = $$"""
            using Xunit;
            using Shouldly;
            class Sample
            {
                void Check() { }
                void Check<T>() { }
                void check() { }
                void AssertResult() { }
                void ItShouldPass() { }
                void CanAssert() { }
                void Call() { }
                Sample Received() => this;
                Sample DidNotReceive() => this;

                [Fact(DisplayName = "{{Description}}")]
                public void {{Method}}()
                {
                    var value = true;

                    {{statement}}
                }
            }
            """;

        var diagnostics = await Check(code);

        string[] expectedIds = expected ? [] : [CoreDiagnosticIds.TestBody];
        diagnostics.ShouldBe(expectedIds);
    }
}
