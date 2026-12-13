using System.Collections.Immutable;

using Microsoft.CodeAnalysis;

using PANiXiDA.Core.Analyzers.Shared.Diagnostics;

namespace PANiXiDA.Core.Analyzers.Conventions;

internal static class CoreRules
{
    private const string Category = "PAnalyzers";
    private const string NameArgumentTitle = "Name ambiguous arguments";
    private const string NameArgumentMessage = "Name this argument when passing a literal null, default, boolean or three or more arguments";
    private const string UseUtcTitle = "Use a UTC time provider";
    private const string UseUtcMessage = "Use TimeProvider.GetUtcNow() instead of '{0}'. Direct UtcNow is only allowed in explicit constructors";
    private const string AvoidSentinelTitle = "Avoid cancellation token sentinels";
    private const string AvoidSentinelMessage = "Pass a real CancellationToken instead of '{0}' and require callers to supply it explicitly";
    private const string UseTokenTitle = "Use cancellation token parameters";
    private const string UseTokenMessage = "Use cancellation token '{0}' or remove the unused parameter";
    private const string ForwardTokenTitle = "Forward available cancellation tokens";
    private const string ForwardTokenMessage = "Pass an available CancellationToken explicitly to '{0}' for parameter(s) {1}";
    private const string RequireTokenTitle = "Propagate cancellation from the entry point";
    private const string RequireTokenMessage = "Pass a CancellationToken from the caller or framework entry point to '{0}' for parameter(s) {1}";

    internal static readonly DiagnosticDescriptor NameArgument = Rule(
        CoreDiagnosticIds.NamedArgument, NameArgumentTitle, NameArgumentMessage);

    internal static readonly DiagnosticDescriptor UseUtc = Rule(
        CoreDiagnosticIds.CurrentTime, UseUtcTitle, UseUtcMessage);

    internal static readonly DiagnosticDescriptor AvoidSentinel = Rule(
        CoreDiagnosticIds.Sentinel, AvoidSentinelTitle, AvoidSentinelMessage);

    internal static readonly DiagnosticDescriptor UseToken = Rule(
        CoreDiagnosticIds.Unused, UseTokenTitle, UseTokenMessage);

    internal static readonly DiagnosticDescriptor ForwardToken = Rule(
        CoreDiagnosticIds.Forward, ForwardTokenTitle, ForwardTokenMessage);

    internal static readonly DiagnosticDescriptor RequireToken = Rule(
        CoreDiagnosticIds.Missing, RequireTokenTitle, RequireTokenMessage);

    internal static ImmutableArray<DiagnosticDescriptor> All { get; } =
        [NameArgument, UseUtc, AvoidSentinel, UseToken, ForwardToken, RequireToken];

    private static DiagnosticDescriptor Rule(string id, string title, string message) =>
        new(id, title, message, Category, DiagnosticSeverity.Error, isEnabledByDefault: true);
}
