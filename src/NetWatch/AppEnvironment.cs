using System.Diagnostics;
using Microsoft.Win32;

namespace NetWatch;

internal static class AppPaths
{
    private static bool _initialized;

    public static string BaseDirectory { get; private set; } = AppContext.BaseDirectory;
    public static string LogsDirectory => Path.Combine(BaseDirectory, "logs");
    public static string SettingsFile => Path.Combine(BaseDirectory, "settings.json");

    public static void EnsureInitialized()
    {
        if (_initialized) return;
        _initialized = true;

        var exeDirectory = AppContext.BaseDirectory;
        try
        {
            var probe = Path.Combine(exeDirectory, ".netwatch-write-test");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            BaseDirectory = exeDirectory;
        }
        catch
        {
            // Read-only location (for example Program Files): fall back to the user profile.
            BaseDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "NetWatch");
        }

        Directory.CreateDirectory(BaseDirectory);
        Directory.CreateDirectory(LogsDirectory);
    }
}

internal static class StartupRegistration
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "NetWatch";

    public static string ExecutablePath
    {
        get
        {
            var path = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(path))
                return path;

            using var process = Process.GetCurrentProcess();
            return process.MainModule?.FileName ?? AppContext.BaseDirectory;
        }
    }

    private static string Command
    {
        get
        {
            var exe = ExecutablePath;
            if (string.Equals(Path.GetFileName(exe), "dotnet.exe", StringComparison.OrdinalIgnoreCase))
            {
                var dll = Path.Combine(AppContext.BaseDirectory, "NetWatch.dll");
                return $"\"{exe}\" \"{dll}\" --minimized";
            }

            return $"\"{exe}\" --minimized";
        }
    }

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
            var value = key?.GetValue(ValueName) as string;
            return !string.IsNullOrWhiteSpace(value);
        }
        catch
        {
            return false;
        }
    }

    public static void Apply(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath);
            if (key == null) return;

            if (enabled)
                key.SetValue(ValueName, Command);
            else
                key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        catch
        {
            // Ignore registry policy restrictions.
        }
    }
}
