using System.Collections.Concurrent;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

using PANiXiDA.Core.Analyzers.Sources;

namespace PANiXiDA.Core.Analyzers.Conventions.Options;

internal sealed class OptionsAnalysis
{
    private const string ExposeOptions =
        "make the options type and its containing types accessible to a top-level validator in a separate file";
    private const string RegisterDefault = "register the default options with AddOptions<TOptions>()";
    private const string ValidateBuilder = "call ValidateOnStart() on this AddOptions builder";

    private readonly OptionsDeclarations declarations = new();
    private readonly ConcurrentBag<SyntaxTree> sources = [];
    private readonly OptionsContracts contracts;
    private readonly OptionsRegistrations registrations;
    private readonly AuthorSources scope;

    private OptionsAnalysis(Compilation compilation, AuthorSources scope)
    {
        contracts = new OptionsContracts(compilation);
        registrations = new OptionsRegistrations(contracts);
        this.scope = scope;
    }

    internal static void Register(CompilationStartAnalysisContext start, AuthorSources scope)
    {
        var analysis = new OptionsAnalysis(start.Compilation, scope);
        start.RegisterSyntaxTreeAction(context =>
        {
            if (scope.For(context.Tree) == SourceScope.Production)
            {
                analysis.sources.Add(context.Tree);
            }
        });
        start.RegisterSyntaxNodeAction(context =>
        {
            if (scope.For(context.Node.SyntaxTree) == SourceScope.Production)
            {
                analysis.declarations.Collect(context);
            }
        }, SyntaxKind.ClassDeclaration, SyntaxKind.RecordDeclaration, SyntaxKind.StructDeclaration,
            SyntaxKind.RecordStructDeclaration, SyntaxKind.InterfaceDeclaration, SyntaxKind.EnumDeclaration);
        start.RegisterOperationAction(context =>
        {
            if (scope.For(context.Operation.Syntax.SyntaxTree) == SourceScope.Production)
            {
                analysis.registrations.Collect((IInvocationOperation)context.Operation);
            }
        }, OperationKind.Invocation);
        start.RegisterCompilationEndAction(analysis.Analyze);
    }

    internal static Diagnostic MissingStartupValidation(Location call, INamedTypeSymbol options, IAssemblySymbol assembly) =>
        Diagnostic.Create(CoreRules.OptionsStartup, call, options, assembly.Name, ValidateBuilder);

    private void Analyze(CompilationAnalysisContext context)
    {
        var anchor = sources.OrderBy(tree => tree.FilePath, StringComparer.Ordinal).FirstOrDefault();
        if (anchor is null && !scope.IsProductionProject)
        {
            return;
        }

        var compilation = context.Compilation;
        foreach (var (options, call) in registrations.Unvalidated)
        {
            if (SymbolEqualityComparer.Default.Equals(options.ContainingAssembly, compilation.Assembly) &&
                !declarations.Contains(options))
            {
                continue;
            }

            context.ReportDiagnostic(MissingStartupValidation(call, options, compilation.Assembly));
        }

        var application = compilation.Assembly.Name.EndsWith(OptionsTypes.Application, StringComparison.Ordinal);
        foreach (var options in declarations.Options)
        {
            var location = declarations.First(options);
            if (!OptionsDeclarations.IsDedicated(declarations.MatchingFile(options), options))
            {
                context.ReportDiagnostic(Diagnostic.Create(CoreRules.OptionsDirectory, location, options.Name,
                    OptionsTypes.DirectoryName(options)));
            }

            if (!application)
            {
                CheckRegistration(context, options, location, fromApplication: false);
            }
        }

        if (application)
        {
            CheckApplicationAccessibility(context);
        }

        foreach (var options in OptionsTypes.FromApplication(compilation, context.CancellationToken))
        {
            if (anchor is not null)
            {
                CheckRegistration(context, options, Location.Create(anchor, default), fromApplication: true);
            }
            else if (ApplicationOptionsValidatorScope.CountNamesakes(compilation.Assembly, options) is not 1 and var count)
            {
                ReportNamesakeCount(context, options, Location.None, count);
            }
        }
    }

    private void CheckApplicationAccessibility(CompilationAnalysisContext context)
    {
        var compilation = context.Compilation;
        var infrastructure = ApplicationOptionsValidatorScope.RegistrationAssembly(compilation.Assembly.Name);
        var inaccessible = OptionsTypes.InAssembly(compilation.Assembly, context.CancellationToken)
            .Where(options => !ApplicationOptionsValidatorScope.IsAccessible(compilation, options, infrastructure));
        foreach (var options in inaccessible)
        {
            var location = declarations.Contains(options) ? declarations.First(options) : Location.None;
            context.ReportDiagnostic(Diagnostic.Create(CoreRules.OptionsValidator, location, options,
                infrastructure, ExposeOptions));
        }
    }

    private static void ReportNamesakeCount(CompilationAnalysisContext context, INamedTypeSymbol options,
        Location location, int count) =>
        context.ReportDiagnostic(Diagnostic.Create(CoreRules.OptionsValidator, location, options,
            context.Compilation.Assembly.Name, $"declare exactly one top-level '{options.Name}{OptionsTypes.ValidatorSuffix}' " +
                $"in the expected namespaces (found {count})"));

    private void CheckRegistration(CompilationAnalysisContext context, INamedTypeSymbol options, Location location,
        bool fromApplication)
    {
        var validators = declarations.Validators(options, fromApplication)
            .Where(candidate => contracts.Validates(candidate, options)).ToArray();
        var assembly = context.Compilation.Assembly.Name;
        if (!OptionsTypes.AccessibleToValidator(options, context.Compilation))
        {
            context.ReportDiagnostic(Diagnostic.Create(CoreRules.OptionsValidator, location, options, assembly, ExposeOptions));
        }
        else if (fromApplication && ApplicationOptionsValidatorScope.CountNamesakes(context.Compilation.Assembly, options) is > 1 and var count)
        {
            ReportNamesakeCount(context, options, location, count);
        }
        else if (validators.Length == 1)
        {
            var validator = validators[0];
            var validatorLocation = declarations.First(validator);
            CheckValidator(context, options, validator, validatorLocation, fromApplication);
            if (fromApplication)
            {
                location = validatorLocation;
            }
        }
        else
        {
            context.ReportDiagnostic(Diagnostic.Create(CoreRules.OptionsValidator, location, options, assembly,
                $"declare exactly one top-level '{options.Name}{OptionsTypes.ValidatorSuffix}' " +
                $"implementing IValidateOptions<{options}> in the expected namespace (found {validators.Length})"));
        }

        if (!registrations.HasDefault(options))
        {
            context.ReportDiagnostic(Diagnostic.Create(CoreRules.OptionsStartup, location, options, assembly, RegisterDefault));
        }
    }

    private void CheckValidator(CompilationAnalysisContext context, INamedTypeSymbol options,
        INamedTypeSymbol validator, Location location, bool fromApplication)
    {
        if (!declarations.HasExpectedLocation(validator, options, scope.ProjectPath, fromApplication))
        {
            var expected = fromApplication ? $"<Area>/Options/{OptionsTypes.DirectoryName(options)}" : "the options directory";
            Report($"declare '{validator.Name}.cs' in {expected}");
        }

        if (!registrations.HasValidator(options, validator))
        {
            Report($"register '{validator.Name}' for IValidateOptions<{options.Name}>");
        }

        void Report(string message) => context.ReportDiagnostic(Diagnostic.Create(CoreRules.OptionsValidator, location,
            options, context.Compilation.Assembly.Name, message));
    }
}
