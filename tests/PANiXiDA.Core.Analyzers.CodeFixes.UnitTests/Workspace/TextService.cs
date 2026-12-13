using System.Composition;

using Microsoft.CodeAnalysis.Host;
using Microsoft.CodeAnalysis.Host.Mef;

namespace PANiXiDA.Core.Analyzers.CodeFixes.UnitTests.Workspace;

[ExportLanguageService(typeof(TextService), Language), Shared]
internal sealed class TextService : ILanguageService
{
    internal const string Language = "Core.Tests.Text";
}
