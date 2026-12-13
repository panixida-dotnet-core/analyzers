# PANiXiDA.Core.Analyzers

`PANiXiDA.Core.Analyzers` is a development-only NuGet package that checks shared C# conventions during compilation and in Roslyn-based editors.

The package includes a Roslyn analyzer, a code fix provider, and their shared assembly. It adds no runtime dependencies to the application.

## Status

[![CI](https://github.com/panixida-dotnet-core/analyzers/actions/workflows/ci.yml/badge.svg)](https://github.com/panixida-dotnet-core/analyzers/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/v/PANiXiDA.Core.Analyzers.svg)](https://www.nuget.org/packages/PANiXiDA.Core.Analyzers)
[![NuGet downloads](https://img.shields.io/nuget/dt/PANiXiDA.Core.Analyzers.svg)](https://www.nuget.org/packages/PANiXiDA.Core.Analyzers)
[![Target Framework](https://img.shields.io/badge/target-netstandard2.0-512BD4)](https://dotnet.microsoft.com/)
[![License](https://img.shields.io/badge/license-Apache--2.0-blue.svg)](LICENSE)

## Features

- Check shared C# conventions in the IDE and during builds.
- Configure diagnostic severity in `.editorconfig`.
- Apply code fixes individually or use **Fix All** across a document, project, or solution.
- Verify changes in CI with `dotnet format` and `dotnet build`.

## Requirements

- .NET 10 SDK for the command-line workflow.
- A host with Roslyn 5.0 or later. All three package assemblies target .NET Standard 2.0.
- A C# project under `src/`, `tests/`, or `tools/`.

## Installation

Reference the package in each project you want to check. Keep the analyzer assets enabled. `PrivateAssets="all"` keeps the dependency local to the consuming project.

```xml
<ItemGroup>
  <PackageReference Include="PANiXiDA.Core.Analyzers" Version="1.0.*" PrivateAssets="all" />
</ItemGroup>
```

You can also install the package from the project directory with the .NET CLI.

```bash
dotnet add package PANiXiDA.Core.Analyzers
```

With Central Package Management, pin the package version in `Directory.Packages.props`. To check all projects in the repository, add the following reference once in the root `Directory.Build.targets` instead of repeating it in each project.

```xml
<ItemGroup>
  <PackageReference Include="PANiXiDA.Core.Analyzers" PrivateAssets="all" />
</ItemGroup>
```

## Analyzer conventions

The package enables diagnostics automatically for C# files under `src/`. Some checks also apply to `tests/` and `tools/`. The analyzer skips generated code and directories named `bin`, `obj`, `Generated`, or `Migrations`.

Diagnostics in the `PAnalyzers` category are errors by default. To make this policy explicit, add the following setting to the repository's `.editorconfig`.

```ini
[*.cs]
dotnet_analyzer_diagnostic.category-PAnalyzers.severity = error
```

See the lists of [released rules](src/PANiXiDA.Core.Analyzers/AnalyzerReleases.Shipped.md) and [new rules](src/PANiXiDA.Core.Analyzers/AnalyzerReleases.Unshipped.md) for diagnostic IDs, descriptions, and default severities.

## Basic Usage

Apply available fixes in the IDE or run the following commands from the solution root. The CLI applies fixes from all enabled analyzers at the selected severity or higher.

```bash
dotnet restore
dotnet format analyzers --severity warn --no-restore
```

Review the changes, then check formatting and build the solution.

```bash
dotnet format --verify-no-changes --severity warn --no-restore
dotnet build --no-restore
```

Some diagnostics require a manual decision. The code fix provider skips changes that could alter overload selection, method signatures, exception handling, or cancellation and timeout behavior.

## Configuration

The package requires no runtime configuration. Individual diagnostic settings in `.editorconfig` take precedence over the category setting.

### Source directories

Both the project and the source file must be under an eligible root. The analyzer uses `SolutionDir` or the directory containing `DirectoryBuildPropsPath` when the host exposes those properties. Otherwise, it uses the SDK's `ProjectDir` to find the nearest enclosing `src`, `tests`, or `tools` directory.

Directory matching is case-insensitive. A nested folder inside a project does not change its scope. Standalone compilations without project information use the file path.

### Project-wide options checks

These checks apply to concrete classes whose names end in `Options` and that declare their own `public const string SectionName`. Open generic classes and types nested inside them are excluded.

Place the declaration in `Options/<Name>/<Name>Options.cs`. Exactly one file with that name must declare the type. Other partial files may have different names. Make the options type and its containing types accessible from a separate file. The top-level `<Name>OptionsValidator` must implement the exact closed `IValidateOptions<TOptions>` and have its own matching file. Keep it in the same namespace and folder as the options except for the Application case below. Other validators may coexist.

Register the exact `IValidateOptions<TOptions>` and validator pair using the generic `AddSingleton`, `AddScoped` or `AddTransient` methods. Use the default `AddOptions<TOptions>()` overload and call `ValidateOnStart()` on every builder, including named registrations. Keep validation in the same fluent chain. The analyzer recognizes framework configuration and validation steps. It cannot prove what custom helpers, stored builders or runtime container changes do.

Options declared in `<Module>.Application` are validated and registered in `<Module>.Infrastructure`. Place all parts of their validator under `<Area>/Options/<Name>` in the corresponding namespace. All other options use their declaring assembly. Build both projects with a direct reference from Infrastructure to Application. Application checks its own source paths. Infrastructure checks accessible Application types, including internal types exposed via `InternalsVisibleTo`. Metadata does not provide their original source paths. A solution-level check is still needed for missing projects, missing references and inaccessible options.

## Development

### Restore

```bash
dotnet restore
```

### Format

```bash
dotnet format
dotnet format --verify-no-changes --severity warn --no-restore
```

### Build

```bash
dotnet build --configuration Release
```

### Test

```bash
dotnet test --configuration Release
```

### Pack

```bash
dotnet pack --configuration Release --no-restore --output ./out
```

Nerdbank.GitVersioning tracks package inputs in `version.json`. The package includes all three assemblies, this README, and the package icon.

### Continuous integration

Every pull request and push to `main` runs formatting, tests, and SonarQube analysis. Publishing from `main` requires successful formatting, tests, and the SonarQube Quality Gate.

## Project Structure

```text
.
├── src/
│   ├── PANiXiDA.Core.Analyzers/
│   ├── PANiXiDA.Core.Analyzers.CodeFixes/
│   └── PANiXiDA.Core.Analyzers.Shared/
├── tests/
│   ├── PANiXiDA.Core.Analyzers.UnitTests/
│   ├── PANiXiDA.Core.Analyzers.CodeFixes.UnitTests/
│   └── PANiXiDA.Core.Analyzers.Shared.UnitTests/
├── PANiXiDA.Core.Analyzers.slnx
├── Directory.Build.props
├── Directory.Build.targets
├── Directory.Packages.props
├── global.json
├── version.json
├── icon.png
├── LICENSE
└── README.md
```

The analyzer and code fix provider both reference the Shared project. Each project has a matching unit test project with the same folder structure. The tests compile sample documents, check diagnostics, and apply code actions in a Roslyn workspace.

## License

This project is licensed under the Apache-2.0 license. See the [LICENSE](LICENSE) file for details.
