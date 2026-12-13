using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace PANiXiDA.Core.Analyzers.Conventions.Cancellation;

internal static class TokenControlFlow
{
    internal static bool Check(IOperation reference, IOperation root, Dictionary<SyntaxNode, IOperation> writes,
        bool validAtEntry, Func<IOperation, bool> isIncoming, CancellationToken cancellationToken)
    {
        var graph = ControlFlowGraph.Create(root.Syntax, root.SemanticModel!, cancellationToken)!;
        var blocks = graph.Blocks.Select(block => Operations(block).ToArray()).ToArray();
        var use = graph.Blocks.FirstOrDefault(block => blocks[block.Ordinal].Contains(reference.Syntax));
        if (use is null || writes.Keys.Except(blocks.SelectMany(block => block)).Any() ||
            graph.Blocks.Any(block => RequiresHandlerAnalysis(block, use, blocks[block.Ordinal], writes)))
        {
            return validAtEntry && writes.Values.All(isIncoming);
        }

        return ReachingAssignments(blocks, use, reference.Syntax, writes, cancellationToken)
            .All(value => value is null ? validAtEntry : isIncoming(value));
    }

    private static bool RequiresHandlerAnalysis(BasicBlock block, BasicBlock use, SyntaxNode[] operations,
        Dictionary<SyntaxNode, IOperation> writes)
    {
        for (var region = block.EnclosingRegion; region is not null; region = region.EnclosingRegion)
        {
            if (region.Kind == ControlFlowRegionKind.Catch ||
                region.Kind == ControlFlowRegionKind.Finally && (block == use || operations.Any(writes.ContainsKey)))
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<IOperation?> ReachingAssignments(SyntaxNode[][] blocks, BasicBlock use,
        SyntaxNode reference, Dictionary<SyntaxNode, IOperation> writes, CancellationToken cancellationToken)
    {
        var visited = new HashSet<BasicBlock>();
        var pending = new Stack<(BasicBlock Block, int End)>();
        pending.Push((use, Array.IndexOf(blocks[use.Ordinal], reference)));
        while (pending.Count != 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (block, end) = pending.Pop();
            var assignment = blocks[block.Ordinal].Take(end).LastOrDefault(writes.ContainsKey);
            if (assignment is not null)
            {
                yield return writes[assignment];
            }
            else if (block.Kind == BasicBlockKind.Entry)
            {
                yield return null;
            }
            else
            {
                var sources = block.Predecessors.Select(edge => edge.Source);
                foreach (var source in sources.Where(source => source.IsReachable && visited.Add(source)))
                {
                    pending.Push((source, blocks[source.Ordinal].Length));
                }
            }
        }
    }

    private static IEnumerable<SyntaxNode> Operations(BasicBlock block)
    {
        foreach (var operation in block.Operations)
        {
            foreach (var syntax in EvaluationOrder(operation))
            {
                yield return syntax;
            }
        }

        if (block.BranchValue is { } branch)
        {
            foreach (var syntax in EvaluationOrder(branch))
            {
                yield return syntax;
            }
        }
    }

    private static IEnumerable<SyntaxNode> EvaluationOrder(IOperation operation)
    {
        foreach (var child in operation.ChildOperations)
        {
            foreach (var syntax in EvaluationOrder(child))
            {
                yield return syntax;
            }
        }

        if (operation is ILocalReferenceOperation or IParameterReferenceOperation or ISimpleAssignmentOperation)
        {
            yield return operation.Syntax;
        }
    }
}
