using System.Collections.Immutable;
using System.Composition;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;

using PANiXiDA.Core.Analyzers.CodeFixes.Conventions.Edits;
using PANiXiDA.Core.Analyzers.Shared.Diagnostics;

namespace PANiXiDA.Core.Analyzers.CodeFixes.Conventions;

/// <summary>Offers local, signature-preserving fixes for Core conventions.</summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(CoreCodeFixProvider)), Shared]
public sealed class CoreCodeFixProvider : CodeFixProvider
{
    private const string NameArgumentTitle = "Name the argument";
    private const string ReadUtcTitle = "Read UTC time from TimeProvider.System";
    private const string PassTokenTitle = "Pass the available cancellation token";

    /// <inheritdoc />
    public override ImmutableArray<string> FixableDiagnosticIds =>
        [CoreDiagnosticIds.NamedArgument, CoreDiagnosticIds.CurrentTime, CoreDiagnosticIds.Sentinel, CoreDiagnosticIds.Forward];

    /// <inheritdoc />
    public override FixAllProvider GetFixAllProvider() =>
        FixAllProvider.Create((context, document, diagnostics) =>
            ConventionEdits.ApplyAsync(document, diagnostics.Where(item => MatchesSelectedAction(context, item)), context.CancellationToken));

    private static bool MatchesSelectedAction(FixAllContext context, Diagnostic item) =>
        context.DiagnosticIds.Count == 1 ||
        context.CodeActionEquivalenceKey is null ||
        context.CodeActionEquivalenceKey == item.Id;

    /// <inheritdoc />
    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics)
        {
            var updated = await ConventionEdits.ApplyAsync(context.Document, [diagnostic], context.CancellationToken).ConfigureAwait(false);
            if (updated is null)
            {
                continue;
            }

            var title = diagnostic.Id switch
            {
                CoreDiagnosticIds.NamedArgument => NameArgumentTitle,
                CoreDiagnosticIds.CurrentTime => ReadUtcTitle,
                _ => PassTokenTitle
            };
            context.RegisterCodeFix(CodeAction.Create(title, _ => Task.FromResult(updated), diagnostic.Id), diagnostic);
        }
    }
}
