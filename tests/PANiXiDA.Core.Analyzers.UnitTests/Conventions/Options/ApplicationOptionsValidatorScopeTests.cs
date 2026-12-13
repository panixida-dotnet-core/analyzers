using PANiXiDA.Core.Analyzers.Shared.Diagnostics;
using PANiXiDA.Core.Analyzers.UnitTests.Workspace;

using static PANiXiDA.Core.Analyzers.UnitTests.Workspace.OptionsWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions.Options;

public sealed class ApplicationOptionsValidatorScopeTests
{
    [Theory(DisplayName = "Internal Application options require access for their own Infrastructure assembly")]
    [InlineData(null, false)]
    [InlineData("Other.Infrastructure", false)]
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
}
