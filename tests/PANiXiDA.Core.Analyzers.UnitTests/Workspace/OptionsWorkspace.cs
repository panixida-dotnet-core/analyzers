using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace PANiXiDA.Core.Analyzers.UnitTests.Workspace;

internal sealed class OptionsWorkspace : IDisposable
{
    internal const string Application = "Shop.Application";
    internal const string Host = "Shop.Host";
    internal const string Infrastructure = "Shop.Infrastructure";
    internal const string OptionFile = "Options/Store/StoreOptions.cs";
    internal const string ValidatorFile = "Options/Store/StoreOptionsValidator.cs";
    internal const string OptionType = """
        namespace Settings;
        public sealed partial class StoreOptions { public const string SectionName = "Store"; }
        """;
    internal const string ValidatorType = """
        namespace Settings;
        public sealed partial class StoreOptionsValidator : IValidateOptions<StoreOptions>
        {
            public ValidateOptionsResult Validate(string name, StoreOptions options) => ValidateOptionsResult.Success;
        }
        """;
    internal const string Pair = "services.AddSingleton<IValidateOptions<StoreOptions>, StoreOptionsValidator>();";
    internal const string Startup = "services.AddOptions<StoreOptions>().ValidateOnStart();";
    internal const string InfrastructureNamespace = "Shop.Infrastructure.Storage.Options.Store";

    private const string Imports = """
        global using Microsoft.Extensions.Options;
        global using Microsoft.Extensions.DependencyInjection;
        global using Microsoft.Extensions.Configuration;
        global using Settings;
        """;

    private readonly ConventionWorkspace workspace = new();
    private readonly string root;
    private Project project;

    internal OptionsWorkspace(string assembly = "Shop.Presentation", string scope = "src")
    {
        root = $"/repo/{scope}/{assembly}/";
        project = workspace.Add("namespace Settings { }", root + "Anchor.cs").Project.WithAssemblyName(assembly);
        Add("Imports.cs", Imports);
    }

    internal OptionsWorkspace Add(string path, string code)
    {
        project = project.AddDocument(Path.GetFileName(path), SourceText.From(code), filePath: root + path).Project;
        return this;
    }

    internal OptionsWorkspace WithoutAuthoredSources()
    {
        foreach (var document in project.DocumentIds.ToArray())
        {
            project = project.RemoveDocument(document);
        }

        return this;
    }

    internal OptionsWorkspace WithProjectDirectory()
    {
        var config = SourceText.From($"""
            is_global = true
            build_property.ProjectDir = {root}
            """);
        project = project.AddAnalyzerConfigDocument(".globalconfig", config, filePath: "/repo/.globalconfig").Project;
        return this;
    }

    internal OptionsWorkspace WithOptions() => Add(OptionFile, OptionType);

    internal OptionsWorkspace WithValidator() => Add(ValidatorFile, ValidatorType);

    internal OptionsWorkspace InfrastructureValidator(string area = "Storage", string folder = "Storage")
    {
        var ns = $"Shop.Infrastructure.{area}.Options.Store";
        return Add(folder + "/" + ValidatorFile, ValidatorType.Replace("namespace Settings;", $"namespace {ns};"));
    }

    internal OptionsWorkspace Register(string statements, string file = "Services.cs") =>
        Add(file, $$"""
            internal class Registration
            {
                void Run(IServiceCollection services, IConfiguration config)
                {
                    {{statements}}
                }
            }
            """);

    internal async Task Reference(OptionsWorkspace other)
    {
        var compilation = (await other.project.GetCompilationAsync(ConventionWorkspace.Token))!;
        compilation.GetDiagnostics(ConventionWorkspace.Token).Where(item => item.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        project = project.AddMetadataReference(compilation.ToMetadataReference());
    }

    internal Task<ImmutableArray<Diagnostic>> Analyze() => ConventionWorkspace.AnalyzeAsync(project);

    public void Dispose() => workspace.Dispose();
}
