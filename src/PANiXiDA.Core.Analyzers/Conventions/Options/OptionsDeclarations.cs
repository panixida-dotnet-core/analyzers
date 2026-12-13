using System.Collections.Concurrent;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace PANiXiDA.Core.Analyzers.Conventions.Options;

internal sealed class OptionsDeclarations
{
    private const string Directory = "Options";
    private const int AreaDepth = 3;
    private const string Extension = ".cs";

    private readonly ConcurrentDictionary<INamedTypeSymbol, ConcurrentBag<Location>> declarations =
        new(SymbolEqualityComparer.Default);

    internal IEnumerable<INamedTypeSymbol> Options => declarations.Keys.Where(OptionsTypes.IsConfiguration);

    internal bool Contains(INamedTypeSymbol type) => declarations.ContainsKey(type);

    internal void Collect(SyntaxNodeAnalysisContext context)
    {
        var declaration = (BaseTypeDeclarationSyntax)context.Node;
        var name = declaration.Identifier.ValueText;
        if ((name.EndsWith(OptionsTypes.Suffix, StringComparison.Ordinal) ||
            name.EndsWith(OptionsTypes.Suffix + OptionsTypes.ValidatorSuffix, StringComparison.Ordinal)) &&
            context.SemanticModel.GetDeclaredSymbol(declaration, context.CancellationToken) is { } type)
        {
            declarations.GetOrAdd(type, _ => []).Add(declaration.Identifier.GetLocation());
        }
    }

    internal Location First(INamedTypeSymbol type) =>
        declarations[type].OrderBy(PathOf, StringComparer.Ordinal).First();

    internal string? MatchingFile(INamedTypeSymbol type)
    {
        var expected = "/" + type.Name + Extension;
        var matches = declarations[type].Select(location => PathOf(location))
            .Where(path => path.EndsWith(expected, StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal).ToArray();

        return matches.Length == 1 ? matches[0] : null;
    }

    internal static bool IsDedicated(string? file, INamedTypeSymbol options) =>
        file is not null && file.EndsWith($"/{Directory}/{OptionsTypes.DirectoryName(options)}/{options.Name}{Extension}",
            StringComparison.Ordinal);

    internal IEnumerable<INamedTypeSymbol> Validators(INamedTypeSymbol options, bool fromApplication) =>
        declarations.Keys.Where(type =>
            type.ContainingType is null &&
            type.MetadataName == options.Name + OptionsTypes.ValidatorSuffix &&
            (fromApplication
                ? ApplicationArea(type, options) is not null
                : SymbolEqualityComparer.Default.Equals(type.ContainingNamespace, options.ContainingNamespace)));

    internal bool HasExpectedLocation(INamedTypeSymbol validator, INamedTypeSymbol options, string? projectPath,
        bool fromApplication)
    {
        if (MatchingFile(validator) is not { } file)
        {
            return false;
        }

        if (!fromApplication)
        {
            return MatchingFile(options) is not { } source ||
                string.Equals(Folder(file), Folder(source), StringComparison.OrdinalIgnoreCase);
        }

        var expected = $"/{ApplicationArea(validator, options)}/{Directory}/{OptionsTypes.DirectoryName(options)}";
        return declarations[validator].Select(location => PathOf(location)).Select(Folder).All(folder =>
            projectPath is null
                ? folder.EndsWith(expected, StringComparison.OrdinalIgnoreCase)
                : string.Equals(folder, projectPath + expected, StringComparison.OrdinalIgnoreCase));
    }

    private static string? ApplicationArea(INamedTypeSymbol validator, INamedTypeSymbol options)
    {
        var prefix = validator.ContainingAssembly.Name + ".";
        var ns = validator.ContainingNamespace.ToDisplayString();
        if (!ns.StartsWith(prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var segments = ns.Substring(prefix.Length).Split('.');
        return segments.Length == AreaDepth && segments[1] == Directory && segments[2] == OptionsTypes.DirectoryName(options)
            ? segments[0] : null;
    }

    private static string PathOf(Location location) => location.SourceTree!.FilePath.Replace('\\', '/');

    private static string Folder(string file) => file.Substring(0, file.LastIndexOf('/'));
}
