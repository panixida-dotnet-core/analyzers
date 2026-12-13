using PANiXiDA.Core.Analyzers.Shared.Diagnostics;
using PANiXiDA.Core.Analyzers.UnitTests.Workspace;

using static PANiXiDA.Core.Analyzers.UnitTests.Workspace.OptionsWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions.Options;

public sealed class OptionsDeclarationsTests
{
    [Theory(DisplayName = "The canonical file must have the exact name, directory and declared type")]
    [InlineData("Options/Store/storeOptions.cs")]
    [InlineData("Options/store/StoreOptions.cs")]
    [InlineData("options/Store/StoreOptions.cs")]
    [InlineData("Store/StoreOptions.cs")]
    [InlineData("Options/Store/Other.cs")]
    public async Task WrongOptionsFile(string file)
    {
        using var workspace = new OptionsWorkspace(Application);
        workspace.Add(file, OptionType);

        var diagnostics = await workspace.Analyze();

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.OptionsDirectory);
    }

    [Theory(DisplayName = "Exactly one correctly named file declaring a partial type is required")]
    [InlineData("Other/StoreOptions.cs", true)]
    [InlineData("Other/StoreOptions.Details.cs", false)]
    public async Task PartialOptions(string file, bool duplicate)
    {
        using var workspace = new OptionsWorkspace();
        workspace.WithOptions().WithValidator().Register(Pair + Startup)
            .Add(file, "namespace Settings; public sealed partial class StoreOptions { }");

        var diagnostics = await workspace.Analyze();

        diagnostics.Select(d => d.Id).ShouldBe(duplicate ? [CoreDiagnosticIds.OptionsDirectory] : Array.Empty<string>());
    }

    [Fact(DisplayName = "A namesake file declaring another type does not satisfy the source check")]
    public async Task UnrelatedFile()
    {
        using var workspace = new OptionsWorkspace(Application);
        workspace.Add(OptionFile, "namespace Settings; class Other { }").Add("Wrong.cs", OptionType);

        var diagnostics = await workspace.Analyze();

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.OptionsDirectory);
    }

    [Theory(DisplayName = "Local validators require the exact file, folder and namespace")]
    [InlineData("Options/Store/Validator.cs", "Settings")]
    [InlineData("Other/StoreOptionsValidator.cs", "Settings")]
    [InlineData(ValidatorFile, "Settings.Wrong")]
    public async Task InvalidValidatorLocation(string file, string ns)
    {
        using var workspace = new OptionsWorkspace();
        workspace.WithOptions().Add(file, ValidatorType.Replace("namespace Settings;", $"namespace {ns};"))
            .Register(Pair.Replace(" StoreOptionsValidator", $" {ns}.StoreOptionsValidator") + Startup);

        var diagnostics = await workspace.Analyze();

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.OptionsValidator);
    }

    [Theory(DisplayName = "Application validators require an exact module, one area, Options and the expected name")]
    [InlineData("Other.Infrastructure.Area.Options.Store")]
    [InlineData("Shop.Infrastructure.Options.Store")]
    [InlineData("Shop.Infrastructure.Area.Services.Store")]
    [InlineData("Shop.Infrastructure.Area.Options.Other")]
    public async Task WrongNamespace(string ns)
    {
        using var application = new OptionsWorkspace(Application);
        application.WithOptions();
        using var infrastructure = new OptionsWorkspace(Infrastructure);
        await infrastructure.Reference(application);
        infrastructure.Add("Area/" + ValidatorFile, ValidatorType.Replace("namespace Settings;", $"namespace {ns};"))
            .Register(Startup);

        var diagnostics = await infrastructure.Analyze();

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.OptionsValidator);
        diagnostics.Single().GetMessage().ShouldContain("found 0");
    }

    [Fact(DisplayName = "Every Application validator part must reside in its matching Infrastructure area")]
    public async Task MisplacedPartialValidator()
    {
        using var application = new OptionsWorkspace(Application);
        application.WithOptions();
        using var infrastructure = new OptionsWorkspace(Infrastructure);
        await infrastructure.Reference(application);
        infrastructure.InfrastructureValidator()
            .Add("Other/Details.cs", $"namespace {InfrastructureNamespace}; public sealed partial class StoreOptionsValidator {{ }}")
            .Register(Pair.Replace(" StoreOptionsValidator", $" {InfrastructureNamespace}.StoreOptionsValidator") + Startup);

        var diagnostics = await infrastructure.Analyze();

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.OptionsValidator);
    }
}
