using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using System.Xml.Linq;
using Microsoft.UI.Xaml;
using VersionControlNotifyApp.Models;

namespace VersionControlNotifyApp.Services;

public class LocalizationService
{
    private static readonly string LanguageSettingsFilePath = AppPaths.LanguageSettingsFilePath;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private Assembly? _resourceAssembly;
    private CultureInfo _currentCulture = CultureInfo.InvariantCulture;
    private readonly CultureInfo _systemCulture;
    private readonly object _lock = new();
    private readonly Dictionary<string, Dictionary<string, string>> _resourceCache = new(StringComparer.OrdinalIgnoreCase);

    public event EventHandler? LanguageChanged;

    public CultureInfo CurrentCulture
    {
        get
        {
            lock (_lock)
            {
                return _currentCulture;
            }
        }
        private set
        {
            lock (_lock)
            {
                _currentCulture = value;
            }
        }
    }

    public LocalizationService()
    {
        InitializeResourceManager();
        _systemCulture = DetectSystemLanguage();
        CurrentCulture = LoadLanguage(_systemCulture);
        ApplyCulture();
    }

    private void InitializeResourceManager()
    {
        try
        {
            _resourceAssembly = Assembly.GetExecutingAssembly();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to initialize ResourceManager: {ex.Message}");
        }
    }

    private CultureInfo LoadLanguage(CultureInfo systemCulture)
    {
        lock (_lock)
        {
            if (!File.Exists(LanguageSettingsFilePath))
            {
                // First launch - detect OS language
                return systemCulture;
            }

            try
            {
                string json = File.ReadAllText(LanguageSettingsFilePath);
                var settings = System.Text.Json.JsonSerializer.Deserialize<LanguageSettings>(json, JsonOptions);
                if (settings is not null && !string.IsNullOrEmpty(settings.LanguageCode))
                {
                    if (settings.LanguageCode == "auto")
                    {
                        return systemCulture;
                    }
                    return new CultureInfo(settings.LanguageCode);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to load language settings: {ex.Message}");
            }

            return systemCulture;
        }
    }

    private CultureInfo DetectSystemLanguage()
    {
        try
        {
            var systemCulture = CultureInfo.CurrentUICulture;
            var twoLetterCode = systemCulture.TwoLetterISOLanguageName.ToLowerInvariant();

            // Support Japanese and English
            return twoLetterCode switch
            {
                "ja" => new CultureInfo("ja-JP"),
                "en" => new CultureInfo("en-US"),
                _ => new CultureInfo("en-US") // Default to English
            };
        }
        catch
        {
            return new CultureInfo("en-US");
        }
    }

    public void SetLanguage(string languageCode)
    {
        CultureInfo newCulture;
        if (languageCode == "auto")
        {
            newCulture = _systemCulture;
        }
        else
        {
            newCulture = new CultureInfo(languageCode);
        }

        bool cultureChanged = !Equals(CurrentCulture, newCulture);
        SaveLanguageSettings(languageCode);

        if (cultureChanged)
        {
            CurrentCulture = newCulture;
            ApplyCulture();
            LanguageChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void ApplyCulture()
    {
        CultureInfo.DefaultThreadCurrentCulture = CurrentCulture;
        CultureInfo.DefaultThreadCurrentUICulture = CurrentCulture;
        CultureInfo.CurrentCulture = CurrentCulture;
        CultureInfo.CurrentUICulture = CurrentCulture;
    }

    private void SaveLanguageSettings(string languageCode)
    {
        lock (_lock)
        {
            try
            {
                var settings = new LanguageSettings { LanguageCode = languageCode };
                string json = System.Text.Json.JsonSerializer.Serialize(settings, JsonOptions);
                AppPaths.EnsureDataDirectory();
                File.WriteAllText(LanguageSettingsFilePath, json);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to save language settings: {ex.Message}");
            }
        }
    }

    public string GetString(string key)
    {
        if (_resourceAssembly is null)
        {
            return key;
        }

        try
        {
            Assembly resourceAssembly = _resourceAssembly;
            if (CurrentCulture.TwoLetterISOLanguageName.Equals("ja", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    resourceAssembly = _resourceAssembly.GetSatelliteAssembly(new CultureInfo("ja"));
                }
                catch
                {
                    // Fall back to the neutral resource assembly if the satellite is unavailable.
                }
            }

            string? resourceName = Array.Find(resourceAssembly.GetManifestResourceNames(),
                name => name.EndsWith(".resw", StringComparison.OrdinalIgnoreCase));
            if (resourceName is null)
            {
                return key;
            }

            Dictionary<string, string> values;
            lock (_lock)
            {
                string cacheKey = resourceAssembly.FullName + "|" + resourceName;
                if (!_resourceCache.TryGetValue(cacheKey, out values!))
                {
                    using Stream? stream = resourceAssembly.GetManifestResourceStream(resourceName);
                    if (stream is null)
                    {
                        return key;
                    }

                    var document = XDocument.Load(stream);
                    values = document.Root?.Elements("data")
                        .Where(element => element.Attribute("name") is not null)
                        .ToDictionary(element => (string)element.Attribute("name")!, element => element.Element("value")?.Value ?? string.Empty)
                        ?? new Dictionary<string, string>();
                    _resourceCache[cacheKey] = values;
                }
            }

            return values.TryGetValue(key, out var value) ? value : key;
        }
        catch
        {
            return key;
        }
    }

    public string GetString(string key, params object[] args)
    {
        var format = GetString(key);
        try
        {
            return string.Format(CurrentCulture, format, args);
        }
        catch
        {
            return format;
        }
    }

    public static string[] SupportedLanguages => new[] { "auto", "ja-JP", "en-US" };

    public static string GetLanguageDisplayName(string languageCode)
    {
        return languageCode switch
        {
            "auto" => "System Default",
            "ja-JP" => "日本語",
            "en-US" => "English",
            _ => languageCode
        };
    }
}

public class LanguageSettings
{
    public string LanguageCode { get; set; } = "auto";
}
