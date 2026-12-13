using System.Collections.Immutable;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace PANiXiDA.Core.Analyzers.Shared.Cancellation;

internal static class CancellationTokenFacts
{
    private const string TokenType = "System.Threading.CancellationToken";

    internal static bool IsToken(ITypeSymbol? type) =>
        type is INamedTypeSymbol { Name: nameof(CancellationToken), Arity: 0 } &&
        type.ToDisplayString() == TokenType;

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
