using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

using PANiXiDA.Core.Analyzers.Sources;

namespace PANiXiDA.Core.Analyzers.Conventions.Testing;

/// <summary>Checks opted-in xUnit tests in compiled test documents.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class XunitTestAnalyzer : DiagnosticAnalyzer
{
    private const string EnabledOption = "panixida_xunit_conventions";

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        [CoreRules.TestDisplayName, CoreRules.TestDescription, CoreRules.TestMethodName, CoreRules.TestBody];

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var options = start.Options.AnalyzerConfigOptionsProvider;
            var sources = new AuthorSources(options.GlobalOptions);
            var attributes = new XunitAttributes(start.Compilation);
            start.RegisterSyntaxNodeAction(node =>
            {
                var method = (MethodDeclarationSyntax)node.Node;
                var tree = method.SyntaxTree;
                if (options.GetOptions(tree).TryGetValue(EnabledOption, out var enabled) &&
                    bool.TryParse(enabled, out var active) && active &&
                    sources.IsTestDocument(tree.FilePath) &&
                    attributes.Find(method, node.SemanticModel, node.CancellationToken) is { } attribute)
                {
                    Analyze(node, method, attribute);
                }
            }, SyntaxKind.MethodDeclaration);
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context, MethodDeclarationSyntax method, AttributeSyntax attribute)
    {
        var name = method.Identifier.ValueText;
        var displayName = XunitAttributes.DisplayName(attribute);
        if (string.IsNullOrWhiteSpace(displayName))
        {
            context.ReportDiagnostic(Diagnostic.Create(CoreRules.TestDisplayName, attribute.GetLocation()));
        }

        if (displayName is not null && !TestNames.MatchesDescription(displayName, name, out var condition))
        {
            context.ReportDiagnostic(Diagnostic.Create(CoreRules.TestDescription, attribute.GetLocation(), condition));
        }

        if (!TestNames.IsValid(name))
        {
            context.ReportDiagnostic(Diagnostic.Create(CoreRules.TestMethodName, method.Identifier.GetLocation()));
        }

        if (!TestSections.HasFinalAssertion(method.Body, context.CancellationToken))
        {
            context.ReportDiagnostic(Diagnostic.Create(CoreRules.TestBody, method.Identifier.GetLocation()));
        }
    }
}
