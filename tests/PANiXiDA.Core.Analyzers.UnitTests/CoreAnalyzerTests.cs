using Microsoft.CodeAnalysis;

using static PANiXiDA.Core.Analyzers.UnitTests.ConventionWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests;

public sealed class CoreAnalyzerTests
{
    [Fact(DisplayName = "Argument naming covers constructor paths, wrapped literals and mixed argument lists")]
    public async Task NamedArguments()
    {
        const string code = """
            class Base(bool flag);
            class Derived() : Base(true);
            class C : Base
            {
                C() : this(false) {}
                C(bool flag) : base(true) {}
                static void Call(object a, object b, object c = null) {}
                static void Many(bool flag, params int[] rest) {}
                void Run()
                {
                    C x = new(false);
                    _ = new C(true);
                    Call(((object)null!), (bool)(false));
                    Call(default(bool), default);
                    Call(1, b: 2, 3);
                    Call(a: true, b: null);
                    Call(1, 2);
                    Many(false);
                    Many(false, 1, 2);
                    _ = string.Concat(1, 2, 3);
                    _ = string.IsNullOrEmpty(null);
                    _ = nameof(Call);
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.ShouldAllBe(item => item.Id == "PCORE001");
        diagnostics.Select(Text).ShouldBe(["true", "false", "true", "false", "true", "((object)null!)", "(bool)(false)", "default(bool)", "default", "1", "3"]);
    }

    [Fact(DisplayName = "Only explicit constructors can read direct UTC and local clock access is always rejected")]
    public async Task CurrentTime()
    {
        const string code = """
            using Clock = System.DateTimeOffset;
            using static System.DateTime;
            class C
            {
                DateTime field = DateTime.UtcNow;
                static C() => _ = Clock.UtcNow;
                C(TimeProvider provider)
                {
                    _ = DateTime.UtcNow;
                    _ = DateTime.Now;
                    _ = Clock.Now;
                    _ = DateTime.Today;
                    _ = provider.GetLocalNow();
                }

                void Run(TimeProvider provider)
                {
                    _ = provider.GetUtcNow();
                    _ = Clock.UtcNow;
                    _ = UtcNow;
                    _ = provider?.GetLocalNow();
                    _ = Other.Now;
                }
            }
            class Other { public static int Now => 0; }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.ShouldAllBe(item => item.Id == "PCORE002");
        diagnostics.Select(Text).ShouldBe(["DateTime.UtcNow", "DateTime.Now", "Clock.Now", "DateTime.Today", "provider.GetLocalNow()", "Clock.UtcNow", "UtcNow", ".GetLocalNow()"]);
    }

    [Theory(DisplayName = "Author roots distinguish production from test and tool checks and exclude generated files")]
    [InlineData("/repo/src/Service.cs", "PCORE001 PCORE002 PCORE003 PCORE004 PCORE005 PCORE006")]
    [InlineData(@"C:\repo\TeStS\Test.cs", "PCORE003 PCORE004 PCORE005")]
    [InlineData("/repo/tools/Tool.cs", "PCORE003 PCORE004 PCORE005")]
    [InlineData("/repo/src/obj/A.cs", "")]
    [InlineData("/repo/tests/BIN/A.cs", "")]
    [InlineData("/repo/src/Ef/Migrations/A.cs", "")]
    [InlineData("/repo/tools/Generated/A.cs", "")]
    [InlineData("/repo/src/A.g.cs", "")]
    [InlineData("/repo/srctest/A.cs", "")]
    public async Task Scope(string path, string expected)
    {
        const string code = """
            class C
            {
                void Run(Stream stream, CancellationToken unused)
                {
                    Console.WriteLine(true);
                    _ = DateTime.Now;
                    _ = CancellationToken.None;
                    _ = stream.ReadAsync(Memory<byte>.Empty);
                }

                void Missing(Stream stream) => _ = stream.ReadAsync(Memory<byte>.Empty);
            }
            """;

        var diagnostics = await Analyze(code, path);

        string.Join(" ", diagnostics.Select(item => item.Id).Order()).ShouldBe(expected);
    }

    [Fact(DisplayName = "Token sentinels include optional defaults, aliases and target-typed defaults")]
    public async Task Sentinels()
    {
        const string code = """
            using CT = System.Threading.CancellationToken;
            using static System.Threading.CancellationToken;
            interface I { void Run(CT token = default); }
            class C
            {
                CT Get() => default;
                void Run(CT token = default(CT))
                {
                    _ = token;
                    _ = default(CT);
                    _ = CT.None;
                    _ = None;
                    _ = default(int);
                    CT? nullable = default;
                    _ = Task.Delay(1, default(CT));
                }
            }
            """;

        var diagnostics = await Analyze(code, "/repo/tools/A.cs");

        diagnostics.ShouldAllBe(item => item.Id == "PCORE003");
        diagnostics.Select(Text).ShouldBe(["default", "default", "default(CT)", "default(CT)", "CT.None", "None", "default(CT)"]);
    }

    [Fact(DisplayName = "Implemented parameters are checked by symbol including local functions, constructors and callbacks")]
    public async Task Parameters()
    {
        const string code = """
            interface I { void Run(CancellationToken t); }
            interface J { void Run(CancellationToken t); }
            abstract class Base { public abstract void M(CancellationToken token); }
            class C : Base, I, J
            {
                C(CancellationToken ctor) {}
                public override void M(CancellationToken token) {}
                public void Run(CancellationToken token) {}
                void J.Run(CancellationToken token) {}
                void Method(CancellationToken outer, CancellationToken captured)
                {
                    void Nested(CancellationToken local) => captured.ThrowIfCancellationRequested();
                    Action<CancellationToken> shadow = outer => outer.ThrowIfCancellationRequested();
                    Action<CancellationToken> lambda = arg => {};
                    Action<CancellationToken> anonymous = delegate(CancellationToken other) {};
                    Action<CancellationToken> typed = (CancellationToken explicitArg) => {};
                }
            }
            """;

        var diagnostics = await Analyze(code, "/repo/tests/A.cs");

        diagnostics.ShouldAllBe(item => item.Id == "PCORE004");
        diagnostics.Select(Text).ShouldBe(["ctor", "outer", "local", "arg", "other", "explicitArg"]);
    }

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

        diagnostics.Select(item => item.Id).ShouldBe(["PCORE003", "PCORE003", "PCORE005", "PCORE005", "PCORE005"]);
        diagnostics[3].GetMessage().ShouldEndWith(" a");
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

        diagnostics.Select(item => item.Id).ShouldBe(["PCORE006", "PCORE006", "PCORE004", "PCORE005", "PCORE006", "PCORE003"]);
    }

    private static string Text(Diagnostic diagnostic) =>
        diagnostic.Location.SourceTree!.GetText(Token).ToString(diagnostic.Location.SourceSpan);

    private static async Task<Diagnostic[]> Analyze(string code, string path = "/repo/src/Example.cs")
    {
        using var workspace = new ConventionWorkspace();
        return [.. await AnalyzeAsync(workspace.Add(code, path).Project)];
    }
}
