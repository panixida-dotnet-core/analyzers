using System.Collections.Concurrent;
using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

using PANiXiDA.Core.Analyzers.Sources;

namespace PANiXiDA.Core.Analyzers.Conventions.Ordering;

/// <summary>Checks cancellation token positions and the order of members in authored declarations.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class OrderingAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        [CoreRules.TokenParameterOrder, CoreRules.TokenArgumentOrder, CoreRules.MemberOrder];

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var sources = new AuthorSources(start.Options.AnalyzerConfigOptionsProvider.GlobalOptions);
            var documents = new ConcurrentDictionary<SyntaxTree, bool>();
            Func<SyntaxTree, bool> isAuthorDocument = sources.IsAuthorDocument;
            start.RegisterSyntaxNodeAction(node =>
            {
                if (!documents.GetOrAdd(node.Node.SyntaxTree, isAuthorDocument))
                {
                    return;
                }

                switch (node.Node)
                {
                    case ParameterSyntax parameter:
                        CancellationTokenOrder.AnalyzeParameter(node, parameter);
                        break;
                    case ArgumentListSyntax arguments:
                        CancellationTokenOrder.AnalyzeArguments(node, arguments);
                        break;
                    default:
                        MemberOrder.Analyze(node, (TypeDeclarationSyntax)node.Node);
                        break;
                }
            }, SyntaxKind.Parameter, SyntaxKind.ArgumentList, SyntaxKind.ClassDeclaration,
                SyntaxKind.StructDeclaration, SyntaxKind.InterfaceDeclaration, SyntaxKind.RecordDeclaration,
                SyntaxKind.RecordStructDeclaration, SyntaxKind.ExtensionBlockDeclaration);
        });
    }
}
