using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

using PANiXiDA.Core.Analyzers.Conventions;
using PANiXiDA.Core.Analyzers.Shared.Diagnostics;
using PANiXiDA.Core.Analyzers.CodeFixes.UnitTests.Workspace;

using static PANiXiDA.Core.Analyzers.CodeFixes.UnitTests.Workspace.ConventionWorkspace;

namespace PANiXiDA.Core.Analyzers.CodeFixes.UnitTests.Conventions.Arguments;

public sealed class NamedArgumentEditsTests
{
    [Fact(DisplayName = "Fix All names arguments for primary, chained, explicit and target-typed construction")]
    public async Task Constructors()
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            class Base(bool enabled);
            class Child() : Base(true);
            class C : Base
            {
                C(bool flag) : base(false) {}
                C() : this(true) {}
                void Run() { C x = new(false); _ = new C(true); }
            }
            """);

        var solution = await FixAllAsync(document, CoreDiagnosticIds.NamedArgument, FixAllScope.Document);

        (await AnalyzeAsync(solution.Projects.Single())).ShouldBeEmpty();
        var text = await TextAsync(solution, document);
        text.ShouldContain("Base(enabled: true)");
        text.ShouldContain("this(flag: true)");
    }

    [Theory(DisplayName = "Fix All distinguishes expression trees from delegates named Expression")]
    [InlineData(LanguageVersion.CSharp13, "F(true)")]
    [InlineData(LanguageVersion.CSharp14, "F(enabled: true)")]
    public async Task ExpressionTrees(LanguageVersion version, string expected)
    {
        using var workspace = new ConventionWorkspace();
        var original = workspace.Add("""
            delegate bool Expression();
            class C
            {
                bool F(bool enabled) => enabled;
                System.Linq.Expressions.Expression<Func<bool>> Tree() => () => F(true);
                Expression Ordinary() => () => F(false);
            }
            """);
        var document = original.Project.WithParseOptions(new CSharpParseOptions(version)).GetDocument(original.Id)!;

        var solution = await FixAllAsync(document, CoreDiagnosticIds.NamedArgument, FixAllScope.Document);

        var text = await TextAsync(solution, document);
        text.ShouldContain(expected);
        text.ShouldContain("F(enabled: false)");
        (await AnalyzeAsync(solution.Projects.Single())).ShouldBeEmpty();
    }

    [Fact(DisplayName = "A supplied diagnostic cannot force an invalid argument name into a C# 13 expression tree")]
    public async Task LegacyExpressionTree()
    {
        using var workspace = new ConventionWorkspace();
        var original = workspace.Add("""
            using System.Linq.Expressions;
            class C
            {
                bool F(bool enabled) => enabled;
                Expression<Func<bool>> Run() => () => F(true);
            }
            """);
        var document = original.Project.WithParseOptions(new CSharpParseOptions(LanguageVersion.CSharp13)).GetDocument(original.Id)!;
        var root = (await document.GetSyntaxRootAsync(Token))!;
        var argument = root.DescendantNodes().OfType<ArgumentSyntax>().Single();
        var rule = new CoreAnalyzer().SupportedDiagnostics.Single(item => item.Id == CoreDiagnosticIds.NamedArgument);
        var diagnostic = Diagnostic.Create(rule, argument.GetLocation());

        var actions = await ActionsAsync(document, diagnostic);

        actions.ShouldBeEmpty();
    }

    [Theory(DisplayName = "Argument fixes respect language support and ordinary delegate conversions")]
    [InlineData(LanguageVersion.CSharp7_1, 0)]
    [InlineData(LanguageVersion.CSharp13, 1)]
    public async Task LanguageVersionSupport(LanguageVersion version, int expected)
    {
        using var workspace = new ConventionWorkspace();
        var original = workspace.Add("class C { Action M() => () => Console.WriteLine(true); }");
        var document = original.Project.WithParseOptions(new CSharpParseOptions(version)).GetDocument(original.Id)!;
        var diagnostic = (await AnalyzeAsync(document.Project)).ShouldHaveSingleItem();

        var actions = await ActionsAsync(document, diagnostic);

        actions.Count.ShouldBe(expected);
    }

    [Fact(DisplayName = "Unresolved and dynamic calls report ambiguous arguments without guessing parameter names")]
    public async Task UnboundArguments()
    {
        using var workspace = new ConventionWorkspace();
        var document = workspace.Add("""
            class C
            {
                static void Invalid(int value) {}
                static void Many(int value, params string[] args) {}
                void Run(dynamic target)
                {
                    Invalid(true);
                    Many(true);
                    target.F(false);
                }
            }
            """);

        var compilation = (await document.Project.GetCompilationAsync(Token))!;
        var diagnostics = await compilation.WithAnalyzers([new CoreAnalyzer()]).GetAnalyzerDiagnosticsAsync(Token);

        diagnostics.Length.ShouldBe(2);
        foreach (var diagnostic in diagnostics)
        {
            diagnostic.Id.ShouldBe(CoreDiagnosticIds.NamedArgument);
            (await ActionsAsync(document, diagnostic)).ShouldBeEmpty();
        }
    }
}
