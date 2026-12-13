using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using PANiXiDA.Core.Analyzers.Shared.Cancellation;

namespace PANiXiDA.Core.Analyzers.Shared.UnitTests.Cancellation;

public sealed class CancellationTokenFactsTests
{
    [Theory(DisplayName = "Only actual System.Threading.CancellationToken values participate in lookup")]
    [InlineData("System.Threading.CancellationToken", true)]
    [InlineData("System.Threading.CancellationToken?", false)]
    [InlineData("CancellationToken", false)]
    public void TokenSymbols(string type, bool expected)
    {
        var source = $$"""
            struct CancellationToken;
            class C
            {
                void Run({{type}} token) { Run(token); }
            }
            """;
        var (model, call) = Compile(source);

        var candidates = CancellationTokenFacts.TokensInScope(model, call.SpanStart);

        candidates.Any().ShouldBe(expected);
    }

    [Theory(DisplayName = "Explicit arguments are matched to their own cancellation token parameters")]
    [InlineData("Run(first: token)", "second")]
    [InlineData("Run(second: token)", "first")]
    [InlineData("new C(token)", "second")]
    public void OmittedParameter(string expression, string omitted)
    {
        var source = $$"""
            using System.Threading;
            class C
            {
                C(CancellationToken first, CancellationToken second = default) { }
                void Run(CancellationToken first = default, CancellationToken second = default) { }
                void Call(CancellationToken token) { {{expression}}; }
            }
            """;
        var (model, call) = Compile(source);
        var operation = model.GetOperation(call, TestContext.Current.CancellationToken);

        var (method, arguments) = CancellationTokenFacts.GetCall(operation);

        CancellationTokenFacts.OmittedTokens(method.ShouldNotBeNull(), arguments).ShouldHaveSingleItem().Name.ShouldBe(omitted);
    }

    private static (SemanticModel Model, ExpressionSyntax Call) Compile(string source)
    {
        var token = TestContext.Current.CancellationToken;
        var tree = CSharpSyntaxTree.ParseText(source, cancellationToken: token);
        var compilation = CSharpCompilation.Create(nameof(CancellationTokenFactsTests), [tree],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        compilation.GetDiagnostics(token).ShouldNotContain(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var statement = tree.GetRoot(token).DescendantNodes().OfType<ExpressionStatementSyntax>().Single();
        return (compilation.GetSemanticModel(tree), statement.Expression);
    }
}
