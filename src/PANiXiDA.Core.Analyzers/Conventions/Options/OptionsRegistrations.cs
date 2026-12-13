using System.Collections.Concurrent;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace PANiXiDA.Core.Analyzers.Conventions.Options;

internal sealed class OptionsRegistrations(OptionsContracts contracts)
{
    private const int ServiceCollectionOnly = 1;

    private readonly ConcurrentBag<(INamedTypeSymbol Service, ITypeSymbol Implementation)> validators = [];
    private readonly ConcurrentBag<(INamedTypeSymbol Options, bool IsDefault, bool Validated, Location Location)> builders = [];

    internal void Collect(IInvocationOperation call)
    {
        var method = call.TargetMethod;
        if (contracts.IsAddOptions(method) && method.TypeArguments[0] is INamedTypeSymbol options &&
            OptionsTypes.IsConfiguration(options))
        {
            builders.Add((options, method.Parameters.Length == ServiceCollectionOnly,
                HasStartupValidation(call), call.Syntax.GetLocation()));
        }
        else if (contracts.IsServiceRegistration(method) &&
            method.TypeArguments[0] is INamedTypeSymbol service && contracts.IsValidator(service))
        {
            validators.Add((service, method.TypeArguments[1]));
        }
    }

    internal bool HasValidator(INamedTypeSymbol options, INamedTypeSymbol validator) =>
        validators.Any(pair => SymbolEqualityComparer.Default.Equals(pair.Service.TypeArguments[0], options) &&
            SymbolEqualityComparer.Default.Equals(pair.Implementation, validator));

    internal bool HasDefault(INamedTypeSymbol options) =>
        builders.Any(item => item.IsDefault && SymbolEqualityComparer.Default.Equals(item.Options, options));

    internal IEnumerable<(INamedTypeSymbol Options, Location Location)> Unvalidated =>
        builders.Where(item => !item.Validated).Select(item => (item.Options, item.Location));

    private bool HasStartupValidation(IInvocationOperation registration)
    {
        for (var step = Next(registration); step is not null; step = Next(step))
        {
            if (!SymbolEqualityComparer.Default.Equals(step.Type, registration.Type))
            {
                return false;
            }

            if (contracts.IsValidateOnStart(step.TargetMethod))
            {
                return true;
            }

            if (!contracts.PreservesBuilder(step.TargetMethod))
            {
                return false;
            }
        }

        return false;
    }

    private static IInvocationOperation? Next(IInvocationOperation call) => call.Parent switch
    {
        IInvocationOperation instance => instance,
        IArgumentOperation { Parameter.Ordinal: 0, Parent: IInvocationOperation extension } => extension,
        _ => null
    };
}
