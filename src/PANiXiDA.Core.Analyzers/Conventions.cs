using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace PANiXiDA.Core.Analyzers;

internal static class Conventions
{
    internal const string NamedArgument = "PCORE001";
    internal const string CurrentTime = "PCORE002";
    internal const string Sentinel = "PCORE003";
    internal const string Unused = "PCORE004";
    internal const string Forward = "PCORE005";
    internal const string Missing = "PCORE006";

    internal static bool IsToken(ITypeSymbol? type) =>
        type is INamedTypeSymbol { Name: "CancellationToken", Arity: 0 } &&
        type.ToDisplayString() == "System.Threading.CancellationToken";

    internal static IEnumerable<ISymbol> TokensInScope(SemanticModel model, int position) =>
        model.LookupSymbols(position).Where(symbol => IsToken(symbol switch
        {
            ILocalSymbol local => local.Type,
            IParameterSymbol parameter => parameter.Type,
            IPropertySymbol property => property.Type,
            IFieldSymbol field => field.Type,
            _ => null
        }));

    internal static (IMethodSymbol? Method, ImmutableArray<IArgumentOperation> Arguments) GetCall(IOperation? operation) =>
        operation switch
        {
            IInvocationOperation call => (call.TargetMethod, call.Arguments),
            IObjectCreationOperation creation => (creation.Constructor, creation.Arguments),
            _ => (null, [])
        };

    internal static IEnumerable<IParameterSymbol> OmittedTokens(IMethodSymbol method, ImmutableArray<IArgumentOperation> arguments) =>
        method.Parameters.Where(parameter => IsToken(parameter.Type) &&
            !arguments.Any(argument => argument.ArgumentKind == ArgumentKind.Explicit &&
                SymbolEqualityComparer.Default.Equals(argument.Parameter, parameter)));
}
