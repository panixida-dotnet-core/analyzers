using PANiXiDA.Core.Analyzers.Shared.Diagnostics;

using static PANiXiDA.Core.Analyzers.UnitTests.Workspace.OrderingWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions.Ordering;

public sealed class CancellationTokenOrderTests
{
    [Theory(DisplayName = "Cancellation token ordering should detect misplaced tokens when source shapes vary")]
    [InlineData("void Run(int value, Cancellation token) { }", false, false)]
    [InlineData("void Run(Cancellation token, int value) { }", true, false)]
    [InlineData("void Run(Cancellation token, int value = 0) { }", true, false)]
    [InlineData("public Sample(Cancellation token, int value) { }", true, false)]
    [InlineData("public class Inner(Cancellation token, int value);", true, false)]
    [InlineData("void Run() { void Local(Cancellation token, int value) { } }", true, false)]
    [InlineData("public delegate void Callback(Cancellation token, int value);", true, false)]
    [InlineData("void Run() { System.Action<Cancellation, int> action = (token, value) => { }; }", true, false)]
    [InlineData("void Run(Cancellation token) { Execute(1, token); }", false, false)]
    [InlineData("void Run(Cancellation token) { Execute(token: token, value: 1); }", false, true)]
    [InlineData("void Run(Cancellation token) { Execute(value: 1, token: token); }", false, false)]
    [InlineData(
        "class Inner { public Inner(int value, Cancellation token) { } } "
            + "void Run(Cancellation token) { _ = new Inner(token: token, value: 1); }",
        false,
        true)]
    [InlineData("public struct CancellationToken { } void Run(CancellationToken token, int value) { }", false, false)]
    [InlineData("interface IContract { void Run(Cancellation token, int value); }", true, false)]
    [InlineData(
        "void Run(Cancellation token) { Many(token, 1, 2); } "
            + "void Many(Cancellation token, params int[] values) { }",
        true,
        true)]
    [InlineData("void Run(Cancellation token) { Execute(token: token!, value: 1); }", false, true)]
    [InlineData("void Run() { Action<Cancellation, int> action = delegate(Cancellation token, int value) { }; }", true, false)]
    [InlineData("void Run(Cancellation token) { Execute(token: token, value: Next()); } int Next() => 1;", false, true)]
    [InlineData("void Run(Cancellation token) { Execute(token: token); } void Execute(Cancellation token) { }", false, false)]
    [InlineData("void Run(Cancellation token) { Log(token, 1); } void Log(object o, int value) { }", false, false)]
    [InlineData("void Run(Cancellation? token, int value) { }", false, false)]
    [InlineData("void Run() { Execute(1, default); }", false, false)]
    [InlineData("void Run(Cancellation token) { Action<Cancellation, int> action = null!; action(token, 1); }", false, true)]
    [InlineData("int this[Cancellation token, int value] => value;", false, false)]
    [InlineData("void Run(Cancellation token) { void F(int x, Cancellation ct) {} F(ct: token, x: 1); }", false, true)]
    [InlineData("void Run(Cancellation token) { Execute(Other(token, 1), token); } int Other(Cancellation t, int i) => i;", true, true)]
    [InlineData("void Run(Cancellation token) { Target x = new(ct: token, n: 1); } class Target(int n, Cancellation ct);", false, true)]
    [InlineData("Sample(int x, Cancellation ct) {} Sample(Cancellation ct) : this(ct: ct, x: 1) {}", false, true)]
    [InlineData("class A(int x, Cancellation ct); class B : A { public B(Cancellation ct) : base(ct: ct, x: 1) {} }", false, true)]
    [InlineData("class A(int x, Cancellation ct); class B(Cancellation ct) : A(ct: ct, x: 1);", false, false)]
    public async Task SourceShapes(string member, bool parameterViolation, bool argumentViolation)
    {
        var source = $$"""
            using Cancellation = System.Threading.CancellationToken;
            public class Sample
            {
                void Execute(int value, Cancellation token) { }
                {{member}}
            }
            """;

        var diagnostics = await Analyze(source);

        diagnostics.Count(item => item.Id == CoreDiagnosticIds.TokenParameterOrder).ShouldBe(parameterViolation ? 1 : 0);
        diagnostics.Count(item => item.Id == CoreDiagnosticIds.TokenArgumentOrder).ShouldBe(argumentViolation ? 1 : 0);
    }

    [Fact(DisplayName = "Overrides and both interface implementation forms inherit the signature but calls still use written order")]
    public async Task FixedSignatures()
    {
        const string code = """
            interface IContract { void Run(CancellationToken token, int value); }
            abstract class Base { public abstract void Run(CancellationToken token, int value); }
            class Derived : Base { public override void Run(CancellationToken token, int value) { } }
            class Explicit : IContract { void IContract.Run(CancellationToken token, int value) { } }
            class Implicit : IContract
            {
                public void Run(CancellationToken token, int value) { }
                public void Run(CancellationToken other, string text) { }
                public void Call(IContract item, CancellationToken token)
                {
                    item.Run(token, 1);
                    item.Run(value: 1, token: token);
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.Select(item => item.Id).ShouldBe([CoreDiagnosticIds.TokenParameterOrder,
            CoreDiagnosticIds.TokenParameterOrder, CoreDiagnosticIds.TokenParameterOrder, CoreDiagnosticIds.TokenArgumentOrder]);
        diagnostics[2].GetMessage().ShouldContain("other");
    }

    [Fact(DisplayName = "The extension receiver and omitted defaults are outside the written argument list")]
    public async Task WrittenArguments()
    {
        const string code = """
            static class Extensions
            {
                public static void Apply(this CancellationToken token, int x, int y) { }
                public static void Optional(int x, int y, CancellationToken token = default) { }
                public static void Run(CancellationToken ct)
                {
                    ct.Apply(1, 2);
                    Apply(ct, 1, 2);
                    Optional(1, 2);
                    Optional(x: 1, token: ct, y: 2);
                }
            }
            """;

        var diagnostics = await Analyze(code);

        diagnostics.Select(item => item.Id).ShouldBe([CoreDiagnosticIds.TokenParameterOrder,
            CoreDiagnosticIds.TokenArgumentOrder, CoreDiagnosticIds.TokenArgumentOrder]);
    }

    [Fact(DisplayName = "Each misplaced token parameter is reported and one call gives one argument diagnostic")]
    public async Task MultipleTokens()
    {
        const string source = """
            class Sample
            {
                void Run(CancellationToken a, CancellationToken b, int x) { }
                void Call(CancellationToken token) => Run(token, token, 1);
            }
            """;

        var diagnostics = await Analyze(source);

        diagnostics.Select(item => item.Id).ShouldBe([CoreDiagnosticIds.TokenParameterOrder,
            CoreDiagnosticIds.TokenParameterOrder, CoreDiagnosticIds.TokenArgumentOrder]);
    }
}
