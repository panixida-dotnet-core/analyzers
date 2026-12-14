using System.Collections.Concurrent;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace PANiXiDA.Core.Analyzers.Sources;

internal sealed class AuthorSources
{
    private const string ProjectDirectory = "build_property.ProjectDir";
    private const string SolutionDirectory = "build_property.SolutionDir";
    private const string BuildPropsPath = "build_property.DirectoryBuildPropsPath";
    private const string UndefinedDirectory = "*Undefined*";
    private const string Production = "src";
    private const string Tests = "tests";
    private const string Tools = "tools";
    private const string Binaries = "bin";
    private const string IntermediateFiles = "obj";
    private const string GeneratedCode = "Generated";
    private const string Migrations = "Migrations";
    private const char Separator = '/';

    private static readonly HashSet<string> Excluded = new(StringComparer.OrdinalIgnoreCase)
    {
        Binaries, IntermediateFiles, GeneratedCode, Migrations
    };

    private readonly ConcurrentDictionary<SyntaxTree, SourceScope> scopes = new();
    private readonly string? root;
    private readonly bool excludedProject;

    internal AuthorSources(AnalyzerConfigOptions options)
    {
        root = ConfiguredRoot(options);
        if (options.TryGetValue(ProjectDirectory, out var project))
        {
            ProjectPath = Normalize(project).TrimEnd(Separator);
            root ??= ProjectRoot(Normalize(project));
            excludedProject = GetScope(project) == SourceScope.Excluded;
        }
    }

    internal string? ProjectPath { get; }

    internal bool IsProductionProject => ProjectPath is not null && GetScope(ProjectPath) == SourceScope.Production;

    internal SourceScope For(SyntaxTree tree) =>
        excludedProject ? SourceScope.Excluded : scopes.GetOrAdd(tree, file => GetScope(file.FilePath));

    internal bool IsProductionDocument(string path) =>
        (ProjectPath is null || IsProductionProject) &&
        Path.IsPathRooted(path) && GetScope(Path.GetFullPath(path)) == SourceScope.Production;

    internal bool IsAuthorDocument(SyntaxTree tree)
    {
        if (!Path.IsPathRooted(tree.FilePath) || ProjectPath is not null && !IsWithinAuthorRoots(ProjectPath))
        {
            return false;
        }

        var path = Normalize(Path.GetFullPath(tree.FilePath));
        return IsWithinAuthorRoots(path) && !path.Split(Separator).Any(Excluded.Contains);
    }

    private bool IsWithinAuthorRoots(string path) =>
        root is null
            ? path.Split(Separator).Any(part => Classify(part) != SourceScope.Excluded)
            : path.StartsWith(root, StringComparison.OrdinalIgnoreCase) &&
                Classify(path.Substring(root.Length).Split(Separator)[0]) != SourceScope.Excluded;

    internal bool IsTestDocument(string path) =>
        (ProjectPath is null || IsTestPath(ProjectPath)) &&
        Path.IsPathRooted(path) && IsTestPath(Normalize(Path.GetFullPath(path)));

    private bool IsTestPath(string path)
    {
        if (root is not null && !path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var parts = path.Substring(root?.Length ?? 0).Split(Separator);
        var sourceRoot = root is null
            ? parts.FirstOrDefault(part => Classify(part) != SourceScope.Excluded)
            : parts[0];
        return string.Equals(sourceRoot, Tests, StringComparison.OrdinalIgnoreCase) &&
            !parts.Any(part => part.Equals(Binaries, StringComparison.OrdinalIgnoreCase) ||
                part.Equals(IntermediateFiles, StringComparison.OrdinalIgnoreCase));
    }

    private static string? ConfiguredRoot(AnalyzerConfigOptions options)
    {
        if (options.TryGetValue(SolutionDirectory, out var solution) &&
            !string.IsNullOrWhiteSpace(solution) && !solution.Contains(UndefinedDirectory))
        {
            return Normalize(solution).TrimEnd(Separator) + Separator;
        }

        if (options.TryGetValue(BuildPropsPath, out var props) && Normalize(props).LastIndexOf(Separator) is > 0 and var separator)
        {
            return Normalize(props).Substring(0, separator + 1);
        }

        return null;
    }

    private static string? ProjectRoot(string project)
    {
        var parts = project.Split(Separator);
        var index = Array.FindLastIndex(parts, part => Classify(part) != SourceScope.Excluded);
        return index switch
        {
            -1 => null,
            0 => string.Empty,
            _ => string.Join(Separator.ToString(), parts, 0, index) + Separator
        };
    }

    private SourceScope GetScope(string path)
    {
        var normalized = Normalize(path);
        if (root is not null)
        {
            if (!normalized.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                return SourceScope.Excluded;
            }

            normalized = normalized.Substring(root.Length);
        }

        var parts = normalized.Split(Separator);
        if (parts.Any(Excluded.Contains))
        {
            return SourceScope.Excluded;
        }

        return root is null
            ? parts.Select(Classify).LastOrDefault(scope => scope != SourceScope.Excluded)
            : Classify(parts[0]);
    }

    private static SourceScope Classify(string name) => name.ToLowerInvariant() switch
    {
        Production => SourceScope.Production,
        Tests or Tools => SourceScope.TestOrTool,
        _ => SourceScope.Excluded
    };

    private static string Normalize(string path) => path.Replace('\\', Separator);
}
