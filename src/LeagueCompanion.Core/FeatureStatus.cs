namespace LeagueCompanion.Core;

/// <summary>
/// Whether a feature is working. When an endpoint breaks (e.g. after a patch) the feature reports
/// Unavailable with a message for the UI instead of throwing.
/// </summary>
public sealed record FeatureStatus(bool IsAvailable, string? Message)
{
    public static FeatureStatus Available { get; } = new(true, null);

    public static FeatureStatus Unavailable(string message) => new(false, message);
}
