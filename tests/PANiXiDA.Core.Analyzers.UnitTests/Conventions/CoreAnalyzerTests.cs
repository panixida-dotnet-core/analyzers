using Microsoft.CodeAnalysis;

using PANiXiDA.Core.Analyzers.Conventions;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions;

public sealed class CoreAnalyzerTests
{
    [Fact(DisplayName = "The package exposes eleven PAnalyzers diagnostics enabled as errors")]
    public void SupportedDiagnostics()
    {
        var analyzer = new CoreAnalyzer();

        var rules = analyzer.SupportedDiagnostics;

        rules.Select(rule => rule.Id).ShouldBe([
            "PANALYZERS001", "PANALYZERS002", "PANALYZERS003",
            "PANALYZERS004", "PANALYZERS005", "PANALYZERS006", "PANALYZERS007", "PANALYZERS008",
            "PANALYZERS009", "PANALYZERS010", "PANALYZERS011"
        ]);
        rules.ShouldAllBe(rule => rule.Category == "PAnalyzers");
        rules.ShouldAllBe(rule => rule.IsEnabledByDefault && rule.DefaultSeverity == DiagnosticSeverity.Error);
    }
}
