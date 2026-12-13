namespace PANiXiDA.Core.Analyzers.Shared.Time;

internal static class TimeProviderNames
{
    internal const string MetadataName = "System.TimeProvider";
    internal const string UtcNow = nameof(DateTime.UtcNow);
    internal const string GetUtcNow = "GetUtcNow";
    internal const string GetLocalNow = "GetLocalNow";
}
