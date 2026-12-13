using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace PANiXiDA.Core.Analyzers.Conventions.Cancellation;

internal static class TokenHelpers
{
    internal static bool AllReturnsIncoming(IInvocationOperation call, Func<IOperation, bool> isIncoming,
        CancellationToken cancellationToken)
    {
        var reference = call.TargetMethod.DeclaringSyntaxReferences.FirstOrDefault();
        if (reference is null || !call.SemanticModel!.Compilation.ContainsSyntaxTree(reference.SyntaxTree))
        {
            return false;
        }

        var model = call.SemanticModel!;
        if (reference.SyntaxTree != model.SyntaxTree)
        {
            model = model.Compilation.GetSemanticModel(reference.SyntaxTree);
        }

        var body = model.GetOperation(reference.GetSyntax(cancellationToken), cancellationToken);
        var returns = Returns(body).ToArray();
        return returns.Length != 0 && returns.All(isIncoming);
    }

    private static IEnumerable<IOperation> Returns(IOperation? body)
    {
        if (body is null)
        {
            yield break;
        }

        foreach (var child in body.ChildOperations)
        {
            if (child is IReturnOperation { ReturnedValue: { } value })
            {
                yield return value;
            }
            else if (child is not (ILocalFunctionOperation or IAnonymousFunctionOperation))
            {
                foreach (var result in Returns(child))
                {
                    yield return result;
                }
            }
        }
    }
}
