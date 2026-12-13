using PANiXiDA.Core.Analyzers.Shared.Diagnostics;
using PANiXiDA.Core.Analyzers.UnitTests.Workspace;

using static PANiXiDA.Core.Analyzers.UnitTests.Workspace.OptionsWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions.Options;

public sealed class OptionsContractsTests
{
    [Fact(DisplayName = "A source interface with the framework metadata name cannot substitute for the real contract")]
    public async Task FakeContract()
    {
        using var workspace = new OptionsWorkspace();
        workspace.WithOptions().WithValidator().Register(Pair + Startup)
            .Add("Fake.cs", "namespace Microsoft.Extensions.Options; public interface IValidateOptions<T> { }");

        var diagnostics = await workspace.Analyze();

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.OptionsValidator);
        diagnostics.Single().GetMessage().ShouldContain("implement");
    }

    [Theory(DisplayName = "The expected validator must implement the exact closed options interface")]
    [InlineData("class StoreOptionsValidator { }")]
    [InlineData("class StoreOptionsValidator : System.IDisposable { public void Dispose() { } }")]
    [InlineData("class StoreOptionsValidator : IValidateOptions<object> { public ValidateOptionsResult Validate(string name, object value) => ValidateOptionsResult.Success; }")]
    [InlineData("class Nested { public class StoreOptionsValidator { } }")]
    public async Task InvalidContract(string declaration)
    {
        using var workspace = new OptionsWorkspace();
        workspace.WithOptions().Add(ValidatorFile, "namespace Settings; " + declaration).Register(Startup);

        var diagnostics = await workspace.Analyze();

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.OptionsValidator);
    }

    [Fact(DisplayName = "Matching method names on unrelated types cannot register or validate options")]
    public async Task FakeServices()
    {
        using var workspace = new OptionsWorkspace();
        workspace.WithOptions().WithValidator()
            .Add("Fake.cs", """
                class Fake
                {
                    public void AddSingleton<T, U>() { }
                    public Fake AddOptions<T>() => this;
                    public void ValidateOnStart() { }
                }
                """)
            .Register("var fake = new Fake();" + (Pair + Startup).Replace("services.", "fake."));

        var diagnostics = await workspace.Analyze();

        diagnostics.Select(d => d.Id).Order().ShouldBe([CoreDiagnosticIds.OptionsValidator, CoreDiagnosticIds.OptionsStartup]);
    }
}
