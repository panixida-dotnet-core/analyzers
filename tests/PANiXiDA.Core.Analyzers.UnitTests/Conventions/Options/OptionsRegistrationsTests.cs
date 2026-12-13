using PANiXiDA.Core.Analyzers.Shared.Diagnostics;
using PANiXiDA.Core.Analyzers.UnitTests.Workspace;

using static PANiXiDA.Core.Analyzers.UnitTests.Workspace.OptionsWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions.Options;

public sealed class OptionsRegistrationsTests
{
    [Theory(DisplayName = "Genuine registrations include static forms and framework builder chains")]
    [InlineData("AddSingleton", "services.AddOptions<StoreOptions>().Bind(config).ValidateOnStart();")]
    [InlineData("AddScoped", "services.AddOptions<StoreOptions>().Configure(_ => { }).Validate(_ => true).ValidateOnStart();")]
    [InlineData("AddTransient", "OptionsBuilderExtensions.ValidateOnStart(OptionsServiceCollectionExtensions.AddOptions<StoreOptions>(services));")]
    [InlineData("AddTransient", "services.AddOptions<StoreOptions>().BindConfiguration(StoreOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();")]
    public async Task SupportedChains(string method, string chain)
    {
        using var workspace = new OptionsWorkspace();
        workspace.WithOptions().WithValidator().Register(Pair.Replace("AddSingleton", method) + chain);

        var diagnostics = await workspace.Analyze();

        diagnostics.ShouldBeEmpty();
    }

    [Theory(DisplayName = "Every default and named builder must carry its own startup validation")]
    [InlineData("services.AddOptions<StoreOptions>();")]
    [InlineData("services.AddOptions<StoreOptions>(\"secondary\");")]
    [InlineData("services.AddOptions<StoreOptions>().Bind(config);")]
    [InlineData("var builder = services.AddOptions<StoreOptions>(); builder.ValidateOnStart();")]
    [InlineData("Fake.ValidateOnStart(services.AddOptions<StoreOptions>());")]
    [InlineData("Fake.Replace(services.AddOptions<StoreOptions>()).ValidateOnStart();")]
    [InlineData("Fake.Other(services.AddOptions<StoreOptions>()).ValidateOnStart();")]
    [InlineData("Fake.Ignore(1, services.AddOptions<StoreOptions>());")]
    [InlineData("new Fake(services.AddOptions<StoreOptions>());")]
    public async Task Unvalidated(string chain)
    {
        using var workspace = new OptionsWorkspace();
        workspace.WithOptions().WithValidator()
            .Add("Fake.cs", """
                internal class Fake
                {
                    public Fake(OptionsBuilder<StoreOptions> builder) { }
                    public static OptionsBuilder<StoreOptions> ValidateOnStart(OptionsBuilder<StoreOptions> value) => value;
                    public static OptionsBuilder<StoreOptions> Replace(OptionsBuilder<StoreOptions> value) => value;
                    public static OptionsBuilder<object> Other(OptionsBuilder<StoreOptions> value) => value.Services.AddOptions<object>();
                    public static void Ignore(int id, OptionsBuilder<StoreOptions> builder) { }
                }
                """)
            .Register(Pair + Startup + chain);

        var diagnostics = await workspace.Analyze();

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.OptionsStartup);
        diagnostics.Single().GetMessage().ShouldContain("ValidateOnStart");
        ConventionWorkspace.Text(diagnostics.Single()).ShouldStartWith("services.AddOptions<StoreOptions>");
    }

    [Theory(DisplayName = "Other overloads and other option types cannot replace the default registration")]
    [InlineData("")]
    [InlineData("services.AddOptions();")]
    [InlineData("services.AddOptions<StoreOptions>(\"named\").ValidateOnStart();")]
    [InlineData("services.AddOptions<object>().ValidateOnStart();")]
    public async Task MissingDefault(string replacement)
    {
        using var workspace = new OptionsWorkspace();
        workspace.WithOptions().WithValidator().Register(Pair + replacement);

        var diagnostics = await workspace.Analyze();

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.OptionsStartup);
        diagnostics.Single().GetMessage().ShouldContain("default options");
    }

    [Theory(DisplayName = "Supplementary validators are allowed but cannot replace the required pair")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AdditionalValidators(bool includeRequired)
    {
        using var workspace = new OptionsWorkspace();
        workspace.WithOptions().WithValidator()
            .Add("Extra.cs", ValidatorType.Replace("StoreOptionsValidator", "SpecialValidator"))
            .Register(Startup + (includeRequired ? Pair : "") + Pair.Replace("StoreOptionsValidator", "SpecialValidator"));

        var diagnostics = await workspace.Analyze();

        diagnostics.Select(d => d.Id).ShouldBe(includeRequired ? Array.Empty<string>() : [CoreDiagnosticIds.OptionsValidator]);
    }

    [Fact(DisplayName = "Registering a different options service does not register the expected validator")]
    public async Task DifferentService()
    {
        using var workspace = new OptionsWorkspace();
        workspace.WithOptions().WithValidator()
            .Add("Other.cs", ValidatorType.Replace("StoreOptionsValidator", "OtherValidator")
                .Replace("StoreOptions", "object"))
            .Register(Startup + "services.AddScoped<IValidateOptions<object>, OtherValidator>();");

        var diagnostics = await workspace.Analyze();

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.OptionsValidator);
        diagnostics.Single().GetMessage().ShouldContain("register 'StoreOptionsValidator'");
    }
}
