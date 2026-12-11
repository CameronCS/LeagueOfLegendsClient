using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace LeagueCompanion.Core.Settings;

public sealed class JsonSettingsStore : ISettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly string _path;
    private readonly ILogger<JsonSettingsStore> _logger;
    private readonly Lock _lock = new();

    public JsonSettingsStore(string path, ILogger<JsonSettingsStore> logger)
    {
        _path = path;
        _logger = logger;
        Current = Load();
    }

    /// <summary><c>%APPDATA%\LeagueCompanion\settings.json</c>, which is per Windows user.</summary>
    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LeagueCompanion", "settings.json");

    public AppSettings Current { get; private set; }

    public void Update(Func<AppSettings, AppSettings> change)
    {
        lock (_lock)
        {
            Current = change(Current);
            Save(Current);
        }
    }

    private AppSettings Load()
    {
        if (!File.Exists(_path))
            return new AppSettings();

        try
        {
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path), JsonOptions) ?? new AppSettings();
        }
        catch (JsonException ex)
        {
            // Keep the broken file for inspection; the next save would otherwise overwrite it.
            _logger.LogWarning("Settings file {Path} is invalid ({Message}); using defaults", _path, ex.Message);
            TryBackUpCorruptFile();
            return new AppSettings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning("Couldn't read settings file {Path} ({Message}); using defaults", _path, ex.Message);
            return new AppSettings();
        }
    }

    private void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);

            // Write to a temp file and swap it in, so a crash mid-write can't leave a half-written file.
            var tempPath = _path + ".tmp";
            File.WriteAllText(tempPath, JsonSerializer.Serialize(settings, JsonOptions));
            File.Move(tempPath, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The new values still apply for this session; they just won't survive a restart.
            _logger.LogError("Couldn't save settings to {Path}: {Message}", _path, ex.Message);
        }
    }

    private void TryBackUpCorruptFile()
    {
        try
        {
            File.Copy(_path, _path + ".corrupt", overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
