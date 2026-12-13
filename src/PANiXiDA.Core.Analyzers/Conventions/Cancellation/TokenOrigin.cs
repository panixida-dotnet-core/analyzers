using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

using PANiXiDA.Core.Analyzers.Shared.Cancellation;

namespace PANiXiDA.Core.Analyzers.Conventions.Cancellation;

internal sealed class TokenOrigin(CancellationToken cancellationToken)
{
    private const int MaxOperations = 256;

    private readonly Dictionary<ISymbol, bool> inputs = new(SymbolEqualityComparer.Default);
    private readonly HashSet<ISymbol> activeHelpers = new(SymbolEqualityComparer.Default);
    private int remaining = MaxOperations;

    internal static bool IsForwarded(IOperation value, CancellationToken cancellationToken) =>
        value is IDefaultValueOperation || value is IPropertyReferenceOperation { Property.Name: nameof(CancellationToken.None) } sentinel &&
            CancellationTokenFacts.IsToken(sentinel.Property.ContainingType) ||
        new TokenOrigin(cancellationToken).IsIncoming(value);

    private bool IsIncoming(IOperation operation)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (--remaining < 0)
        {
            return false;
        }

        return operation switch
        {
            IParameterReferenceOperation parameter => FromReference(parameter, parameter.Parameter),
            ILocalReferenceOperation local => FromReference(local, local.Local),
            IPropertyReferenceOperation property => TokenSources.IsIncoming(property, IsIncoming),
            IInvocationOperation call => TokenSources.IsLink(call.TargetMethod)
                ? TokenSources.LinksCaller(call, IsIncoming) : FromHelper(call),
            IConversionOperation { OperatorMethod: null } conversion => IsIncoming(conversion.Operand),
            ICoalesceOperation coalesce => IsIncoming(coalesce.Value) && IsIncomingBranch(coalesce.WhenNull),
            ICoalesceAssignmentOperation fallback => IsIncoming(fallback.Target) && IsIncoming(fallback.Value),
            IConditionalOperation conditional => IsIncomingBranch(conditional.WhenTrue) && IsIncomingBranch(conditional.WhenFalse!),
            ISwitchExpressionOperation selection => selection.Arms.All(arm => IsIncomingBranch(arm.Value)),
            ISimpleAssignmentOperation assignment => IsIncoming(assignment.Value),
            _ => false
        };
    }

    private bool IsIncomingBranch(IOperation branch) =>
        branch is IConversionOperation { Operand: IThrowOperation } || IsIncoming(branch);

    private bool FromReference(IOperation reference, ISymbol symbol)
    {
        var input = symbol is IParameterSymbol { RefKind: not RefKind.Out } &&
            (inputs.TryGetValue(symbol, out var supplied) ? supplied : TokenSources.IsInput(reference.Type));
        return TokenAssignments.AllIncoming(reference, symbol, input, IsIncoming, cancellationToken);
    }

    private bool FromHelper(IInvocationOperation call)
    {
        var method = (call.TargetMethod.PartialImplementationPart ?? call.TargetMethod).OriginalDefinition;
        if (call.IsVirtual || activeHelpers.Contains(method))
        {
            return false;
        }

        var arguments = call.Arguments.Where(argument => TokenSources.IsInput(argument.Parameter?.Type))
            .ToDictionary(argument => argument.Parameter!.Ordinal, argument => IsIncoming(argument.Value));
        activeHelpers.Add(method);
        foreach (var parameter in method.Parameters)
        {
            arguments.TryGetValue(parameter.Ordinal, out var incoming);
            inputs[parameter] = incoming;
        }

        var result = TokenHelpers.AllReturnsIncoming(method, call.SemanticModel!, IsIncoming, cancellationToken);
        activeHelpers.Remove(method);
        foreach (var parameter in method.Parameters)
        {
            inputs.Remove(parameter);
        }

        return result;
    }
}
