using PANiXiDA.Core.Analyzers.Shared.Diagnostics;
using PANiXiDA.Core.Analyzers.UnitTests.Workspace;

using static PANiXiDA.Core.Analyzers.UnitTests.Workspace.OptionsWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions.Options;

public sealed class ApplicationOptionsValidatorScopeTests
{
    [Theory(DisplayName = "Internal Application options require access for their own Infrastructure assembly")]
    [InlineData(null, false)]
    [InlineData("Other.Infrastructure", false)]
    [InlineData("Shop.Infrastructure, Version=not-a-version", false)]
    [InlineData("", false)]
    [InlineData(Infrastructure, true)]
    public async Task InternalOptions(string? friend, bool accessible)
    {
        using var workspace = new OptionsWorkspace(Application);
        workspace.Add(OptionFile, OptionType.Replace("public sealed", "internal sealed"));
        if (friend is not null)
        {
            workspace.Add("Friends.cs", $$"""
                [assembly: System.Runtime.CompilerServices.InternalsVisibleTo("{{friend}}")]
                """);
        }

        var diagnostics = await workspace.Analyze();

        if (accessible)
        {
            diagnostics.ShouldBeEmpty();
        }
        else
        {
            diagnostics.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.OptionsValidator);
            diagnostics.Single().GetMessage().ShouldContain(Infrastructure);
        }
    }

    [Theory(DisplayName = "Application options cannot be hidden inside an inaccessible declaration")]
    [InlineData("internal", "public", false)]
    [InlineData("public", "private", true)]
    [InlineData("file", "public", true)]
    [InlineData("public", "protected", true)]
    [InlineData("public", "protected internal", false)]
    public async Task InaccessibleContainingDeclarations(string outer, string nested, bool friend)
    {
        using var workspace = new OptionsWorkspace(Application);
        workspace.Add(OptionFile, $$"""
            namespace Settings;

            {{outer}} class Container
            {
                {{nested}} class StoreOptions { public const string SectionName = "Store"; }
            }
            """);
        if (friend)
        {
            workspace.Add("Friends.cs", $$"""
                [assembly: System.Runtime.CompilerServices.InternalsVisibleTo("{{Infrastructure}}")]
                """);
        }

        var diagnostics = await workspace.Analyze();

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.OptionsValidator);
    }

    [Theory(DisplayName = "A top-level validator namesake counts without the validator contract")]
    [InlineData("Billing/Options/Store/StoreOptionsValidator.cs", "Billing.Options.Store", true)]
    [InlineData("Generated/StoreOptionsValidator.g.cs", "Billing.Options.Store", true)]
    [InlineData("Billing/Other/StoreOptionsValidator.cs", "Billing.Other", false)]
    [InlineData("Billing/Options/Other/StoreOptionsValidator.cs", "Billing.Options.Other", false)]
    public async Task AdditionalNamesake(string file, string namespaceTail, bool violates)
    {
        using var application = new OptionsWorkspace(Application);
        application.WithOptions();
        using var infrastructure = new OptionsWorkspace(Infrastructure);
        await infrastructure.Reference(application);
        infrastructure.InfrastructureValidator().Add(file, $$"""
            namespace {{Infrastructure}}.{{namespaceTail}};
            public class StoreOptionsValidator;
            """)
            .Register(Pair.Replace(" StoreOptionsValidator", $" {InfrastructureNamespace}.StoreOptionsValidator") + Startup);

        var diagnostics = await infrastructure.Analyze();

        if (violates)
        {
            diagnostics.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.OptionsValidator);
            diagnostics.Single().GetMessage().ShouldContain("found 2");
        }
        else
        {
            diagnostics.ShouldBeEmpty();
        }
    }

    [Theory(DisplayName = "Infrastructure without authored sources requires one validator for Application options")]
    [InlineData("src", false, 0, true)]
    [InlineData("src", true, 0, true)]
    [InlineData("src", true, 1, false)]
    [InlineData("src", true, 2, true)]
    [InlineData("tests", true, 0, false)]
    [InlineData("tools", true, 0, false)]
    public async Task InfrastructureWithoutAuthoredSources(string scope, bool generated, int validators, bool violates)
    {
        using var application = new OptionsWorkspace(Application);
        application.WithOptions();
        using var infrastructure = new OptionsWorkspace(Infrastructure, scope);
        infrastructure.WithoutAuthoredSources().WithProjectDirectory();
        await infrastructure.Reference(application);
        if (generated)
        {
            infrastructure.Add("Anchor.g.cs", "namespace Shop.Infrastructure;");
        }

        for (var index = 0; index < validators; index++)
        {
            infrastructure.Add($"Generated/Validator{index}.g.cs", $$"""
                namespace {{Infrastructure}}.Area{{index}}.Options.Store;
                public class StoreOptionsValidator;
                """);
        }

        var diagnostics = await infrastructure.Analyze();

        if (violates)
        {
            diagnostics.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.OptionsValidator);
            diagnostics.Single().GetMessage().ShouldContain($"found {validators}");
            diagnostics.Single().Location.IsInSource.ShouldBeFalse();
        }
        else
        {
            diagnostics.ShouldBeEmpty();
        }
    }

    [Theory(DisplayName = "Generated Application options must be accessible from their Infrastructure project")]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public async Task GeneratedApplicationOptions(bool authoredAnchor, bool isPublic, bool friend)
    {
        using var application = new OptionsWorkspace(Application);
        if (!authoredAnchor)
        {
            application.WithoutAuthoredSources();
        }

        application.WithProjectDirectory().Add("StoreOptions.g.cs",
            isPublic ? OptionType : OptionType.Replace("public sealed", "internal sealed"));
        if (friend)
        {
            application.Add("Friends.g.cs", $$"""
                [assembly: System.Runtime.CompilerServices.InternalsVisibleTo("{{Infrastructure}}")]
                """);
        }

        var diagnostics = await application.Analyze();

        if (isPublic || friend)
        {
            diagnostics.ShouldBeEmpty();
        }
        else
        {
            diagnostics.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.OptionsValidator);
            diagnostics.Single().GetMessage().ShouldContain(Infrastructure);
        }
    }

    [Fact(DisplayName = "Unrelated assembly attributes do not grant Infrastructure access")]
    public async Task UnrelatedAssemblyAttribute()
    {
        using var workspace = new OptionsWorkspace(Application);
        workspace.Add(OptionFile, OptionType.Replace("public sealed", "internal sealed"));
        workspace.Add("Metadata.cs", """
            [assembly: System.Reflection.AssemblyMetadata("Friend", "Shop.Infrastructure")]
            """);

        var diagnostics = await workspace.Analyze();

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.OptionsValidator);
    }

    [Fact(DisplayName = "A missing Infrastructure namespace still reports the missing validator")]
    public async Task MissingInfrastructureNamespace()
    {
        using var application = new OptionsWorkspace(Application);
        application.WithOptions();
        using var infrastructure = new OptionsWorkspace(Infrastructure);
        await infrastructure.Reference(application);
        infrastructure.Register(Startup);

        var diagnostics = await infrastructure.Analyze();

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.OptionsValidator);
    }
}
