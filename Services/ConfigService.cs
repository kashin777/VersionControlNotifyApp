using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using VersionControlNotifyApp.Models;

namespace VersionControlNotifyApp.Services;

public class ConfigService
{
    private static readonly string SettingsFilePath = AppPaths.SettingsFilePath;
    private static readonly string HistoryFilePath = AppPaths.HistoryFilePath;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly object _lock = new();
    private UserSettings _settings;
    private RepositoryHistory _history;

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

    public RepositoryHistory History
    {
        get
        {
            lock (_lock)
            {
                return _history;
            }
        }
    }

    public event EventHandler? SettingsChanged;
    public event EventHandler? HistoryChanged;

    public ConfigService()
    {
        _settings = LoadSettings();
        _history = LoadHistory();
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

    public RepositoryHistory LoadHistory()
    {
        lock (_lock)
        {
            if (!File.Exists(HistoryFilePath))
            {
                return new RepositoryHistory();
            }

            try
            {
                string json = File.ReadAllText(HistoryFilePath);
                return JsonSerializer.Deserialize<RepositoryHistory>(json, JsonOptions) ?? new RepositoryHistory();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to load history: {ex.Message}");
                return new RepositoryHistory();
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
                AppPaths.EnsureDataDirectory();
                File.WriteAllText(SettingsFilePath, json);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to save settings: {ex.Message}");
            }
        }

        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SaveHistory()
    {
        lock (_lock)
        {
            try
            {
                string json = JsonSerializer.Serialize(_history, JsonOptions);
                AppPaths.EnsureDataDirectory();
                File.WriteAllText(HistoryFilePath, json);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to save history: {ex.Message}");
            }
        }

        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Reload()
    {
        lock (_lock)
        {
            _settings = LoadSettings();
            _history = LoadHistory();
        }
        SettingsChanged?.Invoke(this, EventArgs.Empty);
        HistoryChanged?.Invoke(this, EventArgs.Empty);
    }
}
