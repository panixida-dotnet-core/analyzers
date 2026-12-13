using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;

using PANiXiDA.Core.Analyzers.CodeFixes.Conventions;

namespace PANiXiDA.Core.Analyzers.CodeFixes.UnitTests.Workspace;

internal sealed partial class ConventionWorkspace
{
    internal static async Task<List<CodeAction>> ActionsAsync(Document document, Diagnostic diagnostic)
    {
        var actions = new List<CodeAction>();
        await new CoreCodeFixProvider().RegisterCodeFixesAsync(
            new CodeFixContext(document, diagnostic, (action, _) => actions.Add(action), Token));
        return actions;
    }

    internal static async Task<Solution> ApplyAsync(CodeAction action) =>
        (await action.GetOperationsAsync(Token)).OfType<ApplyChangesOperation>().Single().ChangedSolution;

    internal static async Task<Solution> FixAllAsync(Document document, string id, FixAllScope scope)
    {
        return await FixAllAsync(document, [id], id, scope);
    }

    internal static async Task<Solution> FixAllAsync(Document document, string[] ids, string? key, FixAllScope scope)
    {
        var context = new FixAllContext(document, new CoreCodeFixProvider(), scope, key, ids, new Diagnostics(), Token);
        var action = await context.CodeFixProvider.GetFixAllProvider()!.GetFixAsync(context);
        return await ApplyAsync(action.ShouldNotBeNull());
    }

    private sealed class Diagnostics : FixAllContext.DiagnosticProvider
    {
        public override async Task<IEnumerable<Diagnostic>> GetDocumentDiagnosticsAsync(Document document, CancellationToken cancellationToken)
        {
            var tree = await document.GetSyntaxTreeAsync(cancellationToken);
            return (await AnalyzeAsync(document.Project)).Where(diagnostic => diagnostic.Location.SourceTree == tree);
        }

        public override Task<IEnumerable<Diagnostic>> GetProjectDiagnosticsAsync(Project project, CancellationToken cancellationToken) =>
            Task.FromResult(Enumerable.Empty<Diagnostic>());

        public override async Task<IEnumerable<Diagnostic>> GetAllDiagnosticsAsync(Project project, CancellationToken cancellationToken) =>
            await AnalyzeAsync(project);
    }
}
