using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

using PANiXiDA.Core.Analyzers.Conventions;
using PANiXiDA.Core.Analyzers.Shared.Diagnostics;
using PANiXiDA.Core.Analyzers.UnitTests.Workspace;

using static PANiXiDA.Core.Analyzers.UnitTests.Workspace.ConventionWorkspace;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions.Arguments;

public sealed class NamedArgumentsTests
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

        diagnostics.ShouldAllBe(item => item.Id == CoreDiagnosticIds.NamedArgument || item.Id == CoreDiagnosticIds.SuppressedNull);
        Text(diagnostics.Single(item => item.Id == CoreDiagnosticIds.SuppressedNull)).ShouldBe("null!");
        diagnostics.Where(item => item.Id == CoreDiagnosticIds.NamedArgument).Select(Text)
            .ShouldBe(["true", "false", "true", "false", "true", "((object)null!)", "(bool)(false)", "default(bool)", "default", "1", "3"]);
    }

    [Theory(DisplayName = "Expression trees allow named arguments starting with C# 14")]
    [InlineData(LanguageVersion.CSharp13, 0)]
    [InlineData(LanguageVersion.CSharp14, 7)]
    public async Task ExpressionTrees(LanguageVersion version, int expected)
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            using System.Linq;
            using System.Linq.Expressions;
            class C
            {
                C(bool enabled) {}
                static int F(int a, int b, int c) => a + b + c;
                Expression<Func<int>> Call() => () => F(1, 2, 3);
                Expression<Func<C>> Create() => () => new C(true);
                IQueryable<int> Query(IQueryable<int> source) => from item in source select F(item, 2, 3);
            }
            """);
        var project = document.Project.WithParseOptions(new CSharpParseOptions(version));

        var diagnostics = await AnalyzeAsync(project);

        diagnostics.Length.ShouldBe(expected);
        diagnostics.ShouldAllBe(item => item.Id == CoreDiagnosticIds.NamedArgument);
    }

    [Fact(DisplayName = "Function pointers do not permit named arguments")]
    public async Task PointerCall()
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            unsafe class C
            {
                void Run(delegate*<int, int, bool, void> callback) => callback(1, 2, true);
            }
            """);
        var project = document.Project.WithCompilationOptions(
            ((CSharpCompilationOptions)document.Project.CompilationOptions!).WithAllowUnsafe(true));

        var diagnostics = await AnalyzeAsync(project);

        diagnostics.ShouldBeEmpty();
    }

    [Fact(DisplayName = "Dynamic calls still report ambiguous literals without a selected overload")]
    public async Task DynamicInvocation()
    {
        const string code = "class C { void Run(dynamic value) => value.Send(false); }";

        var diagnostics = await Analyze(code);

        diagnostics.ShouldHaveSingleItem().Id.ShouldBe(CoreDiagnosticIds.NamedArgument);
    }

    [Fact(DisplayName = "A unique candidate still provides the params exemption in incomplete code")]
    public async Task SingleCandidate()
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            class C
            {
                void Many(int number, params object[] rest) {}
                void Run() => Many(false);
            }
            """);
        var compilation = (await document.Project.GetCompilationAsync(Token))!;

        var diagnostics = await compilation.WithAnalyzers([new CoreAnalyzer()]).GetAnalyzerDiagnosticsAsync(Token);

        diagnostics.ShouldBeEmpty();
    }
}
