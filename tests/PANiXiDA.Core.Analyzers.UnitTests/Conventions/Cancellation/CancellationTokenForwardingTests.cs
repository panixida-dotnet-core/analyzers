using PANiXiDA.Core.Analyzers.Shared.Diagnostics;
using PANiXiDA.Core.Analyzers.UnitTests.Workspace;

using static PANiXiDA.Core.Analyzers.UnitTests.Workspace.ConventionWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions.Cancellation;

public sealed class CancellationTokenForwardingTests
{
    [Fact(DisplayName = "Forwarding checks only the selected method and all its explicit token arguments")]
    public async Task Forwarding()
    {
        const string code = """
            class C
            {
                CancellationToken Field;
                static void Both(CancellationToken a = default, CancellationToken b = default) { _ = a; _ = b; }
                static void Overload() {}
                static void Overload(CancellationToken t) => t.ThrowIfCancellationRequested();
                void Run(Stream stream)
                {
                    _ = stream.ReadAsync(Memory<byte>.Empty);
                    Both(b: Field);
                    Both(b: Field, a: Field);
                    Overload();
                    _ = stream.FlushAsync();
                    _ = Task.Delay(42);
                }
            }
            class D
            {
                CancellationToken Token { get; }
                void M(Stream stream) => _ = stream.ReadAsync(Memory<byte>.Empty);
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.Count(item => item.Id == CoreDiagnosticIds.Sentinel).ShouldBe(2);
        var omitted = diagnostics.Where(item => item.Id == CoreDiagnosticIds.Forward).ToArray();
        omitted.Length.ShouldBe(3);
        omitted[1].GetMessage().ShouldEndWith(" a");
        diagnostics.Where(item => item.Id == CoreDiagnosticIds.Missing).Select(Text)
            .ShouldBe(["Both(b: Field)", "Both(b: Field, a: Field)"]);
    }

    [Fact(DisplayName = "Missing tokens propagate at each omitted boundary including interface implementations and callbacks")]
    public async Task Propagation()
    {
        const string code = """
            interface I { void Run(Stream s); }
            class C : I
            {
                public void Run(Stream s)
                {
                    void Handler() => _ = s.ReadAsync(Memory<byte>.Empty);
                    Action action = () => s.ReadAsync(Memory<byte>.Empty);
                    Action<CancellationToken> callback = t => s.ReadAsync(Memory<byte>.Empty);
                    Next(s);
                }
                void Next(Stream s, CancellationToken token = default) => _ = s.ReadAsync(Memory<byte>.Empty, token);
                void Entry(Stream s, CancellationToken token) => Next(s, token);
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.Select(item => item.Id).ShouldBe([CoreDiagnosticIds.Missing, CoreDiagnosticIds.Missing, CoreDiagnosticIds.Unused, CoreDiagnosticIds.Forward, CoreDiagnosticIds.Missing, CoreDiagnosticIds.Sentinel]);
    }

    [Fact(DisplayName = "A cancellation token used as an extension receiver is already supplied")]
    public async Task TokenReceiver()
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            static class C
            {
                static void Check(this CancellationToken token) => token.ThrowIfCancellationRequested();
                static void M(CancellationToken ct) { ct.Check(); Check(ct); }
            }
            """);

        var diagnostics = await AnalyzeAsync(document.Project);

        diagnostics.ShouldBeEmpty();
    }

    [Theory(DisplayName = "Token propagation includes constructed objects and explicit constructor initializers")]
    [InlineData("/repo/src/Consumer.cs", 4)]
    [InlineData("/repo/tools/Consumer.cs", 0)]
    public async Task ConstructorCalls(string path, int missing)
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            class Resource
            {
                public Resource(int id, CancellationToken ct = default) => ct.ThrowIfCancellationRequested();
                public Resource() : this(1) {}
            }
            class Consumer : Resource
            {
                Consumer() : base(1) {}
                Consumer(CancellationToken ct) : base(2) => ct.ThrowIfCancellationRequested();
                Consumer(int value, CancellationToken ct) : this(ct) {}
                void Missing()
                {
                    _ = new Resource(1);
                    Resource item = new(2);
                }
                void Forward(CancellationToken token)
                {
                    _ = new Resource(1);
                    Resource item = new(2);
                    _ = new Resource(1, token);
                }
            }
            """, path);

        var diagnostics = await AnalyzeAsync(document.Project);

        diagnostics.Count(item => item.Id == CoreDiagnosticIds.Forward).ShouldBe(3);
        diagnostics.Count(item => item.Id == CoreDiagnosticIds.Missing).ShouldBe(missing);
        diagnostics.ShouldNotContain(item => item.Id == CoreDiagnosticIds.Unused);
        diagnostics.Count(item => item.Id == CoreDiagnosticIds.Sentinel).ShouldBe(1);
    }
}
