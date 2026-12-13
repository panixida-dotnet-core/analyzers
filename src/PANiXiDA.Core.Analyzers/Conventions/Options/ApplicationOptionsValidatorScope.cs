using Microsoft.CodeAnalysis;

namespace PANiXiDA.Core.Analyzers.Conventions.Options;

internal static class ApplicationOptionsValidatorScope
{
    private const string InfrastructureSuffix = ".Infrastructure";
    private const string InternalsVisibleToAttribute = "System.Runtime.CompilerServices.InternalsVisibleToAttribute";
    private const string OptionsNamespace = "Options";

    internal static string RegistrationAssembly(string application) =>
        application.Substring(0, application.Length - OptionsTypes.Application.Length) + InfrastructureSuffix;

    internal static bool IsAccessible(Compilation compilation, INamedTypeSymbol options, string infrastructure)
    {
        var attributeType = compilation.GetTypeByMetadataName(InternalsVisibleToAttribute);
        var grantsInternals = options.ContainingAssembly.GetAttributes().Any(attribute =>
            SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, attributeType) &&
            attribute.ConstructorArguments.FirstOrDefault().Value is string identity &&
            AssemblyIdentity.TryParseDisplayName(identity, out var friend) &&
            string.Equals(friend.Name, infrastructure, StringComparison.OrdinalIgnoreCase));

        for (var type = options; type is not null; type = type.ContainingType)
        {
            if (type.IsFileLocal || !IsAccessible(type.DeclaredAccessibility, grantsInternals))
            {
                return false;
            }
        }

        return true;
    }

    internal static int CountNamesakes(IAssemblySymbol assembly, INamedTypeSymbol options)
    {
        var prefix = assembly.GlobalNamespace;
        foreach (var segment in assembly.Name.Split('.'))
        {
            var next = FindNamespace(prefix, segment);
            if (next is null)
            {
                return 0;
            }

            prefix = next;
        }

        var folder = OptionsTypes.DirectoryName(options);
        var validator = options.Name + OptionsTypes.ValidatorSuffix;
        return prefix.GetNamespaceMembers().Sum(area =>
        {
            var group = FindNamespace(area, OptionsNamespace);
            var target = group is null ? null : FindNamespace(group, folder);
            return target?.GetTypeMembers(validator, arity: 0).Length ?? 0;
        });
    }

    private static bool IsAccessible(Accessibility accessibility, bool grantsInternals) =>
        accessibility == Accessibility.Public ||
        grantsInternals && accessibility is Accessibility.Internal or Accessibility.ProtectedOrInternal;

    private static INamespaceSymbol? FindNamespace(INamespaceSymbol parent, string name) =>
        parent.GetMembers(name).OfType<INamespaceSymbol>().FirstOrDefault();
}
