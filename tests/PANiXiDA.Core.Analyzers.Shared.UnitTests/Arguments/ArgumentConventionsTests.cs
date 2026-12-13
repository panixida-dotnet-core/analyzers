using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using PANiXiDA.Core.Analyzers.Shared.Arguments;

namespace PANiXiDA.Core.Analyzers.Shared.UnitTests.Arguments;

public sealed class ArgumentConventionsTests
{
    private const string TrustedPlatformAssemblies = "TRUSTED_PLATFORM_ASSEMBLIES";

    [Theory(DisplayName = "Nested lambdas respect the enclosing expression tree and language version")]
    [InlineData("Expression<Func<Func<int>>>", LanguageVersion.CSharp13, true)]
    [InlineData("Expression<Func<Func<int>>>", LanguageVersion.CSharp14, false)]
    [InlineData("Func<Func<int>>", LanguageVersion.CSharp13, false)]
    public void NestedLambdas(string target, LanguageVersion version, bool expected)
    {
        var token = TestContext.Current.CancellationToken;
        var source = $$"""
            using System;
            using System.Linq.Expressions;
            class C
            {
                int F(bool enabled) => enabled ? 1 : 0;
                {{target}} Create() => () => () => F(true);
            }
            """;
        var tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(version), cancellationToken: token);
        var references = ((string)AppContext.GetData(TrustedPlatformAssemblies)!)
            .Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create(nameof(ArgumentConventionsTests), [tree], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        compilation.GetDiagnostics(token).ShouldNotContain(item => item.Severity == DiagnosticSeverity.Error);
        var call = tree.GetRoot(token).DescendantNodes().OfType<InvocationExpressionSyntax>().Single();
        var operation = compilation.GetSemanticModel(tree).GetOperation(call, token);

        var requiresPositionalArguments = ArgumentConventions.RequiresPositionalArguments(operation, compilation);

        requiresPositionalArguments.ShouldBe(expected);
    }
}
