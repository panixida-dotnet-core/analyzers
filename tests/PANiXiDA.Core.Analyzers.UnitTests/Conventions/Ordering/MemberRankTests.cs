using PANiXiDA.Core.Analyzers.Shared.Diagnostics;

using static PANiXiDA.Core.Analyzers.UnitTests.Workspace.OrderingWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions.Ordering;

public sealed class MemberRankTests
{
    [Theory(DisplayName = "Member order should accept declarations when order is valid")]
    [InlineData(
        "class C { private const int Value = 1; public int Field; private C() {} public int Property { get; } public void M() {} private class Nested {} }")]
    [InlineData(
        "class C { public void A() {} internal void B() {} protected internal void D() {} protected void E() {} private protected void F() {} private void G() {} }")]
    [InlineData("class C { public void A() {} private static void B() {} private void D() {} }")]
    [InlineData(
        "class C { public static readonly int A; public static int B; public readonly int D; public int E; private static readonly int F; }")]
    [InlineData(
        "class C { static C() {} public C() {} ~C() {} public event System.Action E { add {} remove {} } public int P => 0; public int this[int i] => i; public void M() {} public static C operator +(C a, C b) => a; private delegate void D(); }")]
    [InlineData("interface I { void A(); private static void B() {} }")]
    [InlineData(
        "class C : System.IDisposable { public void A() {} void System.IDisposable.Dispose() {} private void B() {} }")]
    [InlineData(
        "interface I<T> where T : I<T> { static abstract T operator +(T a, T b); } class C : I<C> { static C I<C>.operator +(C a, C b) => a; public static C operator -(C a) => a; }")]
    [InlineData(
        "interface I<T> where T : I<T> { static abstract explicit operator int(T v); } class C : I<C> { static explicit I<C>.operator int(C v) => 0; public static explicit operator long(C v) => 0; }")]
    [InlineData(
        "record C(int Value) { public int A => Value; private int B => Value; private record Nested { public void A() {} private void B() {} } }")]
    [InlineData("partial class C { private void A() {} } partial class C { public void B() {} }")]
    [InlineData("struct S { public int B() => 0; public readonly int A() => 0; }")]
    [InlineData(
        "public static class E { public static void A() {} extension(string value) { public int P => value.Length; public static string B() => string.Empty; public int C() => value.Length; private int D() => value.Length; } }")]
    [InlineData(
        "public static class E { public static void A() {} extension<T>(T value) where T : class { public bool HasValue => value is not null; public T GetValue() => value; } }")]
    [InlineData("class C { public event Action? Changed; public int P { get; set; } }")]
    [InlineData("record struct S(int I) { public int Z => I; public int A => I; }")]
    [InlineData("class C { public void Z() { } public void A() { } private enum E { Z, A } }")]
    [InlineData("enum E { Z = 9, A = 1, B = 0 }")]
    [InlineData("class C { internal int X; protected internal static int Y; protected int Z; private protected int W; private int V; }")]
    [InlineData("interface I { int P { get; } } class C : I { int I.P => 1; public int Q => 1; }")]
    [InlineData("interface I { int this[int i] { get; } } class C : I { int I.this[int i] => i; public int this[long i] => 0; }")]
    [InlineData("interface I { event Action E; } class C : I { event Action I.E { add {} remove {} } public event Action F; }")]
    [InlineData("class C { private const int A = 0; public static readonly int B; public static int C1; public readonly int D; }")]
    public async Task ValidOrder(string source)
    {
        var diagnostics = await Analyze(source);

        diagnostics.ShouldBeEmpty();
    }

    [Theory(DisplayName = "Member order should reject declarations when order is invalid")]
    [InlineData("class C { public int Field; private const int Value = 1; }", "member kind")]
    [InlineData("class C { public void M() {} private int P => 0; }", "member kind")]
    [InlineData("class C { private void A() {} public void B() {} }", "accessibility")]
    [InlineData("class C { protected void A() {} protected internal void B() {} }", "accessibility")]
    [InlineData("class C { private protected void A() {} protected void B() {} }", "accessibility")]
    [InlineData("class C { public void A() {} public static void B() {} }", "static")]
    [InlineData("class C { private int A; private readonly int B; }", "readonly")]
    [InlineData("class C { private static int A; private static readonly int B; }", "readonly")]
    [InlineData("class C { void A() {} public void B() {} }", "accessibility")]
    [InlineData("interface I { private void A() {} void B(); }", "accessibility")]
    [InlineData("class C { private class Nested { private void A() {} public void B() {} } }", "accessibility")]
    [InlineData(
        "public static class E { extension(string value) { public int Length() => value.Length; } public static void A() {} }",
        "member kind")]
    [InlineData(
        "public static class E { extension(string value) { public int Length() => value.Length; public bool IsEmpty => value.Length == 0; } }",
        "member kind")]
    [InlineData(
        "public static class E { extension(string value) { private int A() => value.Length; public int B() => value.Length; } }",
        "accessibility")]
    [InlineData(
        "public static class E { extension(string value) { public int A() => value.Length; public static string B() => string.Empty; } }",
        "static")]
    [InlineData("record struct C { public void A() {} public int X; }", "member kind")]
    [InlineData("class C { public C() {} static C() {} }", "static")]
    [InlineData("class C { public class Nested {} public static implicit operator int(C o) => 0; }", "member kind")]
    [InlineData("class C { public event Action A; private event Action B; public event Action C1; }", "accessibility")]
    public async Task InvalidOrder(string source, string reason)
    {
        var diagnostics = await Analyze(source);

        var violation = diagnostics.ShouldHaveSingleItem();
        violation.Id.ShouldBe(CoreDiagnosticIds.MemberOrder);
        violation.GetMessage().ShouldContain(reason);
    }
}
