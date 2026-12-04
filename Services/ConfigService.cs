using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using VersionControlNotifyApp.Models;

namespace VersionControlNotifyApp.Services;

public class ConfigService
{
    private static readonly string SettingsFilePath = Path.Combine(AppContext.BaseDirectory, "usersettings.json");
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly object _lock = new();
    private UserSettings _settings;

    public UserSettings Settings
    {
        get
        {
            lock (_lock)
            {
                return _settings;
            }
        }
    }

    public event EventHandler? SettingsChanged;

    public ConfigService()
    {
        _settings = LoadSettings();
    }

    public UserSettings LoadSettings()
    {
        lock (_lock)
        {
            if (!File.Exists(SettingsFilePath))
            {
                return new UserSettings();
            }

            try
            {
                string json = File.ReadAllText(SettingsFilePath);
                return JsonSerializer.Deserialize<UserSettings>(json, JsonOptions) ?? new UserSettings();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to load settings: {ex.Message}");
                return new UserSettings();
            }
        }
    }

    public void SaveSettings()
    {
        lock (_lock)
        {
            try
            {
                string json = JsonSerializer.Serialize(_settings, JsonOptions);
                File.WriteAllText(SettingsFilePath, json);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to save settings: {ex.Message}");
            }
        }

        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Reload()
    {
        lock (_lock)
        {
            _settings = LoadSettings();
        }
        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }
}
