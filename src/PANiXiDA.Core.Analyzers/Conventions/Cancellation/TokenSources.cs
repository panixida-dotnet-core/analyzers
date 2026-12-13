using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

using PANiXiDA.Core.Analyzers.Shared.Cancellation;

namespace PANiXiDA.Core.Analyzers.Conventions.Cancellation;

internal static class TokenSources
{
    private const string SourceType = "System.Threading.CancellationTokenSource";
    private const string RequestAborted = "Microsoft.AspNetCore.Http.HttpContext.RequestAborted";
    private const string ConnectionAborted = "Microsoft.AspNetCore.SignalR.HubCallerContext.ConnectionAborted";
    private const string ServerCancellation = "OpenIddict.Server.OpenIddictServerEvents.BaseContext.CancellationToken";
    private const string SourceToken = SourceType + "." + nameof(CancellationTokenSource.Token);

    internal static bool IsInput(ITypeSymbol? type) =>
        CancellationTokenFacts.IsToken(type) || type is INamedTypeSymbol named && named.WithNullableAnnotation(NullableAnnotation.None).ToDisplayString() == SourceType;

    internal static bool IsLink(IMethodSymbol method) =>
        method.Name == nameof(CancellationTokenSource.CreateLinkedTokenSource) &&
        method.ContainingType.ToDisplayString() == SourceType;

    internal static bool IsIncoming(IPropertyReferenceOperation access, Func<IOperation, bool> isIncoming)
    {
        var property = access.Property;
        while (property.OverriddenProperty is { } original)
        {
            property = original;
        }

        return property.ToDisplayString() switch
        {
            RequestAborted or ConnectionAborted or ServerCancellation => true,
            SourceToken => isIncoming(access.Instance!),
            _ => false
        };
    }

    internal static bool LinksCaller(IInvocationOperation call, Func<IOperation, bool> isIncoming) =>
        call.Arguments.Any(argument => IsLinkedInput(argument.Value, isIncoming));

    private static bool IsLinkedInput(IOperation value, Func<IOperation, bool> isIncoming) =>
        value switch
        {
            IConversionOperation { OperatorMethod: null } conversion => IsLinkedInput(conversion.Operand, isIncoming),
            ICollectionExpressionOperation collection => collection.Elements.Any(isIncoming),
            IArrayCreationOperation { Initializer: { } initializer } => initializer.ElementValues.Any(isIncoming),
            _ => isIncoming(value)
        };
}
