using LeagueCompanion.Core.Settings;
using LeagueCompanion.Lcu;
using Microsoft.Extensions.Logging.Abstractions;

namespace LeagueCompanion.Tests.Core;

public sealed class JsonSettingsStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "LeagueCompanionTests", Guid.NewGuid().ToString("N"));

    private string SettingsPath => Path.Combine(_dir, "settings.json");

    private JsonSettingsStore CreateStore() => new(SettingsPath, NullLogger<JsonSettingsStore>.Instance);

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void MissingFile_UsesDefaults()
    {
        var store = CreateStore();

        Assert.Equal(LcuOptions.DefaultLockfilePath, store.Current.LockfilePath);
        Assert.False(store.Current.AutoAcceptReadyCheck);
    }

    [Fact]
    public void Update_PersistsAcrossInstances()
    {
        CreateStore().Update(s => s with { AutoAcceptReadyCheck = true, LockfilePath = @"D:\Games\LoL\lockfile" });

        var reloaded = CreateStore();

        Assert.True(reloaded.Current.AutoAcceptReadyCheck);
        Assert.Equal(@"D:\Games\LoL\lockfile", reloaded.Current.LockfilePath);
    }

    [Fact]
    public void FileMissingSomeProperties_FillsInDefaults()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(SettingsPath, """{ "autoAcceptReadyCheck": true }""");

        var store = CreateStore();

        Assert.True(store.Current.AutoAcceptReadyCheck);
        Assert.Equal(LcuOptions.DefaultLockfilePath, store.Current.LockfilePath);
    }

    [Fact]
    public void CorruptFile_UsesDefaultsAndKeepsBackup()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(SettingsPath, "{ not json");

        var store = CreateStore();

        Assert.False(store.Current.AutoAcceptReadyCheck);
        Assert.Equal("{ not json", File.ReadAllText(SettingsPath + ".corrupt"));
    }
}
