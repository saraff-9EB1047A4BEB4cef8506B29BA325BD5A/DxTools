using System.Runtime.InteropServices;
using System.Text;

namespace DxTools.Interop;

[StructLayout(LayoutKind.Sequential)]
public struct AppBarData
{
    public int cbSize;
    public IntPtr hWnd;
    public uint uCallbackMessage;
    public uint uEdge;
    public WindowRect rc;
    public IntPtr lParam;
}

[StructLayout(LayoutKind.Sequential)]
public struct NativePoint
{
    public int X;
    public int Y;
}

[StructLayout(LayoutKind.Sequential)]
public struct WindowPlacement
{
    public int Length;
    public int Flags;
    public int ShowCommand;
    public NativePoint MinPosition;
    public NativePoint MaxPosition;
    public WindowRect NormalPosition;
}

public static class Win32Taskbar
{
    public const uint AbmNew = 0;
    public const uint AbmRemove = 1;
    public const uint AbmQueryPos = 2;
    public const uint AbmSetPos = 3;
    public const uint AbeBottom = 3;
    private const uint AppBarCallbackMessage = 0x8000 + 79;

    public const int GwlExStyle = -20;
    public const long WsExToolWindow = 0x00000080;
    public const long WsExNoActivate = 0x08000000;
    public const int DwmwaCloaked = 14;

    public const uint GwOwner = 4;
    public const uint ProcessQueryLimitedInformation = 0x1000;
    public const int SwMinimize = 6;
    public const int SwHide = 0;
    public const int SwShowNoActivate = 8;
    public const int SwRestore = 9;

    public delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsIconic(IntPtr hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetWindowTextLengthW(IntPtr hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetWindowTextW(IntPtr hwnd, StringBuilder text, int maxCount);

    [DllImport("user32.dll")]
    public static extern IntPtr GetWindow(IntPtr hwnd, uint command);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetWindowPlacement(IntPtr hwnd, ref WindowPlacement placement);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetCursorPos(out NativePoint point);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool AttachThreadInput(uint attach, uint attachTo, [MarshalAs(UnmanagedType.Bool)] bool attachFlag);

    [DllImport("dwmapi.dll")]
    public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool QueryFullProcessImageNameW(
        IntPtr process,
        uint flags,
        StringBuilder name,
        ref int size);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetClassNameW(IntPtr hwnd, StringBuilder name, int maxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr FindWindowW(string? className, string? windowName);

    [DllImport("shell32.dll", SetLastError = true)]
    public static extern UIntPtr SHAppBarMessage(uint message, ref AppBarData data);

    public static bool IsCloaked(IntPtr hwnd)
    {
        try
        {
            return DwmGetWindowAttribute(hwnd, DwmwaCloaked, out var cloaked, sizeof(int)) == 0 && cloaked != 0;
        }
        catch (DllNotFoundException)
        {
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            return false;
        }
    }

    public static string GetProcessPath(uint processId)
    {
        var process = OpenProcess(ProcessQueryLimitedInformation, inheritHandle: false, processId);
        if (process == IntPtr.Zero)
        {
            return string.Empty;
        }

        try
        {
            var buffer = new StringBuilder(1024);
            var size = buffer.Capacity;
            return QueryFullProcessImageNameW(process, 0, buffer, ref size)
                ? buffer.ToString(0, size)
                : string.Empty;
        }
        finally
        {
            _ = CloseHandle(process);
        }
    }

    public static bool TryRegisterAppBar(IntPtr hwnd, WindowRect desired, out WindowRect actual)
    {
        var data = new AppBarData
        {
            cbSize = Marshal.SizeOf<AppBarData>(),
            hWnd = hwnd,
            uCallbackMessage = AppBarCallbackMessage,
            uEdge = AbeBottom,
            rc = desired,
        };

        actual = desired;
        if (SHAppBarMessage(AbmNew, ref data) == UIntPtr.Zero)
        {
            return false;
        }

        data.rc = desired;
        _ = SHAppBarMessage(AbmQueryPos, ref data);

        var height = desired.Bottom - desired.Top;
        data.rc.Top = data.rc.Bottom - height;
        if (SHAppBarMessage(AbmSetPos, ref data) == UIntPtr.Zero)
        {
            RemoveAppBar(hwnd);
            return false;
        }

        actual = data.rc;
        return true;
    }

    public static void RemoveAppBar(IntPtr hwnd)
    {
        var data = new AppBarData
        {
            cbSize = Marshal.SizeOf<AppBarData>(),
            hWnd = hwnd,
        };

        _ = SHAppBarMessage(AbmRemove, ref data);
    }
}

public readonly record struct ShellTaskbarId(IntPtr Handle, uint ThreadId, uint ProcessId)
{
    public static ShellTaskbarId FromHandle(IntPtr handle)
    {
        var threadId = Win32Window.GetWindowThreadProcessId(handle, out var processId);
        return new ShellTaskbarId(handle, threadId, processId);
    }

    public bool IsCurrent => ThreadId != 0 && this == FromHandle(Handle);
}

public sealed record ShellTaskbarInfo(ShellTaskbarId Id, WindowRect Rect)
{
    public IntPtr Handle => Id.Handle;
}

public static class ShellTaskbars
{
    public static ShellTaskbarInfo? FindPrimary()
    {
        var handle = Win32Taskbar.FindWindowW("Shell_TrayWnd", null);
        if (handle == IntPtr.Zero || !Win32Window.GetWindowRect(handle, out var rect))
        {
            return null;
        }

        return rect.Width > 0 && rect.Height > 0
            ? new ShellTaskbarInfo(ShellTaskbarId.FromHandle(handle), rect)
            : null;
    }

    public static IReadOnlyList<ShellTaskbarInfo> FindSecondary()
    {
        var result = new List<ShellTaskbarInfo>();
        var name = new StringBuilder(128);

        _ = Win32Taskbar.EnumWindows((hwnd, _) =>
        {
            if (Win32Taskbar.GetClassNameW(hwnd, name, name.Capacity) <= 0
                || !string.Equals(name.ToString(), "Shell_SecondaryTrayWnd", StringComparison.Ordinal))
            {
                return true;
            }

            if (Win32Window.GetWindowRect(hwnd, out var rect) && rect.Width > 0 && rect.Height > 0)
            {
                result.Add(new ShellTaskbarInfo(ShellTaskbarId.FromHandle(hwnd), rect));
            }

            return true;
        }, IntPtr.Zero);

        return result;
    }

    public static bool TrySetVisible(ShellTaskbarId id, bool visible)
    {
        if (!id.IsCurrent)
        {
            return false;
        }

        _ = Win32Window.ShowWindow(id.Handle, visible ? Win32Taskbar.SwShowNoActivate : Win32Taskbar.SwHide);
        return id.IsCurrent && Win32Taskbar.IsWindowVisible(id.Handle) == visible;
    }
}
