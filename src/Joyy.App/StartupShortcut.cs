using Joyy.Platform;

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

    /// <summary>True when either mechanism is on.</summary>
    public static bool IsEnabled => StartupRegistration.IsEnabled || Exists;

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
    }
}
