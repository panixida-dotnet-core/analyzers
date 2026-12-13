# PANiXiDA.Core.Analyzers

[![CI](https://github.com/panixida-dotnet-core/analyzers/actions/workflows/ci.yml/badge.svg)](https://github.com/panixida-dotnet-core/analyzers/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/v/PANiXiDA.Core.Analyzers.svg)](https://www.nuget.org/packages/PANiXiDA.Core.Analyzers)
[![NuGet downloads](https://img.shields.io/nuget/dt/PANiXiDA.Core.Analyzers.svg)](https://www.nuget.org/packages/PANiXiDA.Core.Analyzers)
[![Target Framework](https://img.shields.io/badge/target-netstandard2.0-512BD4)](https://dotnet.microsoft.com/)
[![License](https://img.shields.io/github/license/panixida-dotnet-core/analyzers.svg)](LICENSE)

`PANiXiDA.Core.Analyzers` checks shared C# conventions at build time and provides code fixes in Roslyn hosts. All three assemblies target .NET Standard 2.0 and require Roslyn 5.0 or later. Use the .NET 10 SDK for the command-line workflow.

## Installation

```bash
dotnet add package PANiXiDA.Core.Analyzers
```

With Central Package Management, pin the published version in `Directory.Packages.props` and reference the package from the projects to check. To cover the whole solution, add this item to the root `Directory.Build.targets`.

```xml
<ItemGroup>
    <PackageReference Include="PANiXiDA.Core.Analyzers" PrivateAssets="all" />
</ItemGroup>
```

The package places the analyzer, code fixes and their shared DLL together in `analyzers/dotnet/cs`. It adds no MSBuild imports, runtime libraries or Roslyn package dependencies to the application.

## Diagnostics

All six diagnostics belong to the `PAnalyzers` category and are enabled as errors. **Production** covers authored C# under `src/`. **All** also covers `tests/` and `tools/`. Projects and files must be under an eligible root. The analyzer uses the SDK-provided `ProjectDir` to locate the nearest enclosing source root, matching names case-insensitively. A nested folder inside a project does not change its scope. If the host already exposes `SolutionDir` or `DirectoryBuildPropsPath`, that repository root takes precedence. Standalone compilations without project information use the file path. Roslyn-generated code and directories named `bin`, `obj`, `Generated` or `Migrations` are excluded.

| ID | Scope | Requirement | Automatic fix |
| --- | --- | --- | --- |
| PANALYZERS001 | Production | Name `null`, `default`, `default(T)`, `true` and `false`. Name every argument when passing three or more. | Insert the bound parameter name, escaping keywords. |
| PANALYZERS002 | Production | Read current time through `TimeProvider.GetUtcNow()`. Explicit constructors may also read `DateTime.UtcNow` or `DateTimeOffset.UtcNow`. | Replace direct UTC reads with `TimeProvider.System.GetUtcNow()`, adding `.UtcDateTime` for a `DateTime` result. |
| PANALYZERS003 | All | Avoid `CancellationToken.None`, `default(CancellationToken)` and target-typed token defaults, including optional parameter defaults. | Replace a direct token argument with a single available token. |
| PANALYZERS004 | All | Use each declared `CancellationToken` parameter in an implemented callable. | Review the signature and implementation manually. |
| PANALYZERS005 | All | When a token is in scope, explicitly pass every token parameter of the selected method or constructor. | Supply the sole omitted token by name when the binding stays the same. |
| PANALYZERS006 | Production | If a token is omitted and none is in scope, receive it from the caller and propagate it from the entry point. | Review the call chain and its contracts manually. |

### Arguments and time

PANALYZERS001 includes explicit and target-typed object creation, primary constructor base calls and `this(...)` or `base(...)` initializers. Casts, parentheses and null-forgiving operators do not hide ambiguous literals. Calls on `System.String`, methods with a `params` parameter, function-pointer invocations and `nameof` are exempt.

In C# 13 and earlier, expression trees cannot contain named arguments. PANALYZERS001 skips calls inside these trees, including query expressions translated to expression trees. Ordinary delegates remain subject to the rule. C# 14 and later support argument names in expression trees when the arguments stay in parameter order.

Fix All rechecks overload resolution after combining argument names. A dynamic or unresolved call may lack a parameter name for a fix.

PANALYZERS002 rejects `DateTime.Now`, `DateTime.Today`, `DateTimeOffset.Now` and `TimeProvider.GetLocalNow()` even in constructors. A lambda, anonymous method or local function inside a constructor has its own time-access rules. Decide explicitly how local calendar and time-zone requirements translate to UTC. Prefer an injected provider when the clock should be controllable in tests.

### Cancellation and callbacks

PANALYZERS004 covers methods, explicit constructors, local functions, lambdas and anonymous methods. A reference must bind to the parameter, including uses captured in nested functions. Overrides, implicit and explicit interface implementations and declarations without a body are exempt from the unused-parameter check. The calls inside them still participate in PANALYZERS005 and PANALYZERS006.

PANALYZERS005 and PANALYZERS006 cover method invocations, explicit and target-typed object creation and constructor initializers written with `this(...)` or `base(...)`. The compiler-selected overload determines which arguments are required. For example, `Task.Delay(100)` selects a tokenless overload. An alternative overload accepting a token does not trigger these rules. Parameters, locals, fields and properties of type `CancellationToken` in Roslyn's symbol lookup count as available. An extension method receiver already supplies its parameter. A supplied sentinel is handled by PANALYZERS003 independently.

For a missing token, update the operation's caller first, then its callers until reaching an entry point that owns a real cancellation source. Check interface declarations and implementations together. For a fixed callback signature, pass an appropriate captured or owner-provided token where possible. The analyzer checks each bound invocation independently. A required parameter also makes any missing arguments at upstream calls a compiler error.

```csharp
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

internal sealed class Reader(TimeProvider clock)
{
    internal DateTimeOffset Timestamp() => clock.GetUtcNow();

    internal ValueTask<int> ReadAsync(Stream input, Memory<byte> buffer, CancellationToken token)
        => input.ReadAsync(buffer, cancellationToken: token);

    internal StreamReader Open(Stream input)
        => new(input, detectEncodingFromByteOrderMarks: true);
}
```

## Code fixes and verification

Use **Fix All** in a document, project or solution. The provider checks overload resolution after combining edits to each call. For example, replacing a target-typed `default` with a token can make a generic overload applicable. If the selected overload changes or cannot be resolved, the provider skips that call and rechecks the remaining edits until all selected overloads are stable.

The provider preserves nested edits. It skips unsafe changes, including local time conversions, inferred member names that would change, optional defaults and contract edits. Token fixes require exactly one visible token, a definitely assigned parameter or local of the same callable. Constructor initializers and object creation without an argument list require manual forwarding. The provider does not choose among tokens, introduce captures, read properties or synthesize a fallback token. Review and resolve remaining diagnostics manually.

```bash
dotnet restore
dotnet build --no-restore
dotnet format --verify-no-changes --severity warn --no-restore
```

For a consumer with violations, run `dotnet format --severity warn --no-restore` to apply supported fixes. Run verification and build again. Verification reports errors even when there is no code fix.

## Development

```bash
dotnet restore
dotnet format
dotnet build --configuration Release
dotnet test --configuration Release
dotnet pack --configuration Release --no-restore --output ./out
```

The analyzer and code fixes reference the Shared project. Each project has a matching unit test project with the same folder structure. Tests compile example documents, check diagnostics and apply Roslyn code actions in a workspace. Nerdbank.GitVersioning tracks package inputs in `version.json`. CI runs formatting, tests and the SonarQube quality gate before publishing from `main`.

## License

[Apache-2.0](LICENSE)
