using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

using PANiXiDA.Core.Analyzers.Sources;

namespace PANiXiDA.Core.Analyzers.Conventions.Options;

/// <summary>Checks startup validation of external options in production documents marked as generated.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class GeneratedOptionsRegistrationAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [CoreRules.OptionsStartup];

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var scope = new AuthorSources(start.Options.AnalyzerConfigOptionsProvider.GlobalOptions);
            var contracts = new OptionsContracts(start.Compilation);
            start.RegisterOperationAction(operationContext =>
            {
                if (!operationContext.IsGeneratedCode || scope.For(operationContext.Operation.Syntax.SyntaxTree) != SourceScope.Production)
                {
                    return;
                }

                var call = (IInvocationOperation)operationContext.Operation;
                var assembly = operationContext.Compilation.Assembly;
                if (contracts.RegisteredOptions(call.TargetMethod) is { } options &&
                    OptionsTypes.IsExternalRegistration(options, assembly) &&
                    !OptionsRegistrations.HasStartupValidation(contracts, call))
                {
                    operationContext.ReportDiagnostic(OptionsAnalysis.MissingStartupValidation(
                        call.Syntax.GetLocation(), options, assembly));
                }
            }, OperationKind.Invocation);
        });
    }
}
