using Microsoft.Win32;

namespace MyCursorPet.App;

/// <summary>"Start with Windows": one value under the current user's Run key, written only from the tray menu.</summary>
internal static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "MyCursorPet";

    private static string BuildCommand()
    {
        string? exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath))
            throw new InvalidOperationException("Cannot determine executable path.");

        string hostName = Path.GetFileNameWithoutExtension(exePath);
        if (string.Equals(hostName, "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            string[] cmdArgs = Environment.GetCommandLineArgs();
            string? entryDll = cmdArgs.Length > 0 ? cmdArgs[0] : null;
            if (!string.IsNullOrWhiteSpace(entryDll) && File.Exists(entryDll))
                return $"\"{exePath}\" \"{entryDll}\"";
        }
        return $"\"{exePath}\"";
    }

    /// <summary>True only when the entry starts this copy of the program.</summary>
    public static bool IsEnabled
    {
        get
        {
            try
            {
                string expected = BuildCommand();
                using var key = Registry.CurrentUser.OpenSubKey(RunKey);
                return string.Equals(key?.GetValue(ValueName) as string, expected, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }
    }

    public static void Set(bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) key.SetValue(ValueName, BuildCommand());
        else key.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
