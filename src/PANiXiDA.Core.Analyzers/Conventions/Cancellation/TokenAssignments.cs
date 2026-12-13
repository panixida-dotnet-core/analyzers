using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace PANiXiDA.Core.Analyzers.Conventions.Cancellation;

internal static class TokenAssignments
{
    internal static bool AllIncoming(IOperation reference, ISymbol symbol, bool input,
        Func<IOperation, bool> isIncoming, CancellationToken cancellationToken)
    {
        var root = reference;
        while (root.Parent is { } parent)
        {
            root = parent;
        }

        var writes = new Dictionary<SyntaxNode, IOperation>();
        IVariableDeclaratorOperation? declaration = null;
        foreach (var operation in root.DescendantsAndSelf())
        {
            switch (operation)
            {
                case IVariableDeclaratorOperation variable when Matches(variable.Symbol, symbol):
                    declaration = variable;
                    break;
                case ICoalesceAssignmentOperation fallback when References(fallback.Target, symbol):
                    writes[fallback.Syntax] = fallback.Value;
                    break;
                case ISimpleAssignmentOperation assignment when References(assignment.Target, symbol):
                    writes[assignment.Syntax] = assignment.Value;
                    break;
                case IArgumentOperation { Parameter.RefKind: RefKind.Out or RefKind.Ref } argument
                    when argument.Value != reference && References(argument.Value, symbol):
                case IDeconstructionAssignmentOperation tuple when tuple.Target.DescendantsAndSelf().Any(item => References(item, symbol)):
                case IOperation { Syntax.Parent: RefExpressionSyntax } when References(operation, symbol):
                    return false;
            }
        }

        if (writes.Count == 0)
        {
            return declaration?.Initializer is { } initial ? isIncoming(initial.Value) : input;
        }

        if (declaration is { Initializer: { } initializer })
        {
            writes.Add(declaration.Syntax, initializer.Value);
        }

        return TokenControlFlow.Check(reference, root, writes, input || declaration?.Syntax is VariableDeclaratorSyntax, isIncoming, cancellationToken);
    }

    private static bool References(IOperation operation, ISymbol symbol) =>
        operation switch
        {
            IParameterReferenceOperation parameter => Matches(parameter.Parameter, symbol),
            ILocalReferenceOperation local => Matches(local.Local, symbol),
            _ => false
        };

    private static bool Matches(ISymbol candidate, ISymbol symbol) =>
        SymbolEqualityComparer.Default.Equals(candidate, symbol);
}
