# PANiXiDA.Core.Analyzers

`PANiXiDA.Core.Analyzers` is a development-only NuGet package that checks shared C# conventions during compilation and in Roslyn-based editors.

The package provides diagnostics and code fixes for argument naming, UTC time access, and cancellation. It ships the analyzer, code fix provider, and shared assembly in `analyzers/dotnet/cs`. It adds no MSBuild imports, runtime libraries, or Roslyn dependencies to the application.

## Status

[![CI](https://github.com/panixida-dotnet-core/analyzers/actions/workflows/ci.yml/badge.svg)](https://github.com/panixida-dotnet-core/analyzers/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/v/PANiXiDA.Core.Analyzers.svg)](https://www.nuget.org/packages/PANiXiDA.Core.Analyzers)
[![NuGet downloads](https://img.shields.io/nuget/dt/PANiXiDA.Core.Analyzers.svg)](https://www.nuget.org/packages/PANiXiDA.Core.Analyzers)
[![Target Framework](https://img.shields.io/badge/target-netstandard2.0-512BD4)](https://dotnet.microsoft.com/)
[![License](https://img.shields.io/badge/license-Apache--2.0-blue.svg)](LICENSE)

## Features

- Detect ambiguous positional arguments in method calls and object creation.
- Check current time access and preserve the result type when replacing direct UTC reads.
- Detect cancellation token placeholders, unused parameters, and missing arguments.
- Apply safe fixes in a document, project, or solution using **Fix All**.
- Verify conventions in CI with `dotnet format` and `dotnet build`.

## Requirements

- .NET 10 SDK for the command-line workflow.
- A host with Roslyn 5.0 or later. All three package assemblies target .NET Standard 2.0.
- A C# project under `src/`, `tests/`, or `tools/`. The examples below use a .NET 10 project under `src/`.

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

All six diagnostics are enabled as errors in the `PAnalyzers` category. To make this policy explicit in a shared `.editorconfig`, use the following setting.

```ini
[*.cs]
dotnet_analyzer_diagnostic.category-PAnalyzers.severity = error
```

**Production** covers authored C# in `src/`. **All** also covers `tests/` and `tools/`. The analyzer skips Roslyn-generated code and directories named `bin`, `obj`, `Generated`, or `Migrations`.

| ID | Scope | Requirement | Automatic fix |
| --- | --- | --- | --- |
| PANALYZERS001 | Production | Name `null`, `default`, `default(T)`, `true`, and `false`. Name every argument in calls with three or more arguments. | Insert the parameter name, escaping C# keywords. |
| PANALYZERS002 | Production | Read current UTC time through `TimeProvider.GetUtcNow()`. Explicit constructors may also read `DateTime.UtcNow` or `DateTimeOffset.UtcNow` directly. | Use `TimeProvider.System.GetUtcNow()` for direct UTC reads and append `.UtcDateTime` for a `DateTime` result. |
| PANALYZERS003 | All | Avoid `CancellationToken.None`, `default(CancellationToken)`, and target-typed token defaults, including optional parameter defaults. | Replace a direct token argument with the single available token. |
| PANALYZERS004 | All | Use each declared `CancellationToken` parameter in the implementation. | Review the signature and implementation manually. |
| PANALYZERS005 | All | When a token is available, pass every token parameter of the selected method or constructor explicitly. | Supply the omitted token by name when the call has one token parameter. |
| PANALYZERS006 | Production | When a call omits a token and none is available, receive one from the caller and propagate it from the entry point. | Review the call chain and its contracts manually. |

## Basic Usage

### Apply code fixes

This example triggers four diagnostics. The constructor receives an unnamed boolean, the read uses a placeholder token, the write omits the available token, and the method reads the clock directly.

**Before**

```csharp
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

internal static class Import
{
    internal static async Task<DateTimeOffset> SaveAsync(
        Stream input, string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var reader = new StreamReader(input, true);
        string text = await reader.ReadToEndAsync(CancellationToken.None);
        await File.WriteAllTextAsync(path, text);
        return DateTimeOffset.UtcNow;
    }
}
```

Use the IDE's code actions or run the following commands from the project directory. The filter limits changes to the four rules with automatic fixes.

```bash
dotnet restore
dotnet format analyzers --diagnostics PANALYZERS001 PANALYZERS002 PANALYZERS003 PANALYZERS005 --severity warn --no-restore
```

**After**

```csharp
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

internal static class Import
{
    internal static async Task<DateTimeOffset> SaveAsync(
        Stream input, string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var reader = new StreamReader(input, detectEncodingFromByteOrderMarks: true);
        string text = await reader.ReadToEndAsync(token);
        await File.WriteAllTextAsync(path: path, contents: text, cancellationToken: token);
        return global::System.TimeProvider.System.GetUtcNow();
    }
}
```

Adding the cancellation token gives `WriteAllTextAsync` three arguments, so the fix names all three. The UTC replacement preserves the `DateTimeOffset` return type. When tests need to control the clock, inject a `TimeProvider` and call `GetUtcNow()` on that instance.

### Propagate cancellation through a call chain

`ReadAsync` receives a token but never uses it (`PANALYZERS004`). The intermediate method calls a cancellable operation without access to that token (`PANALYZERS006`).

**Before**

```csharp
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

internal static class Reader
{
    internal static ValueTask<int> ReadAsync(Stream input, Memory<byte> buffer, CancellationToken token)
        => ReadCoreAsync(input, buffer);

    private static ValueTask<int> ReadCoreAsync(Stream input, Memory<byte> buffer)
        => input.ReadAsync(buffer);
}
```

**After a manual signature change**

```csharp
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

internal static class Reader
{
    internal static ValueTask<int> ReadAsync(Stream input, Memory<byte> buffer, CancellationToken token)
        => ReadCoreAsync(input: input, buffer: buffer, token: token);

    private static ValueTask<int> ReadCoreAsync(Stream input, Memory<byte> buffer, CancellationToken token)
        => input.ReadAsync(buffer, cancellationToken: token);
}
```

Start at the operation that needs cancellation and update callers until you reach the entry point that owns the token. Review interface declarations and implementations together. For a fixed callback signature, use an appropriate captured token or one supplied by the owner when possible.

### Verify the result

After restoring packages, run both checks from the project or solution directory.

```bash
dotnet format --verify-no-changes --severity warn --no-restore
dotnet build --no-restore
```

To apply all available formatting and analyzer fixes, run `dotnet format --severity warn --no-restore`. Review the changes and rerun both checks. Diagnostics that require a manual decision can still fail verification and the build.

## Rule Details

### Argument naming

`PANALYZERS001` covers method calls, explicit and target-typed object creation, primary constructor base calls, and `this(...)` or `base(...)` initializers. Parentheses, casts, and null-forgiving operators do not hide ambiguous literals.

Calls on `System.String`, methods with a `params` parameter, function-pointer invocations, and `nameof` are exempt. In C# 13 and earlier, the rule also skips calls inside expression trees, including LINQ queries translated to expression trees. Ordinary delegates remain subject to the rule. C# 14 supports argument names in expression trees when the arguments stay in parameter order.

### Current time

`PANALYZERS002` rejects `DateTime.Now`, `DateTime.Today`, `DateTimeOffset.Now`, and `TimeProvider.GetLocalNow()` even in constructors. The direct UTC exception in an explicit constructor does not extend to nested lambdas, anonymous methods, or local functions. Local calendar and time-zone requirements need an explicit decision by the caller.

### Cancellation and callbacks

`PANALYZERS003` checks both the expression type and its converted type. This includes a token default assigned to `object` and a `default` literal passed to a token parameter.

`PANALYZERS004` covers methods, explicit constructors, local functions, lambdas, and anonymous methods. A reference must bind to the parameter. A nested function can capture it. Overrides, interface implementations, and declarations without a body are exempt from this check. Calls in their bodies still participate in the forwarding checks.

`PANALYZERS005` and `PANALYZERS006` inspect the overload selected by the compiler at each method call, object creation, and `this(...)` or `base(...)` initializer. For example, `Task.Delay(100)` selects an overload without a token parameter, so it triggers neither rule.

Parameters, locals, fields, and properties of type `CancellationToken` visible to Roslyn count as available. An extension method receiver supplies its parameter. An explicit placeholder token is handled by `PANALYZERS003`.

### Code fix limits

- **Fix All** checks overload resolution after combining edits to a call. If a call becomes ambiguous or selects another overload, the provider drops those edits and rechecks the remaining calls, including nested calls.
- Dynamic or unresolved calls may lack a parameter name for a fix. The provider skips edits that would change an inferred member name.
- Token fixes require exactly one visible token. It must be a definitely assigned local or parameter of the enclosing method or function. The provider never chooses between tokens, introduces a capture, reads a property, or supplies a placeholder.
- Forward tokens manually in constructor initializers and object creation without an argument list. Optional defaults, local time conversions, and signature changes also require manual review.

## Configuration

The package requires no runtime configuration. A rule-specific setting in `.editorconfig` takes precedence over the category setting. For example, to report argument naming as a warning while keeping the other rules as errors, use the following configuration.

```ini
[*.cs]
dotnet_analyzer_diagnostic.category-PAnalyzers.severity = error
dotnet_diagnostic.PANALYZERS001.severity = warning
```

### Source directories

Both the project and the source file must be under an eligible root. The analyzer uses `SolutionDir` or the directory containing `DirectoryBuildPropsPath` when the host exposes those properties. Otherwise, it uses the SDK's `ProjectDir` to find the nearest enclosing `src`, `tests`, or `tools` directory.

Directory matching is case-insensitive. A nested folder inside a project does not change its scope. Standalone compilations without project information use the file path.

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
