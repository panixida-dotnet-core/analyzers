using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using PANiXiDA.Core.Analyzers.Shared.Diagnostics;
using PANiXiDA.Core.Analyzers.CodeFixes.UnitTests.Workspace;

using static PANiXiDA.Core.Analyzers.CodeFixes.UnitTests.Workspace.ConventionWorkspace;

namespace PANiXiDA.Core.Analyzers.CodeFixes.UnitTests.Conventions.Cancellation;

public sealed class CancellationTokenEditsTests
{
    [Fact(DisplayName = "Forwarding a local token names the resulting three arguments and preserves the overload")]
    public async Task ThirdArgument()
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            interface IService { void Run(int left, int right, CancellationToken token = default); }
            class C
            {
                void M(IService service, CancellationTokenSource source)
                {
                    var ct = source.Token;
                    service.Run(1, 2);
                }
            }
            """);

        var solution = await FixAllAsync(document, CoreDiagnosticIds.Forward, FixAllScope.Document);

        (await TextAsync(solution, document)).ShouldContain("service.Run(left: 1, right: 2, token: ct)");
        (await AnalyzeAsync(solution.Projects.Single())).ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.Sentinel);
    }

    [Fact(DisplayName = "Extension receivers stay in place when the third explicit argument is added")]
    public async Task ExtensionReceiver()
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            static class Extensions
            {
                public static void Send(this string message, int left, int right, CancellationToken @event = default)
                    => @event.ThrowIfCancellationRequested();
            }
            class C
            {
                void M(CancellationToken @class) => "message".Send(1, 2);
            }
            """);

        var solution = await FixAllAsync(document, CoreDiagnosticIds.Forward, FixAllScope.Document);

        (await AnalyzeAsync(solution.Projects.Single())).ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.Sentinel);
        (await solution.GetDocument(document.Id)!.GetTextAsync(Token)).ToString()
            .ShouldContain("Send(left: 1, right: 2, @event: @class)");
    }

    [Fact(DisplayName = "Fix All forwards an unambiguous token in explicit and target-typed object creation")]
    public async Task ForwardToConstructors()
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            class Resource
            {
                public Resource(CancellationToken ct = default) => ct.ThrowIfCancellationRequested();
                void Run(CancellationToken token)
                {
                    _ = new Resource();
                    Resource item = new();
                    _ = item;
                }
            }
            """);

        var solution = await FixAllAsync(document, CoreDiagnosticIds.Forward, FixAllScope.Document);

        var updated = solution.GetDocument(document.Id)!;
        var text = (await updated.GetTextAsync(Token)).ToString();
        text.ShouldContain("new Resource(ct: token)");
        text.ShouldContain("new(ct: token)");
        (await AnalyzeAsync(updated.Project)).ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.Sentinel);
    }

    [Fact(DisplayName = "Only a single omitted token on a bound call can be forwarded")]
    public async Task ValidateForwardingTarget()
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            interface I { void Run(CancellationToken primary, CancellationToken secondary = default); }
            class C
            {
                void Run(I service, CancellationToken ct)
                {
                    service.Run(ct);
                    _ = nameof(service);
                    _ = Task.Delay(1, ct);
                }
            }
            """);
        var descriptor = (await AnalyzeAsync(document.Project)).Single(item => item.Id == CoreDiagnosticIds.Forward).Descriptor;
        var root = (await document.GetSyntaxRootAsync(Token))!;

        foreach (var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            var diagnostic = Diagnostic.Create(descriptor, call.GetLocation(), call.Expression, "ct");
            (await ActionsAsync(document, diagnostic)).ShouldBeEmpty();
        }
    }
}
