using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace PANiXiDA.Core.Analyzers;

/// <summary>Enforces shared Core C# conventions in authored source files.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CoreAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor NameArgument = Rule(Conventions.NamedArgument,
        "Name ambiguous arguments", "Name this argument when passing a literal null, default, boolean or three or more arguments");
    private static readonly DiagnosticDescriptor UseUtc = Rule(Conventions.CurrentTime,
        "Use a UTC time provider", "Use TimeProvider.GetUtcNow() instead of '{0}'. Direct UtcNow is only allowed in explicit constructors");
    private static readonly DiagnosticDescriptor AvoidSentinel = Rule(Conventions.Sentinel,
        "Avoid cancellation token sentinels", "Pass a real CancellationToken instead of '{0}' and require callers to supply it explicitly");
    private static readonly DiagnosticDescriptor UseToken = Rule(Conventions.Unused,
        "Use cancellation token parameters", "Use cancellation token '{0}' or remove the unused parameter");
    private static readonly DiagnosticDescriptor ForwardToken = Rule(Conventions.Forward,
        "Forward available cancellation tokens", "Pass an available CancellationToken explicitly to '{0}' for parameter(s) {1}");
    private static readonly DiagnosticDescriptor RequireToken = Rule(Conventions.Missing,
        "Propagate cancellation from the entry point", "Receive a CancellationToken from the entry point and forward it to '{0}' for parameter(s) {1}");

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        [NameArgument, UseUtc, AvoidSentinel, UseToken, ForwardToken, RequireToken];

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var sources = new AuthorSources(start.Options.AnalyzerConfigOptionsProvider.GlobalOptions);
            start.RegisterSyntaxNodeAction(node => Analyze(node, sources.For(node.Node.SyntaxTree)),
                SyntaxKind.ArgumentList, SyntaxKind.IdentifierName, SyntaxKind.InvocationExpression,
                SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression,
                SyntaxKind.ThisConstructorInitializer, SyntaxKind.BaseConstructorInitializer,
                SyntaxKind.Parameter, SyntaxKind.DefaultExpression, SyntaxKind.DefaultLiteralExpression);
        });
    }

    private static DiagnosticDescriptor Rule(string id, string title, string message) =>
        new(id, title, message, "PCore", DiagnosticSeverity.Error, isEnabledByDefault: true);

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
                    AnalyzeArguments(context, arguments);
                }

                break;
            case IdentifierNameSyntax identifier:
                AnalyzeProperty(context, identifier, scope);
                break;
            case ParameterSyntax parameter:
                AnalyzeParameter(context, parameter);
                break;
            case DefaultExpressionSyntax or LiteralExpressionSyntax:
                var expression = (ExpressionSyntax)context.Node;
                var info = context.SemanticModel.GetTypeInfo(expression, context.CancellationToken);
                if (Conventions.IsToken(info.ConvertedType) || Conventions.IsToken(info.Type))
                {
                    context.ReportDiagnostic(Diagnostic.Create(AvoidSentinel, expression.GetLocation(), expression));
                }

                break;
            default:
                AnalyzeCall(context, scope);
                break;
        }
    }

    private static void AnalyzeArguments(SyntaxNodeAnalysisContext context, ArgumentListSyntax list)
    {
        if (list.Parent is InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } })
        {
            return;
        }

        var unnamed = list.Arguments.Where(arg => arg.NameColon is null &&
            (list.Arguments.Count >= 3 || IsAmbiguous(arg.Expression))).ToArray();
        if (unnamed.Length == 0)
        {
            return;
        }

        var info = context.SemanticModel.GetSymbolInfo(list.Parent!, context.CancellationToken);
        var method = info.Symbol as IMethodSymbol ??
            (info.CandidateSymbols.Length == 1 ? info.CandidateSymbols[0] as IMethodSymbol : null);
        if (context.SemanticModel.GetOperation(list.Parent!, context.CancellationToken) is IFunctionPointerInvocationOperation ||
            method?.ContainingType is { SpecialType: SpecialType.System_String } ||
            method?.Parameters.Any(parameter => parameter.IsParams) == true)
        {
            return;
        }

        foreach (var argument in unnamed)
        {
            context.ReportDiagnostic(Diagnostic.Create(NameArgument, argument.GetLocation()));
        }
    }

    private static bool IsAmbiguous(ExpressionSyntax expression) => expression switch
    {
        ParenthesizedExpressionSyntax parentheses => IsAmbiguous(parentheses.Expression),
        CastExpressionSyntax cast => IsAmbiguous(cast.Expression),
        PostfixUnaryExpressionSyntax postfix when postfix.IsKind(SyntaxKind.SuppressNullableWarningExpression)
            => IsAmbiguous(postfix.Operand),
        _ => expression.Kind() is SyntaxKind.NullLiteralExpression or SyntaxKind.DefaultLiteralExpression
            or SyntaxKind.DefaultExpression or SyntaxKind.TrueLiteralExpression or SyntaxKind.FalseLiteralExpression
    };

    private static void AnalyzeProperty(SyntaxNodeAnalysisContext context, IdentifierNameSyntax identifier, SourceScope scope)
    {
        if (identifier.Identifier.ValueText is not ("None" or "Now" or "Today" or "UtcNow") ||
            context.SemanticModel.GetSymbolInfo(identifier, context.CancellationToken).Symbol is not IPropertySymbol { IsStatic: true } property)
        {
            return;
        }

        ExpressionSyntax access = identifier.Parent is MemberAccessExpressionSyntax member && member.Name == identifier
            ? member : identifier;
        if (property.Name == "None" && Conventions.IsToken(property.ContainingType))
        {
            context.ReportDiagnostic(Diagnostic.Create(AvoidSentinel, access.GetLocation(), access));
        }
        else if (scope == SourceScope.Production &&
                 property.ContainingType.ToDisplayString() is "System.DateTime" or "System.DateTimeOffset" &&
                 !(property.Name == "UtcNow" && IsDirectConstructorRead(identifier)))
        {
            context.ReportDiagnostic(Diagnostic.Create(UseUtc, access.GetLocation(), access));
        }
    }

    private static bool IsDirectConstructorRead(IdentifierNameSyntax identifier) =>
        identifier.Ancestors().FirstOrDefault(node => node is BaseMethodDeclarationSyntax
            or LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax) is ConstructorDeclarationSyntax;

    private static void AnalyzeCall(SyntaxNodeAnalysisContext context, SourceScope scope)
    {
        var invocation = context.Node;
        var (method, arguments) = Conventions.GetCall(context.SemanticModel.GetOperation(invocation, context.CancellationToken));
        if (method is null)
        {
            return;
        }

        if (scope == SourceScope.Production && method.Name == "GetLocalNow" &&
            method.ContainingType.ToDisplayString() == "System.TimeProvider")
        {
            context.ReportDiagnostic(Diagnostic.Create(UseUtc, invocation.GetLocation(), invocation));
        }

        var missing = Conventions.OmittedTokens(method, arguments).Select(parameter => parameter.Name).ToArray();
        if (missing.Length == 0)
        {
            return;
        }

        var available = Conventions.TokensInScope(context.SemanticModel, invocation.SpanStart).Any();
        if (available || scope == SourceScope.Production)
        {
            context.ReportDiagnostic(Diagnostic.Create(available ? ForwardToken : RequireToken,
                invocation.GetLocation(), method.MethodKind == MethodKind.Constructor ? method.ContainingType.Name : method.Name,
                string.Join(", ", missing)));
        }
    }

    private static void AnalyzeParameter(SyntaxNodeAnalysisContext context, ParameterSyntax syntax)
    {
        var model = context.SemanticModel;
        var token = context.CancellationToken;
        if (model.GetDeclaredSymbol(syntax, token) is not IParameterSymbol parameter ||
            !Conventions.IsToken(parameter.Type) ||
            parameter.ContainingSymbol is not IMethodSymbol method || HasFixedSignature(method))
        {
            return;
        }

        var callable = syntax.Parent is ParameterListSyntax list ? list.Parent : syntax.Parent;
        if (callable is BaseMethodDeclarationSyntax { Body: not null } or BaseMethodDeclarationSyntax { ExpressionBody: not null }
            or LocalFunctionStatementSyntax { Body: not null } or LocalFunctionStatementSyntax { ExpressionBody: not null }
            or AnonymousFunctionExpressionSyntax &&
            !callable.DescendantNodes().OfType<IdentifierNameSyntax>().Any(identifier =>
                identifier.Identifier.ValueText == parameter.Name &&
                SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(identifier, token).Symbol, parameter)))
        {
            context.ReportDiagnostic(Diagnostic.Create(UseToken, syntax.Identifier.GetLocation(), parameter.Name));
        }
    }

    private static bool HasFixedSignature(IMethodSymbol method) =>
        method.IsOverride || !method.ExplicitInterfaceImplementations.IsEmpty ||
        method.ContainingType.AllInterfaces.SelectMany(type => type.GetMembers(method.Name)).Any(member =>
            SymbolEqualityComparer.Default.Equals(method.ContainingType.FindImplementationForInterfaceMember(member), method));
}
