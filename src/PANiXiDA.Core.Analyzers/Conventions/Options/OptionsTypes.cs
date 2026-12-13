using Microsoft.CodeAnalysis;

namespace PANiXiDA.Core.Analyzers.Conventions.Options;

internal static class OptionsTypes
{
    internal const string Suffix = "Options";
    internal const string ValidatorSuffix = "Validator";
    internal const string Application = ".Application";
    private const string Infrastructure = ".Infrastructure";
    private const string Section = "SectionName";

    internal static bool IsConfiguration(INamedTypeSymbol type) =>
        type is { TypeKind: TypeKind.Class, IsAbstract: false, IsGenericType: false } &&
        type.Name.EndsWith(Suffix, StringComparison.Ordinal) &&
        type.GetMembers(Section).OfType<IFieldSymbol>().Any(field =>
            field is { DeclaredAccessibility: Accessibility.Public, IsConst: true, Type.SpecialType: SpecialType.System_String });

    internal static string DirectoryName(INamedTypeSymbol options) =>
        options.Name.Substring(0, options.Name.Length - Suffix.Length);

    internal static IEnumerable<INamedTypeSymbol> FromApplication(Compilation compilation, CancellationToken token)
    {
        var assembly = compilation.Assembly.Name;
        if (!assembly.EndsWith(Infrastructure, StringComparison.Ordinal))
        {
            yield break;
        }

        var sibling = assembly.Substring(0, assembly.Length - Infrastructure.Length) + Application;
        foreach (var reference in compilation.SourceModule.ReferencedAssemblySymbols.Where(item => item.Name == sibling))
        {
            var options = FindOptions(reference.GlobalNamespace, token);
            foreach (var type in options.Where(item => compilation.IsSymbolAccessibleWithin(item, compilation.Assembly)))
            {
                yield return type;
            }
        }
    }

    private static IEnumerable<INamedTypeSymbol> FindOptions(INamespaceOrTypeSymbol scope, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (scope is INamespaceSymbol ns)
        {
            foreach (var option in ns.GetNamespaceMembers().SelectMany(child => FindOptions(child, token)))
            {
                yield return option;
            }
        }

        foreach (var type in scope.GetTypeMembers())
        {
            if (IsConfiguration(type))
            {
                yield return type;
            }

            foreach (var nested in FindOptions(type, token))
            {
                yield return nested;
            }
        }
    }
}
