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
    private const string BlockingAsyncCallTitle = "Avoid blocking on asynchronous operations";
    private const string BlockingAsyncCallMessage = "Avoid blocking with '{0}'. Await the operation and preserve its cancellation and timeout behavior";
    private const string AsyncVoidTitle = "Avoid async void callables";
    private const string AsyncVoidMessage = "Use a task-returning method or delegate so callers can await completion and observe exceptions";
    private const string SuppressedNullTitle = "Avoid null-forgiving expressions with null inputs";
    private const string SuppressedNullMessage = "Remove the suppression or replace the null or potentially null default used as input, including through casts";

    private const string OptionsValidatorTitle = "Register the configuration options validator in the expected layer";
    private const string OptionsStartupTitle = "Register configuration options and validate on startup";
    private const string OptionsDirectoryTitle = "Use a dedicated configuration options directory";
    private const string OptionsRequirement = "For '{0}' in '{1}', {2}";
    private const string OptionsDirectoryMessage = "Declare '{0}' in exactly one matching source file at 'Options/{1}/{0}.cs'";

    private const string TestDisplayNameTitle = "Declare an xUnit display name";
    private const string TestDisplayNameMessage = "Set DisplayName to a non-blank string literal on this xUnit test attribute";
    private const string TestDescriptionTitle = "Describe the test condition";
    private const string TestDescriptionMessage = "Use a display name in the form '<subject> should <behavior>{0}' with the condition from the method name";
    private const string TestMethodNameTitle = "Name the xUnit test by behavior and condition";
    private const string TestMethodNameMessage = "Name this method using the pattern 'MethodName_Should_DoSomething_When_Condition'";
    private const string TestBodyTitle = "Separate the final assertion section";
    private const string TestBodyMessage = "Use a block body and separate the final assertion section from the preceding statements with a blank line";

    private const string TokenParameterOrderTitle = "Declare CancellationToken parameters last";
    private const string TokenParameterOrderMessage = "Declare CancellationToken parameter '{0}' last in the signature";
    private const string TokenArgumentOrderTitle = "Write CancellationToken arguments last";
    private const string TokenArgumentOrderMessage = "Write the argument for CancellationToken parameter '{0}' last in the call";
    private const string MemberOrderTitle = "Order type members consistently";
    private const string MemberOrderMessage = "Place {0} before {1} on line {2} according to {3} order";

    private static readonly string[] CompilationTags = [WellKnownDiagnosticTags.CompilationEnd];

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

    internal static readonly DiagnosticDescriptor BlockingAsyncCall = Rule(
        CoreDiagnosticIds.BlockingAsyncCall, BlockingAsyncCallTitle, BlockingAsyncCallMessage);

    internal static readonly DiagnosticDescriptor AsyncVoid = Rule(
        CoreDiagnosticIds.AsyncVoid, AsyncVoidTitle, AsyncVoidMessage);

    internal static readonly DiagnosticDescriptor SuppressedNull = Rule(
        CoreDiagnosticIds.SuppressedNull, SuppressedNullTitle, SuppressedNullMessage);

    internal static readonly DiagnosticDescriptor OptionsValidator = CompilationRule(
        CoreDiagnosticIds.OptionsValidator, OptionsValidatorTitle, OptionsRequirement);

    internal static readonly DiagnosticDescriptor OptionsStartup = CompilationRule(
        CoreDiagnosticIds.OptionsStartup, OptionsStartupTitle, OptionsRequirement);

    internal static readonly DiagnosticDescriptor OptionsDirectory = CompilationRule(
        CoreDiagnosticIds.OptionsDirectory, OptionsDirectoryTitle, OptionsDirectoryMessage);

    internal static readonly DiagnosticDescriptor TestDisplayName = Rule(
        CoreDiagnosticIds.TestDisplayName, TestDisplayNameTitle, TestDisplayNameMessage);

    internal static readonly DiagnosticDescriptor TestDescription = Rule(
        CoreDiagnosticIds.TestDescription, TestDescriptionTitle, TestDescriptionMessage);

    internal static readonly DiagnosticDescriptor TestMethodName = Rule(
        CoreDiagnosticIds.TestMethodName, TestMethodNameTitle, TestMethodNameMessage);

    internal static readonly DiagnosticDescriptor TestBody = Rule(
        CoreDiagnosticIds.TestBody, TestBodyTitle, TestBodyMessage);

    internal static readonly DiagnosticDescriptor TokenParameterOrder = Rule(
        CoreDiagnosticIds.TokenParameterOrder, TokenParameterOrderTitle, TokenParameterOrderMessage);

    internal static readonly DiagnosticDescriptor TokenArgumentOrder = Rule(
        CoreDiagnosticIds.TokenArgumentOrder, TokenArgumentOrderTitle, TokenArgumentOrderMessage);

    internal static readonly DiagnosticDescriptor MemberOrder = Rule(
        CoreDiagnosticIds.MemberOrder, MemberOrderTitle, MemberOrderMessage);

    internal static ImmutableArray<DiagnosticDescriptor> All { get; } =
        [NameArgument, UseUtc, AvoidSentinel, UseToken, ForwardToken, RequireToken, BlockingAsyncCall, AsyncVoid,
            OptionsValidator, OptionsStartup, OptionsDirectory];

    private static DiagnosticDescriptor CompilationRule(string id, string title, string message) =>
        new(id, title, message, Category, DiagnosticSeverity.Error, isEnabledByDefault: true,
            customTags: CompilationTags);

    private static DiagnosticDescriptor Rule(string id, string title, string message) =>
        new(id, title, message, Category, DiagnosticSeverity.Error, isEnabledByDefault: true);
}
