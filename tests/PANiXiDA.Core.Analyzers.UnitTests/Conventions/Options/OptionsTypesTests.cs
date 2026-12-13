using PANiXiDA.Core.Analyzers.Shared.Diagnostics;
using PANiXiDA.Core.Analyzers.UnitTests.Workspace;

using static PANiXiDA.Core.Analyzers.UnitTests.Workspace.OptionsWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions.Options;

public sealed class OptionsTypesTests
{
    private const string Section = """{ public const string SectionName = "Store"; }""";
    private const string InternalOptions = "internal class StoreOptions " + Section;
    private const string InternalContainer = "internal class Outer { public class StoreOptions " + Section + " }";
    private const string PrivateNested = "public class Outer { private class StoreOptions " + Section + " }";

    [Fact(DisplayName = "Only a concrete class declaring its own public constant string section participates")]
    public async Task SectionContract()
    {
        const string types = """
            abstract class BaseOptions { public const string SectionName = "Base"; }
            class DerivedOptions : BaseOptions { }
            class PrivateOptions { private const string SectionName = ""; }
            class ReadOnlyOptions { public static readonly string SectionName = ""; }
            class OtherOptions { public const int SectionName = 2; }
            class PropertyOptions { public string SectionName => ""; }
            class NotSettings { public const string SectionName = ""; }
            struct ValueOptions { public const string SectionName = ""; }
            interface IOptions { const string SectionName = ""; }
            class GenericOptions<T> { public const string SectionName = ""; }
            public sealed record RecordOptions { public const string SectionName = ""; }
            """;
        using var workspace = new OptionsWorkspace(Application);
        workspace.Add("Wrong.cs", types);

        var diagnostics = await workspace.Analyze();

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.OptionsDirectory);
        diagnostics.Single().GetMessage().ShouldContain("RecordOptions");
    }

    [Fact(DisplayName = "Only the sibling Application reference participates even with same-named options in another assembly")]
    public async Task SiblingSymbols()
    {
        using var application = new OptionsWorkspace(Application);
        application.WithOptions();
        using var foreign = new OptionsWorkspace("Other.Application");
        foreign.Add(OptionFile, OptionType.Replace("Settings", "Foreign"));
        using var infrastructure = new OptionsWorkspace(Infrastructure);
        await infrastructure.Reference(application);
        await infrastructure.Reference(foreign);
        infrastructure.Add("Storage/" + ValidatorFile,
                ValidatorType.Replace("namespace Settings;", $"namespace {InfrastructureNamespace};")
                    .Replace("StoreOptions>", "Foreign.StoreOptions>").Replace("StoreOptions options", "Foreign.StoreOptions options"))
            .Register($"""
                services.AddSingleton<IValidateOptions<Foreign.StoreOptions>, {InfrastructureNamespace}.StoreOptionsValidator>();
                services.AddOptions<Foreign.StoreOptions>().ValidateOnStart();
                """);

        var diagnostics = await infrastructure.Analyze();

        diagnostics.Select(d => d.Id).Order().ShouldBe([CoreDiagnosticIds.OptionsValidator, CoreDiagnosticIds.OptionsStartup]);
        diagnostics.ShouldAllBe(d => d.GetMessage().Contains("Settings.StoreOptions"));
    }

    [Fact(DisplayName = "Nested Application settings remain visible when the consumer contains no options calls")]
    public async Task NestedType()
    {
        using var application = new OptionsWorkspace(Application);
        application.Add(OptionFile, """
            namespace Settings;
            public class Container
            {
                public class StoreOptions { public const string SectionName = "Store"; }
            }
            """);
        using var infrastructure = new OptionsWorkspace(Infrastructure);
        await infrastructure.Reference(application);

        var diagnostics = await infrastructure.Analyze();

        diagnostics.Select(item => item.Id).Order().ShouldBe([CoreDiagnosticIds.OptionsValidator, CoreDiagnosticIds.OptionsStartup]);
    }

    [Theory(DisplayName = "Application options must be accessible to the consuming Infrastructure assembly")]
    [InlineData(InternalOptions, false, false)]
    [InlineData(InternalOptions, true, true)]
    [InlineData(InternalContainer, false, false)]
    [InlineData(InternalContainer, true, true)]
    [InlineData(PrivateNested, true, false)]
    public async Task Accessibility(string declaration, bool grantInternals, bool visible)
    {
        using var application = new OptionsWorkspace(Application);
        var friend = grantInternals ? $"[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"{Infrastructure}\")]" : "";
        application.Add(OptionFile, $$"""
            {{friend}}
            namespace Settings;
            {{declaration}}
            """);
        using var infrastructure = new OptionsWorkspace(Infrastructure);
        await infrastructure.Reference(application);

        var diagnostics = await infrastructure.Analyze();

        diagnostics.Select(d => d.Id).Order().ShouldBe(visible
            ? [CoreDiagnosticIds.OptionsValidator, CoreDiagnosticIds.OptionsStartup]
            : Array.Empty<string>());
    }

    [Fact(DisplayName = "Open containing types cannot require a registration for a nested options declaration")]
    public async Task GenericContainer()
    {
        using var workspace = new OptionsWorkspace();
        workspace.Add(OptionFile, """
            namespace Settings;
            public class Outer<T>
            {
                public class Inner
                {
                    public class StoreOptions { public const string SectionName = "Store"; }
                }
            }
            """)
            .Add(ValidatorFile, ValidatorType.Replace("StoreOptions>", "Outer<int>.Inner.StoreOptions>")
                .Replace("StoreOptions options", "Outer<int>.Inner.StoreOptions options"))
            .Register((Pair + Startup).Replace("StoreOptions>", "Outer<int>.Inner.StoreOptions>"));

        var diagnostics = await workspace.Analyze();

        diagnostics.ShouldBeEmpty();
    }
}
