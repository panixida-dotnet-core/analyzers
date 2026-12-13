using System.Collections.Immutable;
using System.Runtime.CompilerServices;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace PANiXiDA.Core.Analyzers.Conventions.AsyncSafety;

internal sealed class BlockingAsyncCalls
{
    private const string TaskExtensionsAssembly = "System.Threading.Tasks.Extensions";

    private static readonly ImmutableArray<byte> TaskExtensionsPublicKeyToken =
        [0xcc, 0x7b, 0x13, 0xff, 0xcd, 0x2d, 0xdd, 0x51];

    private readonly HashSet<ISymbol> members = new(SymbolEqualityComparer.Default);

    internal BlockingAsyncCalls(Compilation compilation)
    {
        AddMembers(typeof(Task), nameof(Task.Wait));
        AddMembers(typeof(Task<>), nameof(Task<int>.Result));
        AddMembers(typeof(ValueTask<>), nameof(ValueTask<int>.Result));
        AddAwaiter(typeof(TaskAwaiter));
        AddAwaiter(typeof(TaskAwaiter<>));
        AddAwaiter(typeof(ValueTaskAwaiter));
        AddAwaiter(typeof(ValueTaskAwaiter<>));
        AddAwaiter(typeof(ConfiguredTaskAwaitable.ConfiguredTaskAwaiter));
        AddAwaiter(typeof(ConfiguredTaskAwaitable<>.ConfiguredTaskAwaiter));
        AddAwaiter(typeof(ConfiguredValueTaskAwaitable.ConfiguredValueTaskAwaiter));
        AddAwaiter(typeof(ConfiguredValueTaskAwaitable<>.ConfiguredValueTaskAwaiter));

        void AddAwaiter(Type type) => AddMembers(type, nameof(TaskAwaiter.GetResult));

        void AddMembers(Type type, string name)
        {
            foreach (var symbol in compilation.GetTypesByMetadataName(type.FullName!))
            {
                var assembly = symbol.ContainingAssembly;
                if (SymbolEqualityComparer.Default.Equals(assembly, compilation.ObjectType.ContainingAssembly) ||
                    assembly.Identity.Name == TaskExtensionsAssembly &&
                    assembly.Identity.PublicKeyToken.SequenceEqual(TaskExtensionsPublicKeyToken))
                {
                    members.UnionWith(symbol.GetMembers(name));
                }
            }
        }
    }

    internal void Analyze(OperationAnalysisContext context)
    {
        var operation = context.Operation;
        ISymbol member = operation is IInvocationOperation call
            ? call.TargetMethod
            : ((IPropertyReferenceOperation)operation).Property;
        if (members.Contains(member.OriginalDefinition) && !IsNameOnly(operation))
        {
            context.ReportDiagnostic(Diagnostic.Create(CoreRules.BlockingAsyncCall, operation.Syntax.GetLocation(), member.Name));
        }
    }

    private static bool IsNameOnly(IOperation operation)
    {
        for (var parent = operation.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is INameOfOperation)
            {
                return true;
            }
        }

        return false;
    }
}
