using System.Collections.Immutable;

using Microsoft.CodeAnalysis;

namespace PANiXiDA.Core.Analyzers.Conventions.Options;

internal sealed class OptionsContracts
{
    private const string OptionsAssembly = "Microsoft.Extensions.Options";
    private const string ServicesAssembly = "Microsoft.Extensions.DependencyInjection.Abstractions";
    private const string Extensions = "Microsoft.Extensions.DependencyInjection.";
    private const string ConfigurationAssembly = OptionsAssembly + ".ConfigurationExtensions";
    private const string AnnotationsAssembly = OptionsAssembly + ".DataAnnotations";
    private static readonly ImmutableArray<byte> PublicKeyToken =
        [0xad, 0xb9, 0x79, 0x38, 0x29, 0xdd, 0xae, 0x60];

    private readonly INamedTypeSymbol? validator;
    private readonly INamedTypeSymbol? services;
    private readonly INamedTypeSymbol? registrations;
    private readonly INamedTypeSymbol? startup;
    private readonly INamedTypeSymbol? builder;
    private readonly INamedTypeSymbol? configuration;
    private readonly INamedTypeSymbol? annotations;

    internal OptionsContracts(Compilation compilation)
    {
        validator = Resolve(OptionsAssembly, OptionsAssembly + ".IValidateOptions`1");
        services = Resolve(ServicesAssembly, Extensions + "ServiceCollectionServiceExtensions");
        registrations = Resolve(OptionsAssembly, Extensions + "OptionsServiceCollectionExtensions");
        startup = Resolve(OptionsAssembly, Extensions + "OptionsBuilderExtensions");
        builder = Resolve(OptionsAssembly, OptionsAssembly + ".OptionsBuilder`1");
        configuration = Resolve(ConfigurationAssembly, Extensions + "OptionsBuilderConfigurationExtensions");
        annotations = Resolve(AnnotationsAssembly, Extensions + "OptionsBuilderDataAnnotationsExtensions");

        INamedTypeSymbol? Resolve(string assembly, string metadataName) =>
            compilation.GetTypesByMetadataName(metadataName).FirstOrDefault(type =>
                type.ContainingAssembly.Name == assembly &&
                type.ContainingAssembly.Identity.PublicKeyToken.SequenceEqual(PublicKeyToken));
    }

    internal bool IsValidator(INamedTypeSymbol type) =>
        SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, validator);

    internal bool Validates(INamedTypeSymbol implementation, INamedTypeSymbol options) =>
        implementation.AllInterfaces.Any(type => IsValidator(type) &&
            SymbolEqualityComparer.Default.Equals(type.TypeArguments[0], options));

    internal bool IsServiceRegistration(IMethodSymbol method) =>
        method is { Arity: 2, Name: "AddScoped" or "AddSingleton" or "AddTransient" } &&
        SymbolEqualityComparer.Default.Equals(method.ContainingType, services);

    internal INamedTypeSymbol? RegisteredOptions(IMethodSymbol method) =>
        method is { Name: "AddOptions", Arity: 1 } && method.TypeArguments[0] is INamedTypeSymbol options &&
        SymbolEqualityComparer.Default.Equals(method.ContainingType, registrations) &&
        OptionsTypes.IsConfiguration(options)
            ? options : null;

    internal bool IsValidateOnStart(IMethodSymbol method) =>
        method.Name == "ValidateOnStart" &&
        SymbolEqualityComparer.Default.Equals(method.ContainingType, startup);

    internal bool PreservesBuilder(IMethodSymbol method) =>
        SymbolEqualityComparer.Default.Equals(method.ContainingType.OriginalDefinition, builder) ||
        SymbolEqualityComparer.Default.Equals(method.ContainingType, configuration) ||
        SymbolEqualityComparer.Default.Equals(method.ContainingType, annotations);
}
