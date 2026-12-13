using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

using PANiXiDA.Core.Analyzers.Conventions.Arguments;
using PANiXiDA.Core.Analyzers.Conventions.AsyncSafety;
using PANiXiDA.Core.Analyzers.Conventions.Cancellation;
using PANiXiDA.Core.Analyzers.Conventions.Options;
using PANiXiDA.Core.Analyzers.Conventions.Time;
using PANiXiDA.Core.Analyzers.Shared.Cancellation;
using PANiXiDA.Core.Analyzers.Sources;

namespace PANiXiDA.Core.Analyzers.Conventions;

/// <summary>Enforces shared Core C# conventions in authored source files.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CoreAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => CoreRules.All;

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var sources = new AuthorSources(start.Options.AnalyzerConfigOptionsProvider.GlobalOptions);
            OptionsAnalysis.Register(start, sources);
            var blockingCalls = new BlockingAsyncCalls(start.Compilation);
            start.RegisterOperationAction(context =>
            {
                if (sources.For(context.Operation.Syntax.SyntaxTree) == SourceScope.Production)
                {
                    blockingCalls.Analyze(context);
                }
            }, OperationKind.Invocation, OperationKind.PropertyReference);
            start.RegisterSyntaxNodeAction(node =>
            {
                if (sources.For(node.Node.SyntaxTree) == SourceScope.Production)
                {
                    AsyncVoidCallables.Analyze(node);
                }
            }, SyntaxKind.MethodDeclaration, SyntaxKind.LocalFunctionStatement, SyntaxKind.SimpleLambdaExpression,
                SyntaxKind.ParenthesizedLambdaExpression, SyntaxKind.AnonymousMethodExpression);
            start.RegisterSyntaxNodeAction(node => Analyze(node, sources.For(node.Node.SyntaxTree)),
                SyntaxKind.ArgumentList, SyntaxKind.IdentifierName, SyntaxKind.InvocationExpression,
                SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression,
                SyntaxKind.ThisConstructorInitializer, SyntaxKind.BaseConstructorInitializer,
                SyntaxKind.Parameter, SyntaxKind.DefaultExpression, SyntaxKind.DefaultLiteralExpression);
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext context, SourceScope scope)
    {
        if (scope == SourceScope.Excluded)
        {
            return;
        }

        switch (context.Node)
        {
            case ArgumentListSyntax arguments:
                if (scope == SourceScope.Production)
                {
                    NamedArguments.Analyze(context, arguments);
                }

                break;
            case IdentifierNameSyntax identifier when identifier.Identifier.ValueText == nameof(CancellationToken.None):
                CancellationTokenSentinels.AnalyzeNone(context, identifier);
                break;
            case IdentifierNameSyntax identifier:
                if (scope == SourceScope.Production)
                {
                    CurrentTime.AnalyzeProperty(context, identifier);
                }

                break;
            case ParameterSyntax parameter:
                CancellationTokenParameters.Analyze(context, parameter);
                break;
            case DefaultExpressionSyntax or LiteralExpressionSyntax:
                CancellationTokenSentinels.AnalyzeDefault(context, (ExpressionSyntax)context.Node);
                break;
            default:
                AnalyzeCall(context, scope);
                break;
        }
    }

    private static void AnalyzeCall(SyntaxNodeAnalysisContext context, SourceScope scope)
    {
        var operation = context.SemanticModel.GetOperation(context.Node, context.CancellationToken);
        var (method, arguments) = CancellationTokenFacts.GetCall(operation);
        if (method is null)
        {
            return;
        }

        if (scope == SourceScope.Production)
        {
            CurrentTime.AnalyzeCall(context, method);
        }

        CancellationTokenForwarding.Analyze(context, scope, method, arguments);
    }
}
