using Joyy.Platform;
using Microsoft.Win32;

namespace Joyy.App;

/// <summary>
/// "Start with Windows" is kept in two places: the Run registry value and a shortcut in the
/// Startup folder. On this PC Windows never launched Joyy from the Run value alone, so the shortcut
/// is the reliable one; with both, a second launch just exits (one Joyy per session).
/// </summary>
internal static class StartupShortcut
{
    static string Path => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Joyy.lnk");

    public static bool Exists => File.Exists(Path);

    // Where Windows (Settings > Apps > Startup, Task Manager) records its own on/off switch.
    const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";

    /// <summary>The shortcut exists but was switched off in Windows: first byte odd means disabled.</summary>
    static bool DisabledInWindows
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(ApprovedKey);
            return key?.GetValue("Joyy.lnk") is byte[] { Length: > 0 } state && (state[0] & 1) != 0;
        }
    }

    /// <summary>True when Joyy really starts with Windows, so the setting never claims it does after it was switched off there.</summary>
    public static bool IsEnabled => Exists ? !DisabledInWindows : StartupRegistration.IsEnabled;

    /// <summary>Turns both on (pointing at <paramref name="exePath"/>) or both off.</summary>
    public static void Set(bool enabled, string exePath)
    {
        StartupRegistration.Set(enabled, exePath);
        if (!enabled)
        {
            if (Exists)
                File.Delete(Path);
            return;
        }

        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        var shell = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("Windows Script Host is not available.");
        dynamic wsh = Activator.CreateInstance(shell)!;
        dynamic link = wsh.CreateShortcut(Path);
        link.TargetPath = exePath;
        link.Arguments = "--minimized";
        link.WorkingDirectory = System.IO.Path.GetDirectoryName(exePath);
        link.Description = "Joyy: use your DualSense as an Xbox 360 controller";
        link.IconLocation = exePath + ",0";
        link.WindowStyle = 7; // minimized: no console or window flash
        link.Save();

        // Turning it on in Joyy also clears an "off" set in Windows, or the shortcut would be ignored.
        using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
        approved?.DeleteValue("Joyy.lnk", throwOnMissingValue: false);
    }
}
