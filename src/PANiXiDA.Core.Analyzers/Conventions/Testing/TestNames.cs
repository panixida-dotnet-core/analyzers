using System.Text.RegularExpressions;

namespace PANiXiDA.Core.Analyzers.Conventions.Testing;

internal static class TestNames
{
    private const string Separator = "_When_";
    private const string Should = " should ";
    private const string When = " when ";
    private const string MissingCondition = When + "<condition>";
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(1);
    private static readonly Regex Method = new(
        @"^[A-Z][A-Za-z0-9]*_Should_[A-Z][A-Za-z0-9]*_When_[A-Z][A-Za-z0-9]*$",
        RegexOptions.CultureInvariant, MatchTimeout);
    private static readonly Regex WordBoundary = new(
        @"(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])",
        RegexOptions.CultureInvariant, MatchTimeout);

    internal static bool IsValid(string methodName) => Method.IsMatch(methodName);

    internal static bool MatchesDescription(string displayName, string methodName, out string condition)
    {
        var separator = methodName.IndexOf(Separator, StringComparison.Ordinal);
        if (separator < 0)
        {
            condition = MissingCondition;
            return false;
        }

        var suffix = methodName.Substring(separator + Separator.Length);
        condition = When + string.Join(" ", WordBoundary.Split(suffix)).ToLowerInvariant();
        if (!displayName.EndsWith(condition, StringComparison.Ordinal) ||
            displayName[0] is not (>= 'A' and <= 'Z' or >= 'a' and <= 'z') ||
            displayName.Any(c => c is < ' ' or > '~' or '\\'))
        {
            return false;
        }

        var behavior = FindWordAfter(displayName, Should, 0);
        return behavior >= 0 && FindWordAfter(displayName, When, behavior) >= 0;
    }

    private static int FindWordAfter(string text, string delimiter, int start)
    {
        var index = text.IndexOf(delimiter, start, StringComparison.Ordinal);
        while (index >= 0)
        {
            var word = index + delimiter.Length;
            if (word < text.Length && text[word] is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                return word;
            }

            index = text.IndexOf(delimiter, index + 1, StringComparison.Ordinal);
        }

        return -1;
    }
}
