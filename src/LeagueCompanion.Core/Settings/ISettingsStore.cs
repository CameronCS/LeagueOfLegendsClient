namespace LeagueCompanion.Core.Settings;

public interface ISettingsStore
{
    AppSettings Current { get; }

    /// <summary>Applies <paramref name="change"/> and saves, e.g. <c>Update(s => s with { AutoAcceptReadyCheck = true })</c>.</summary>
    void Update(Func<AppSettings, AppSettings> change);
}
