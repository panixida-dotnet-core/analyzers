using Microsoft.CodeAnalysis;

using PANiXiDA.Core.Analyzers.Conventions;
using PANiXiDA.Core.Analyzers.Shared.Diagnostics;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions;

public sealed class CoreAnalyzerTests
{
    [Fact(DisplayName = "All Core diagnostics are enabled as errors")]
    public void SupportedDiagnostics()
    {
        var analyzer = new CoreAnalyzer();

        var rules = analyzer.SupportedDiagnostics;

        rules.Select(rule => rule.Id).ShouldBe([
            CoreDiagnosticIds.NamedArgument,
            CoreDiagnosticIds.CurrentTime,
            CoreDiagnosticIds.Sentinel,
            CoreDiagnosticIds.Unused,
            CoreDiagnosticIds.Forward,
            CoreDiagnosticIds.Missing
        ]);
        rules.ShouldAllBe(rule => rule.IsEnabledByDefault && rule.DefaultSeverity == DiagnosticSeverity.Error);
    }
}
