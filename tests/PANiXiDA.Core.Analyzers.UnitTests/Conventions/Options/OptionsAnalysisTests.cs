using PANiXiDA.Core.Analyzers.Shared.Diagnostics;
using PANiXiDA.Core.Analyzers.UnitTests.Workspace;

using static PANiXiDA.Core.Analyzers.UnitTests.Workspace.OptionsWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions.Options;

public sealed class OptionsAnalysisTests
{
    [Theory(DisplayName = "Presentation, Infrastructure and other local options require their own validator and startup registration")]
    [InlineData("Shop.Presentation")]
    [InlineData(Infrastructure)]
    [InlineData("Host")]
    public async Task SameAssembly(string assembly)
    {
        using var workspace = new OptionsWorkspace(assembly);
        workspace.WithOptions().WithValidator().Register(Pair + Startup);

        var diagnostics = await workspace.Analyze();

        diagnostics.ShouldBeEmpty();
    }

    [Theory(DisplayName = "Locally scoped options must be accessible to a validator in a separate file")]
    [InlineData("internal", "private")]
    [InlineData("internal", "private protected")]
    [InlineData("file", "public")]
    public async Task InaccessibleNestedOptions(string outer, string nested)
    {
        using var workspace = new OptionsWorkspace();
        workspace.Add(OptionFile, $$"""
            namespace Settings;
            {{outer}} class Container
            {
                {{nested}} class StoreOptions { public const string SectionName = "Store"; }
                private class StoreOptionsValidator : IValidateOptions<StoreOptions>
                {
                    public ValidateOptionsResult Validate(string name, StoreOptions options) => ValidateOptionsResult.Success;
                }
                void Register(IServiceCollection services)
                {
                    {{Pair}}
                    {{Startup}}
                }
            }
            """);

        var diagnostics = await workspace.Analyze();

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.OptionsValidator);
        diagnostics.Single().GetMessage().ShouldContain("accessible to a top-level validator");
    }

    [Fact(DisplayName = "File-local options still require startup registration and a dedicated file")]
    public async Task FileLocalOptions()
    {
        using var workspace = new OptionsWorkspace();
        workspace.Add("Wrong.cs", OptionType.Replace("public sealed", "file sealed"));

        var diagnostics = await workspace.Analyze();

        diagnostics.Select(d => d.Id).Order().ShouldBe(
            [CoreDiagnosticIds.OptionsValidator, CoreDiagnosticIds.OptionsStartup, CoreDiagnosticIds.OptionsDirectory]);
        diagnostics.Single(d => d.Id == CoreDiagnosticIds.OptionsValidator).GetMessage().ShouldContain("accessible to a top-level validator");
    }

    [Fact(DisplayName = "An Application declaration can be checked locally only for its physical source location")]
    public async Task ApplicationWithoutInfrastructure()
    {
        using var application = new OptionsWorkspace(Application);
        application.WithOptions();

        var diagnostics = await application.Analyze();

        diagnostics.ShouldBeEmpty();
    }

    [Fact(DisplayName = "Only matching Infrastructure sees a completely missing Application registration")]
    public async Task MissingBoth()
    {
        using var application = new OptionsWorkspace(Application);
        application.WithOptions();
        using var infrastructure = new OptionsWorkspace(Infrastructure);
        using var other = new OptionsWorkspace("Other.Infrastructure");
        await infrastructure.Reference(application);
        await other.Reference(application);

        var diagnostics = await infrastructure.Analyze();

        diagnostics.Select(d => d.Id).Order().ShouldBe([CoreDiagnosticIds.OptionsValidator, CoreDiagnosticIds.OptionsStartup]);
        diagnostics.ShouldAllBe(d => d.Location.IsInSource && d.GetMessage().Contains("Settings.StoreOptions"));
        (await other.Analyze()).ShouldBeEmpty();
    }

    [Theory(DisplayName = "The Application validator belongs in an Infrastructure area beside its own registration")]
    [InlineData("Storage", true, false)]
    [InlineData("Storage", false, false)]
    [InlineData("Wrong", true, true)]
    [InlineData("Nested/Storage", true, true)]
    [InlineData("Wrong", false, true)]
    public async Task ApplicationArea(string folder, bool projectDirectory, bool invalid)
    {
        using var application = new OptionsWorkspace(Application);
        application.WithOptions();
        using var infrastructure = new OptionsWorkspace(Infrastructure);
        await infrastructure.Reference(application);
        if (projectDirectory)
        {
            infrastructure.WithProjectDirectory();
        }

        infrastructure.InfrastructureValidator(folder: folder)
            .Register(Pair.Replace(" StoreOptionsValidator", $" {InfrastructureNamespace}.StoreOptionsValidator") + Startup);

        var diagnostics = await infrastructure.Analyze();

        diagnostics.Select(d => d.Id).ShouldBe(invalid ? [CoreDiagnosticIds.OptionsValidator] : Array.Empty<string>());
    }

    [Fact(DisplayName = "Two matching top-level validators in different areas violate uniqueness")]
    public async Task DuplicateValidators()
    {
        using var application = new OptionsWorkspace(Application);
        application.WithOptions();
        using var infrastructure = new OptionsWorkspace(Infrastructure);
        await infrastructure.Reference(application);
        infrastructure.InfrastructureValidator().InfrastructureValidator("Billing", "Billing").Register(Startup);

        var diagnostics = await infrastructure.Analyze();

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.OptionsValidator);
        diagnostics.Single().GetMessage().ShouldContain("found 2");
    }

    [Theory(DisplayName = "Other projects and excluded paths do not contribute declarations or registrations")]
    [InlineData("tests")]
    [InlineData("tools")]
    [InlineData("src/Generated")]
    [InlineData("src/Migrations")]
    [InlineData("src/bin")]
    [InlineData("src/obj")]
    public async Task ExcludedScope(string scope)
    {
        using var workspace = new OptionsWorkspace(scope: scope);
        workspace.WithOptions().Register("services.AddOptions<StoreOptions>();");

        var diagnostics = await workspace.Analyze();

        diagnostics.ShouldBeEmpty();
    }

    [Theory(DisplayName = "Excluded and generated registrations cannot satisfy authored options")]
    [InlineData("Generated/Services.cs")]
    [InlineData("Migrations/Services.cs")]
    [InlineData("Services.g.cs")]
    public async Task ExcludedRegistrations(string file)
    {
        using var workspace = new OptionsWorkspace();
        workspace.WithOptions().WithValidator().Register(Pair + Startup, file);

        var diagnostics = await workspace.Analyze();

        diagnostics.Select(d => d.Id).Order().ShouldBe([CoreDiagnosticIds.OptionsValidator, CoreDiagnosticIds.OptionsStartup]);
    }

    [Fact(DisplayName = "Namesake Application options cannot bypass validator name uniqueness")]
    public async Task NamesakeApplications()
    {
        using var application = new OptionsWorkspace(Application);
        application.WithOptions().Add("Billing/" + OptionFile, OptionType.Replace("Settings", "Billing"));
        using var infrastructure = new OptionsWorkspace(Infrastructure);
        await infrastructure.Reference(application);
        const string billingNamespace = "Shop.Infrastructure.Billing.Options.Store";
        infrastructure.InfrastructureValidator()
            .Add("Billing/" + ValidatorFile, ValidatorType.Replace("namespace Settings;", $"namespace {billingNamespace};")
                .Replace("StoreOptions>", "global::Billing.StoreOptions>")
                .Replace("StoreOptions options", "global::Billing.StoreOptions options"))
            .Register($$"""
                services.AddSingleton<IValidateOptions<StoreOptions>, {{InfrastructureNamespace}}.StoreOptionsValidator>();
                services.AddSingleton<IValidateOptions<Billing.StoreOptions>, {{billingNamespace}}.StoreOptionsValidator>();
                services.AddOptions<StoreOptions>().ValidateOnStart();
                services.AddOptions<Billing.StoreOptions>().ValidateOnStart();
                """);

        var diagnostics = await infrastructure.Analyze();

        diagnostics.Length.ShouldBe(2);
        diagnostics.ShouldAllBe(d => d.Id == CoreDiagnosticIds.OptionsValidator && d.GetMessage().Contains("found 2"));
    }

    [Theory(DisplayName = "External startup checks only apply to authored production registrations")]
    [InlineData("tests", "Services.cs")]
    [InlineData("tools", "Services.cs")]
    [InlineData("src", "Generated/Services.cs")]
    [InlineData("src", "Migrations/Services.cs")]
    [InlineData("src", "bin/Services.cs")]
    [InlineData("src", "obj/Services.cs")]
    [InlineData("src", "Services.g.cs")]
    public async Task ExcludedExternalRegistration(string scope, string file)
    {
        using var application = new OptionsWorkspace(Application);
        application.WithOptions();
        using var host = new OptionsWorkspace(Host, scope);
        await host.Reference(application);
        host.Register("services.AddOptions<StoreOptions>();", file);

        var diagnostics = await host.Analyze();

        diagnostics.ShouldBeEmpty();
    }

    [Fact(DisplayName = "A locally excluded options declaration stays outside the startup convention")]
    public async Task ExcludedLocalDeclaration()
    {
        using var workspace = new OptionsWorkspace();
        workspace.Add("Generated/" + OptionFile, OptionType).Register("services.AddOptions<StoreOptions>();");

        var diagnostics = await workspace.Analyze();

        diagnostics.ShouldBeEmpty();
    }
}
