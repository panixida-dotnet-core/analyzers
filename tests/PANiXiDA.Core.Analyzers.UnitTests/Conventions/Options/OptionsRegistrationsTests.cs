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

    [Theory(DisplayName = "Each external options builder requires its own startup validation")]
    [InlineData("services.AddOptions<StoreOptions>()")]
    [InlineData("services.AddOptions<StoreOptions>(\"backup\")")]
    [InlineData("OptionsServiceCollectionExtensions.AddOptions<StoreOptions>(services)")]
    [InlineData("OptionsServiceCollectionExtensions.AddOptions<StoreOptions>(services, \"backup\")")]
    [InlineData("Services.AddOptions<StoreOptions>(services)")]
    public async Task ExternalBuilder(string call)
    {
        using var owner = new OptionsWorkspace();
        owner.WithOptions().WithValidator().Register(Pair + Startup);
        (await owner.Analyze()).ShouldBeEmpty();
        using var host = new OptionsWorkspace(Host);
        await host.Reference(owner);
        host.Add("Aliases.cs", "global using Services = Microsoft.Extensions.DependencyInjection.OptionsServiceCollectionExtensions;")
            .Register($"{Startup} {call}.Bind(config); {Startup}");

        var diagnostics = await host.Analyze();

        var diagnostic = diagnostics.ShouldHaveSingleItem();
        diagnostic.Id.ShouldBe(CoreDiagnosticIds.OptionsStartup);
        diagnostic.GetMessage().ShouldContain(Host);
        diagnostic.GetMessage().ShouldContain("ValidateOnStart");
        ConventionWorkspace.Text(diagnostic).ShouldBe(call);
    }

    [Theory(DisplayName = "Consumers need no default registration or local validator for referenced options")]
    [InlineData("")]
    [InlineData("services.AddOptions();")]
    [InlineData("services.AddOptions<StoreOptions>(\"backup\").Bind(config).ValidateOnStart();")]
    [InlineData("OptionsBuilderExtensions.ValidateOnStart(OptionsServiceCollectionExtensions.AddOptions<StoreOptions>(services));")]
    public async Task ExternalRegistrationIsOptional(string statements)
    {
        using var application = new OptionsWorkspace(Application);
        application.WithOptions();
        using var host = new OptionsWorkspace(Host);
        await host.Reference(application);
        host.Register(statements);

        var diagnostics = await host.Analyze();

        diagnostics.ShouldBeEmpty();
    }

    [Fact(DisplayName = "An external registration cannot substitute for the required Infrastructure registration")]
    public async Task ApplicationRegistration()
    {
        using var application = new OptionsWorkspace(Application);
        application.WithOptions().Register(Startup + "services.AddOptions<StoreOptions>();");
        using var infrastructure = new OptionsWorkspace(Infrastructure);
        await infrastructure.Reference(application);
        infrastructure.InfrastructureValidator()
            .Register(Pair.Replace(" StoreOptionsValidator", $" {InfrastructureNamespace}.StoreOptionsValidator"));

        var external = await application.Analyze();
        var required = await infrastructure.Analyze();

        external.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.OptionsStartup);
        external.Single().GetMessage().ShouldContain("ValidateOnStart");
        required.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.OptionsStartup);
        required.Single().GetMessage().ShouldContain("default options");
    }

    [Fact(DisplayName = "Independent external calls are matched by symbol and diagnosed once per invalid chain")]
    public async Task ExternalContracts()
    {
        using var owner = new OptionsWorkspace(Application);
        owner.WithOptions().Add("Types.cs", """
            namespace Other;
            public class BaseOptions { public const string SectionName = "Base"; }
            public class StoreOptions : BaseOptions { }
            public class UnrelatedOptions { public static readonly string SectionName = "Other"; }
            public class Fake { public void AddOptions<T>() { } }
            """);
        using var host = new OptionsWorkspace(Host);
        await host.Reference(owner);
        host.Add("Generic.cs", """
            class Generic
            {
                void Add<T>(IServiceCollection services) where T : class => services.AddOptions<T>();
            }
            """).Register("""
                services.AddOptions<Other.StoreOptions>();
                services.AddOptions<Other.UnrelatedOptions>();
                new Other.Fake().AddOptions<StoreOptions>();
                services.AddOptions<StoreOptions>();
                services.AddOptions<StoreOptions>("valid").ValidateOnStart();
                services.AddOptions<Other.BaseOptions>("other");
                """);

        var diagnostics = await host.Analyze();

        diagnostics.ShouldAllBe(d => d.Id == CoreDiagnosticIds.OptionsStartup);
        diagnostics.Select(ConventionWorkspace.Text).ShouldBe(
            ["services.AddOptions<StoreOptions>()", "services.AddOptions<Other.BaseOptions>(\"other\")"]);
    }

    [Fact(DisplayName = "A namesake extension on a referenced builder cannot enable startup validation")]
    public async Task ExternalFakeValidation()
    {
        using var owner = new OptionsWorkspace(Application);
        owner.WithOptions();
        using var host = new OptionsWorkspace(Host);
        await host.Reference(owner);
        host.Add("OtherExtensions.cs", """
            static class OtherExtensions
            {
                public static OptionsBuilder<StoreOptions> ValidateOnStart(this OptionsBuilder<StoreOptions> builder) => builder;
            }
            """).Register(Startup);

        var diagnostics = await host.Analyze();

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.OptionsStartup);
    }
}
