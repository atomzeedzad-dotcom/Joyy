using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Joyy.Platform;

/// <summary>
/// The undo half of HidHide, sent straight to its driver (the same requests HidHideCLI makes).
/// While Windows shuts down it refuses to start new processes (HidHideCLI exits with
/// 0xC0000142), and HidHide remembers its state across restarts, so a DualSense that is only
/// released through the CLI stays hidden from everything until Joyy is opened again.
/// </summary>
internal static partial class HidHideDriver
{
    const uint GetApps = 0x80016000, SetApps = 0x80016004;
    const uint GetDevices = 0x80016008, SetDevices = 0x8001600C;
    const uint SetActive = 0x80016014;

    public static void Unhide(string instancePath)
    {
        using var driver = Open();
        Remove(driver, GetDevices, SetDevices, instancePath);
    }

    public static void SetCloak(bool on)
    {
        using var driver = Open();
        Send(driver, SetActive, new[] { on ? (byte)1 : (byte)0 });
    }

    public static void UnregisterApp(string path)
    {
        using var driver = Open();
        Remove(driver, GetApps, SetApps, ToDevicePath(path));
    }

    static void Remove(SafeFileHandle driver, uint get, uint set, string item)
    {
        var items = ParseMultiString(Read(driver, get));
        var kept = items.Where(i => !string.Equals(i, item, StringComparison.OrdinalIgnoreCase)).ToList();
        if (kept.Count != items.Count)
            Send(driver, set, ToMultiString(kept));
    }

    /// <summary>NUL-separated UTF-16 list; the driver pads its answer with extra NULs.</summary>
    internal static List<string> ParseMultiString(byte[] data) =>
        Encoding.Unicode.GetString(data).Split('\0', StringSplitOptions.RemoveEmptyEntries).ToList();

    internal static byte[] ToMultiString(IEnumerable<string> items) =>
        Encoding.Unicode.GetBytes(string.Concat(items.Select(i => i + '\0')) + '\0');

    /// <summary>C:\x → \Device\HarddiskVolume2\x, the form HidHide keeps applications in.</summary>
    static string ToDevicePath(string path)
    {
        string drive = Path.GetPathRoot(path)!.TrimEnd('\\');
        var buffer = new char[1024];
        uint length = QueryDosDevice(drive, buffer, (uint)buffer.Length);
        if (length == 0)
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        return new string(buffer, 0, Array.IndexOf(buffer, '\0')) + path[drive.Length..];
    }

    static SafeFileHandle Open()
    {
        // The driver serves one client at a time; HidHideCLI may be holding it for a moment.
        for (int attempt = 1; ; attempt++)
        {
            var handle = CreateFile(@"\\.\HidHide", GenericRead, ShareReadWrite, 0, OpenExisting, 0, 0);
            if (!handle.IsInvalid)
                return handle;
            int error = Marshal.GetLastPInvokeError();
            handle.Dispose();
            if (attempt == 10)
                throw new Win32Exception(error);
            Thread.Sleep(50);
        }
    }

    static byte[] Read(SafeFileHandle driver, uint code)
    {
        // First call asks for the size: the driver rejects a buffer of any other length.
        if (!DeviceIoControl(driver, code, null, 0, null, 0, out uint size, 0))
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        var data = new byte[size];
        if (size > 0 && !DeviceIoControl(driver, code, null, 0, data, size, out _, 0))
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        return data;
    }

    static void Send(SafeFileHandle driver, uint code, byte[] data)
    {
        if (!DeviceIoControl(driver, code, data, (uint)data.Length, null, 0, out _, 0))
            throw new Win32Exception(Marshal.GetLastPInvokeError());
    }

    const uint GenericRead = 0x80000000, ShareReadWrite = 3, OpenExisting = 3;

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(string name, uint access, uint share, nint security, uint creation, uint flags, nint template);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeviceIoControl(SafeFileHandle device, uint code, byte[]? input, uint inputSize,
        [Out] byte[]? output, uint outputSize, out uint returned, nint overlapped);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryDosDeviceW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint QueryDosDevice(string device, [Out] char[] target, uint size);
}
