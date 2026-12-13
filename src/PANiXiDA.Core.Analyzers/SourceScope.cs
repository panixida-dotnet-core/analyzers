using System.Collections.Concurrent;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace PANiXiDA.Core.Analyzers;

internal enum SourceScope
{
    Excluded,
    Production,
    TestOrTool
}

internal sealed class AuthorSources
{
    private static readonly HashSet<string> Excluded = new(StringComparer.OrdinalIgnoreCase)
    {
        "bin", "obj", "Generated", "Migrations"
    };

    private readonly ConcurrentDictionary<SyntaxTree, SourceScope> scopes = new();
    private readonly string? root;
    private readonly bool excludedProject;

    internal AuthorSources(AnalyzerConfigOptions options)
    {
        if (options.TryGetValue("build_property.SolutionDir", out var solution) &&
            !string.IsNullOrWhiteSpace(solution) && !solution.Contains("*Undefined*"))
        {
            root = DirectoryPrefix(solution);
        }
        else if (options.TryGetValue("build_property.DirectoryBuildPropsPath", out var props) &&
                 props.Replace('\\', '/').LastIndexOf('/') is > 0 and var separator)
        {
            root = DirectoryPrefix(props.Substring(0, separator));
        }

        excludedProject = options.TryGetValue("build_property.ProjectDir", out var project) &&
            GetScope(project) == SourceScope.Excluded;
    }

    internal SourceScope For(SyntaxTree tree) =>
        excludedProject ? SourceScope.Excluded : scopes.GetOrAdd(tree, file => GetScope(file.FilePath));

    private SourceScope GetScope(string path)
    {
        var normalized = path.Replace('\\', '/');
        if (root is not null)
        {
            if (!normalized.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                return SourceScope.Excluded;
            }

            normalized = normalized.Substring(root.Length);
        }

        var parts = normalized.Split('/');
        if (parts.Any(Excluded.Contains))
        {
            return SourceScope.Excluded;
        }

        // Standalone compilations may not have a solution or MSBuild properties.
        return root is null
            ? parts.Select(Classify).LastOrDefault(scope => scope != SourceScope.Excluded)
            : Classify(parts[0]);
    }

    private static SourceScope Classify(string name) => name.ToUpperInvariant() switch
    {
        "SRC" => SourceScope.Production,
        "TESTS" or "TOOLS" => SourceScope.TestOrTool,
        _ => SourceScope.Excluded
    };

    private static string DirectoryPrefix(string path) => path.Replace('\\', '/').TrimEnd('/') + "/";
}
