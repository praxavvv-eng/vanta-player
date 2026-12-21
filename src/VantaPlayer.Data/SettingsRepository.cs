using System.Text.Json;
using System.Text.Json.Serialization;
using VantaPlayer.Core.Diagnostics;
using VantaPlayer.Core.Models;

namespace VantaPlayer.Data;

/// <summary>Stores all settings as a single JSON document so adding a setting never needs a migration.</summary>
public sealed class SettingsRepository
{
    private const string Key = "app_settings_v1";
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly SqliteDatabase _db;

    public SettingsRepository(SqliteDatabase db) => _db = db;

    public AppSettings Load()
    {
        try
        {
            var json = _db.Scalar<string>("SELECT value FROM app_settings WHERE key = @k;", ("@k", Key));
            if (!string.IsNullOrWhiteSpace(json))
                return JsonSerializer.Deserialize<AppSettings>(json, Options) ?? new AppSettings();
        }
        catch (Exception ex)
        {
            Log.Warn("Settings could not be read; using defaults", ex);
        }
        return new AppSettings();
    }

    public static string Snapshot(AppSettings settings) => JsonSerializer.Serialize(settings, Options);
    public void Save(AppSettings settings) => SaveSnapshot(Snapshot(settings));

    public void SaveSnapshot(string json)
    {
        try
        {
            _db.Execute("INSERT INTO app_settings(key, value) VALUES(@k, @v) ON CONFLICT(key) DO UPDATE SET value = excluded.value;",
                ("@k", Key), ("@v", json));
        }
        catch (Exception ex)
        {
            Log.Warn("Settings could not be saved", ex);
        }
    }
}
