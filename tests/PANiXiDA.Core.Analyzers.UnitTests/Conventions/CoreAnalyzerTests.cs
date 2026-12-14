using Microsoft.CodeAnalysis;

using PANiXiDA.Core.Analyzers.Conventions;
using PANiXiDA.Core.Analyzers.Conventions.Nullability;
using PANiXiDA.Core.Analyzers.Conventions.Ordering;
using PANiXiDA.Core.Analyzers.Conventions.Testing;

namespace PANiXiDA.Core.Analyzers.UnitTests.Conventions;

public sealed class CoreAnalyzerTests
{
    [Fact(DisplayName = "The package exposes nineteen PAnalyzers diagnostics enabled as errors")]
    public void SupportedDiagnostics()
    {
        var analyzer = new CoreAnalyzer();

        var rules = analyzer.SupportedDiagnostics
            .AddRange(new NullForgivingAnalyzer().SupportedDiagnostics)
            .AddRange(new XunitTestAnalyzer().SupportedDiagnostics)
            .AddRange(new OrderingAnalyzer().SupportedDiagnostics);

        rules.Select(rule => rule.Id).ShouldBe([
            "PANALYZERS001", "PANALYZERS002", "PANALYZERS003",
            "PANALYZERS004", "PANALYZERS005", "PANALYZERS006", "PANALYZERS007", "PANALYZERS008",
            "PANALYZERS009", "PANALYZERS010", "PANALYZERS011", "PANALYZERS012",
            "PANALYZERS013", "PANALYZERS014", "PANALYZERS015", "PANALYZERS016",
            "PANALYZERS017", "PANALYZERS018", "PANALYZERS019"
        ]);
        rules.ShouldAllBe(rule => rule.Category == "PAnalyzers");
        rules.ShouldAllBe(rule => rule.IsEnabledByDefault && rule.DefaultSeverity == DiagnosticSeverity.Error);
    }
}
