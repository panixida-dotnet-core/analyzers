# PANALYZERS006 — Propagate cancellation from the entry point

An operation that supports cancellation must receive a token that can be traced to a caller or a framework entry point. A fresh token can make a call look cancellable while leaving it running after the caller disconnects.

This rule is an error in the `PAnalyzers` category. It applies to authored C# under `src/`. Generated code, `bin/`, `obj/`, `Generated/`, and `Migrations/` are excluded. The analyzer checks the overload selected by Roslyn, including object creation, constructor initializers and both forms of extension method calls.

## Forwarding

```csharp
static Task WaitAsync(CancellationToken incoming)
{
    var copy = incoming;
    return Task.Delay(100, copy);
}
```

`incoming.SomeExtensionAsync()` and `Extensions.SomeExtensionAsync(incoming)` pass the same receiver. Both are valid. Replacing `incoming` with `new CancellationTokenSource().Token` or a helper returning an independent token breaks the chain in either form.

A missing argument with an available token is handled by PANALYZERS005. A missing argument without an available token is handled by PANALYZERS006. Direct `CancellationToken.None` and `default` sentinel arguments remain the responsibility of PANALYZERS003.

## Recognized sources

- A token parameter, including a worker's `stoppingToken`, a callback parameter, or a captured outer parameter. A caller-supplied `CancellationTokenSource` also carries cancellation through its `Token` property.
- The framework contracts `HttpContext.RequestAborted`, `HubCallerContext.ConnectionAborted`, and `OpenIddictServerEvents.BaseContext.CancellationToken`, including overrides.
- A local alias or a nonvirtual source helper whose return paths preserve an accepted source. Helper arguments are matched to their parameters in the current compilation.
- A token from `CancellationTokenSource.CreateLinkedTokenSource` when at least one input carries caller cancellation. Other inputs may represent independent timeouts.

```csharp
static async Task WaitWithTimeoutAsync(CancellationToken incoming)
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
    using var linked = CancellationTokenSource.CreateLinkedTokenSource(incoming, timeout.Token);
    await Task.Delay(100, linked.Token);
}
```

Every supplied token parameter is checked independently. Different incoming tokens are allowed. The analyzer cannot decide which request or lifetime the application intended. For conditionals, assignments and null-coalescing fallbacks, all paths reaching the use must preserve cancellation.

## Limits and remediation

The check is local to the compilation. It trusts parameter and framework boundaries. It cannot prove what a remote caller, mutable property, or framework implementation does at runtime. Calls without a token parameter do not become cancellable merely because another overload accepts a token.

Unknown origins produce a diagnostic. Examples include arbitrary fields or properties, virtual dispatch, helpers available only as metadata, recursion, and expressions exceeding the analysis budget. Writes through references, captured variables and exception handlers are checked conservatively. A valid but unprovable path may need a simpler, explicit handoff.

Pass the original parameter, link it with a timeout, or add a token parameter and update callers up to the entry point. Review interface, callback and lifetime constraints before changing a signature. There is no automatic fix for this rule.
