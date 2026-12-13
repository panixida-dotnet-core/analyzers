using PANiXiDA.Core.Analyzers.Shared.Diagnostics;

using static PANiXiDA.Core.Analyzers.UnitTests.Workspace.ConventionWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions.Cancellation;

public sealed class TokenSourcesTests
{
    [Fact(DisplayName = "The framework request property and its overrides carry cancellation but names alone do not")]
    public async Task RequestAborted()
    {
        const string code = """
            namespace Microsoft.AspNetCore.Http
            {
                abstract class HttpContext { public abstract CancellationToken RequestAborted { get; } }
                abstract class Request : HttpContext { public abstract override CancellationToken RequestAborted { get; } }
            }
            class C
            {
                CancellationToken RequestAborted { get; }
                CancellationToken None { get; }
                void Run(Microsoft.AspNetCore.Http.HttpContext context, Microsoft.AspNetCore.Http.Request request)
                {
                    var incoming = context.RequestAborted;
                    _ = Task.Delay(1, incoming);
                    _ = Task.Delay(1, request.RequestAborted);
                    _ = Task.Delay(1, RequestAborted);
                    _ = Task.Delay(1, None);
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.Select(Text).ShouldBe(["Task.Delay(1, RequestAborted)", "Task.Delay(1, None)"]);
    }

    [Fact(DisplayName = "The SignalR and OpenIddict entry contracts carry cancellation into the handler")]
    public async Task CallbackContexts()
    {
        const string code = """
            namespace Microsoft.AspNetCore.SignalR
            {
                abstract class HubCallerContext { public abstract CancellationToken ConnectionAborted { get; } }
            }
            namespace OpenIddict.Server
            {
                class OpenIddictServerEvents
                {
                    public abstract class BaseContext { public CancellationToken CancellationToken { get; set; } }
                    public class ValidateTokenContext : BaseContext { }
                }
            }
            class C
            {
                void Run(Microsoft.AspNetCore.SignalR.HubCallerContext hub,
                    OpenIddict.Server.OpenIddictServerEvents.ValidateTokenContext context)
                {
                    _ = Task.Delay(1, hub.ConnectionAborted);
                    _ = Task.Delay(1, context.CancellationToken);
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.ShouldBeEmpty();
    }

    [Fact(DisplayName = "Linked sources retain cancellation when any proven input participates")]
    public async Task LinkedSources()
    {
        const string code = """
            using CTS = System.Threading.CancellationTokenSource;
            class C
            {
                static CTS Link(CancellationToken ct) => CTS.CreateLinkedTokenSource(ct);
                void Run(CancellationToken stoppingToken, CTS parent)
                {
                    using var timeout = new CTS();
                    using var linked = CTS.CreateLinkedTokenSource(timeout.Token, stoppingToken);
                    var token = linked.Token;
                    _ = Task.Delay(1, token);
                    _ = Task.Delay(1, parent.Token);
                    _ = Task.Delay(1, Link(token).Token);
                    _ = Task.Delay(1, CTS.CreateLinkedTokenSource(timeout.Token, token, timeout.Token).Token);
                    _ = Task.Delay(1, CTS.CreateLinkedTokenSource(new[] { timeout.Token, token }).Token);
                    _ = Task.Delay(1, CTS.CreateLinkedTokenSource((ReadOnlySpan<CancellationToken>)[token, timeout.Token]).Token);
                    _ = Task.Delay(1, CTS.CreateLinkedTokenSource(new CancellationToken[3]).Token);
                    using var unrelated = CTS.CreateLinkedTokenSource(timeout.Token);
                    _ = Task.Delay(1, unrelated.Token);
                    _ = Task.Delay(1, timeout.Token);
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.Where(item => item.Id == CoreDiagnosticIds.Missing).Select(Text)
            .ShouldBe(["Task.Delay(1, CTS.CreateLinkedTokenSource(new CancellationToken[3]).Token)", "Task.Delay(1, unrelated.Token)", "Task.Delay(1, timeout.Token)"]);
    }
}
