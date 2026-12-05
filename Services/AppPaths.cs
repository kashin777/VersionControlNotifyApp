using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace VersionControlNotifyApp.Services;

/// <summary>
/// Resolves the locations of files that must persist across app updates.
/// </summary>
public static class AppPaths
{
    private const string AppFolderName = "VersionControlNotifyApp";
    private static readonly string DataDirectoryPath = ResolveDataDirectory();

    public static string DataDirectory => DataDirectoryPath;
    public static string SettingsFilePath { get; } = Path.Combine(DataDirectoryPath, "usersettings.json");
    public static string HistoryFilePath { get; } = Path.Combine(DataDirectoryPath, "history.json");
    public static string LanguageSettingsFilePath { get; } = Path.Combine(DataDirectoryPath, "language.json");

    public static void EnsureDataDirectory()
    {
        Directory.CreateDirectory(DataDirectoryPath);
    }

    /// <summary>
    /// Copies settings files left next to the executable (including the single-file
    /// extraction directory) to the persistent data directory.
    /// </summary>
    public static void MigrateLegacyDataFiles()
    {
        MigrateLegacyFile("usersettings.json", SettingsFilePath);
        MigrateLegacyFile("history.json", HistoryFilePath);
        MigrateLegacyFile("language.json", LanguageSettingsFilePath);
    }

    private static string ResolveDataDirectory()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localAppData))
        {
            return AppContext.BaseDirectory;
        }

        return Path.Combine(localAppData, AppFolderName);
    }

    private static void MigrateLegacyFile(string fileName, string destinationPath)
    {
        if (File.Exists(destinationPath))
        {
            return;
        }

        try
        {
            string? legacyPath = FindLatestLegacyFile(fileName);
            if (legacyPath is null ||
                string.Equals(
                    Path.GetFullPath(legacyPath),
                    Path.GetFullPath(destinationPath),
                    StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            EnsureDataDirectory();
            File.Copy(legacyPath, destinationPath);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to migrate {fileName}: {ex.Message}");
        }
    }

    private static string? FindLatestLegacyFile(string fileName)
    {
        string executableDirectoryCandidate = Path.Combine(AppContext.BaseDirectory, fileName);
        if (File.Exists(executableDirectoryCandidate))
        {
            return executableDirectoryCandidate;
        }

        // Single-file apps extract to %TEMP%\.net\<AppName>\<hash>.
        // Recover the newest settings file left by a previous build.
        string extractionRoot = Path.Combine(Path.GetTempPath(), ".net", AppFolderName);
        if (!Directory.Exists(extractionRoot))
        {
            return null;
        }

        return Directory.EnumerateFiles(extractionRoot, fileName, SearchOption.AllDirectories)
            .Select(path => new FileInfo(path))
            .Where(file => file.Exists)
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .Select(file => file.FullName)
            .FirstOrDefault();
    }
}
