using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace VersionControlNotifyApp.Services;

/// <summary>
/// Opens repository locations in VS Code, Explorer, or the default browser.
/// </summary>
public static class RepositoryLauncher
{
    private const int SwRestore = 9;

    public static bool TryOpen(string location)
    {
        if (string.IsNullOrWhiteSpace(location))
        {
            return false;
        }

        string target = location.Trim().Trim('"');

        try
        {
            if (Uri.TryCreate(target, UriKind.Absolute, out var uri))
            {
                if (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
                {
                    Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
                    return true;
                }

                if (uri.IsFile)
                {
                    return TryOpenLocalPath(uri.LocalPath);
                }
            }

            return TryOpenLocalPath(target);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool TryOpenLocalPath(string path)
    {
        string expandedPath = Environment.ExpandEnvironmentVariables(path);
        if (string.IsNullOrWhiteSpace(expandedPath))
        {
            return false;
        }

        bool isDirectory = Directory.Exists(expandedPath);
        bool isFile = !isDirectory && File.Exists(expandedPath);
        if (!isDirectory && !isFile)
        {
            return false;
        }

        // Prefer VS Code when it is installed; otherwise use Explorer.
        if (TryOpenInVsCode(expandedPath))
        {
            return true;
        }

        try
        {
            if (isDirectory)
            {
                var startInfo = new ProcessStartInfo("explorer.exe") { UseShellExecute = true };
                startInfo.ArgumentList.Add(expandedPath);
                Process.Start(startInfo);
                return true;
            }

            var selectFileInfo = new ProcessStartInfo("explorer.exe") { UseShellExecute = true };
            selectFileInfo.ArgumentList.Add($"/select,{expandedPath}");
            Process.Start(selectFileInfo);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool TryOpenInVsCode(string path)
    {
        string? vsCodePath = FindVsCodeExecutable();
        if (vsCodePath is null)
        {
            return false;
        }

        try
        {
            var startInfo = new ProcessStartInfo(vsCodePath) { UseShellExecute = true };
            startInfo.ArgumentList.Add("--new-window");
            startInfo.ArgumentList.Add(path);
            Process.Start(startInfo);

            // VS Code cannot open the same folder twice. When the folder is already
            // open, the existing window must be brought to the foreground.
            string targetName = GetVsCodeWindowTargetName(path);
            if (!TryActivateExistingVsCodeWindow(targetName))
            {
                _ = Task.Run(() => ActivateVsCodeWindow(targetName));
            }

            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static string? FindVsCodeExecutable()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        string programW6432 = Environment.GetEnvironmentVariable("ProgramW6432") ?? string.Empty;

        var candidates = new[]
        {
            string.IsNullOrWhiteSpace(localAppData)
                ? null
                : Path.Combine(localAppData, "Programs", "Microsoft VS Code", "Code.exe"),
            string.IsNullOrWhiteSpace(programFiles)
                ? null
                : Path.Combine(programFiles, "Microsoft VS Code", "Code.exe"),
            string.IsNullOrWhiteSpace(programFilesX86)
                ? null
                : Path.Combine(programFilesX86, "Microsoft VS Code", "Code.exe"),
            string.IsNullOrWhiteSpace(programW6432)
                ? null
                : Path.Combine(programW6432, "Microsoft VS Code", "Code.exe")
        };

        foreach (string? candidate in candidates)
        {
            if (!string.IsNullOrWhiteSpace(candidate) && File.Exists(candidate))
            {
                return candidate;
            }
        }

        string? pathVariable = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(pathVariable))
        {
            return null;
        }

        foreach (string directory in pathVariable.Split(
            Path.PathSeparator,
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                string codeCommand = Path.Combine(directory, "code.cmd");
                if (File.Exists(codeCommand))
                {
                    return codeCommand;
                }

                string codeExecutable = Path.Combine(directory, "code.exe");
                if (File.Exists(codeExecutable))
                {
                    return codeExecutable;
                }
            }
            catch (ArgumentException)
            {
                // Ignore malformed PATH entries.
            }
        }

        return null;
    }

    private static string GetVsCodeWindowTargetName(string targetPath)
    {
        string targetName = Path.GetFileName(
            targetPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return string.IsNullOrWhiteSpace(targetName) ? targetPath : targetName;
    }

    private static bool TryActivateExistingVsCodeWindow(string targetName)
    {
        IntPtr window = FindWindowByTitle(targetName);
        if (window == IntPtr.Zero)
        {
            return false;
        }

        ActivateWindow(window);
        return true;
    }

    private static void ActivateVsCodeWindow(string targetName)
    {
        for (int attempt = 0; attempt < 30; attempt++)
        {
            Thread.Sleep(100);

            IntPtr window = FindWindowByTitle(targetName);
            if (window == IntPtr.Zero)
            {
                continue;
            }

            ActivateWindow(window);
            return;
        }
    }

    private static void ActivateWindow(IntPtr window)
    {
        if (IsIconic(window))
        {
            ShowWindow(window, SwRestore);
        }

        IntPtr foregroundWindow = GetForegroundWindow();
        uint foregroundThread = GetWindowThreadProcessId(foregroundWindow, out _);
        uint targetThread = GetWindowThreadProcessId(window, out _);
        bool attached = false;

        try
        {
            if (foregroundThread != 0 && targetThread != 0 && foregroundThread != targetThread)
            {
                attached = AttachThreadInput(foregroundThread, targetThread, true);
            }

            SetForegroundWindow(window);
            BringWindowToTop(window);
        }
        finally
        {
            if (attached)
            {
                AttachThreadInput(foregroundThread, targetThread, false);
            }
        }
    }

    private static IntPtr FindWindowByTitle(string targetName)
    {
        IntPtr foundWindow = IntPtr.Zero;

        EnumWindows((window, _) =>
        {
            if (!IsWindowVisible(window))
            {
                return true;
            }

            var titleBuilder = new StringBuilder(512);
            GetWindowText(window, titleBuilder, titleBuilder.Capacity);
            string title = titleBuilder.ToString();

            if (title.Contains("Visual Studio Code", StringComparison.OrdinalIgnoreCase) &&
                title.Contains(targetName, StringComparison.OrdinalIgnoreCase))
            {
                foundWindow = window;
                return false;
            }

            return true;
        }, IntPtr.Zero);

        return foundWindow;
    }

    private delegate bool EnumWindowsProc(IntPtr window, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr window, StringBuilder text, int maxCount);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr window, int command);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool BringWindowToTop(IntPtr window);
}
