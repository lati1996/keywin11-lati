using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using WinForms = System.Windows.Forms;

namespace KeyWin11Lati.Core.Integration;

public static class NativeWindowHelper
{
    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOPMOST = 0x00000008L;
    private const long WS_EX_TOOLWINDOW = 0x00000080L;
    private const long WS_EX_NOACTIVATE = 0x08000000L;

    private const int WM_MOUSEACTIVATE = 0x0021;
    private const int WM_SETTINGCHANGE = 0x001A;
    private const int WM_WINDOWPOSCHANGING = 0x0046;
    private const int WM_DISPLAYCHANGE = 0x007E;
    private const int WM_DPICHANGED = 0x02E0;
    private const int SPI_SETWORKAREA = 0x002F;
    private const int MA_NOACTIVATE = 3;

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_FRAMECHANGED = 0x0020;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const uint SWP_HIDEWINDOW = 0x0080;
    private const uint SWP_NOOWNERZORDER = 0x0200;

    private const uint GW_HWNDPREV = 3;
    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const int MDT_EFFECTIVE_DPI = 0;

    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint EVENT_SYSTEM_SWITCHEND = 0x0015;
    private const uint EVENT_SYSTEM_MINIMIZEEND = 0x0017;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

    private static readonly uint OwnProcessId = (uint)Environment.ProcessId;

    public static void ConfigureNoActivateWindow(Window window, Action? onDisplayOrWorkAreaChanged = null)
    {
        var helper = new WindowInteropHelper(window);
        var hwnd = helper.Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        // IMPORTANT: Do NOT set WS_EX_TOPMOST via SetWindowLongPtr.
        // Win32 requires SetWindowPos(HWND_TOPMOST) to place a window in the topmost z-order band;
        // manually setting WS_EX_TOPMOST via SetWindowLongPtr leaves the window in the normal band
        // and can cause subsequent SetWindowPos(HWND_TOPMOST) calls to be ignored.
        var exStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        exStyle |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(exStyle));

        var source = HwndSource.FromHwnd(hwnd);
        if (source is not null)
        {
            source.AddHook((IntPtr h, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
            {
                if (onDisplayOrWorkAreaChanged is not null &&
                    (msg == WM_DISPLAYCHANGE ||
                     msg == WM_DPICHANGED ||
                     (msg == WM_SETTINGCHANGE && wParam.ToInt64() == SPI_SETWORKAREA)))
                {
                    onDisplayOrWorkAreaChanged();
                }

                return NoActivateWndProc(h, msg, wParam, lParam, ref handled);
            });
        }

        window.Topmost = true;
        _ = SetWindowPos(
            hwnd,
            HWND_TOPMOST,
            0,
            0,
            0,
            0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_FRAMECHANGED);
    }

    public static void ApplyWindows11Styling(Window window, bool darkMode)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        // Only apply dark-mode hint; layered WPF windows (AllowsTransparency=True)
        // draw their own rounded translucent Fluent surface directly.
        int useDark = darkMode ? 1 : 0;
        _ = DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int));
    }

    public static void ShowTopMostNoActivate(Window window)
    {
        window.Topmost = true;
        if (!window.IsVisible)
        {
            window.Show();
        }

        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd != IntPtr.Zero)
        {
            _ = SetWindowPos(
                hwnd,
                HWND_TOPMOST,
                0,
                0,
                0,
                0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_SHOWWINDOW);
        }
    }

    public static void EnsureTopMostNoActivate(Window window, bool force = false)
    {
        if (!window.IsVisible)
        {
            return;
        }

        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero || !IsWindowVisible(hwnd))
        {
            return;
        }

        if (!force && !NeedsTopMostReassert(hwnd))
        {
            return;
        }

        _ = SetWindowPos(
            hwnd,
            HWND_TOPMOST,
            0,
            0,
            0,
            0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
    }

    public static IDisposable StartForegroundTopMostMonitor(Action onExternalForegroundChanged)
    {
        return new ForegroundWinEventMonitor(onExternalForegroundChanged);
    }

    public static Point GetCursorScreenPosition()
    {
        return GetCursorPos(out var pt) ? new Point(pt.X, pt.Y) : new Point(0, 0);
    }

    public static bool IsRunningWithUIAccess()
    {
        IntPtr token = IntPtr.Zero;
        try
        {
            if (!OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, out token))
            {
                return false;
            }

            int uiAccess = 0;
            if (GetTokenInformation(token, TokenUIAccess, out uiAccess, sizeof(int), out _))
            {
                return uiAccess != 0;
            }
        }
        catch
        {
            // Ignore token query failures.
        }
        finally
        {
            if (token != IntPtr.Zero)
            {
                _ = CloseHandle(token);
            }
        }

        return false;
    }

    public static bool IsSystemDarkMode()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int value)
            {
                return value == 0;
            }
        }
        catch
        {
            // Default to dark theme on Windows 11 if registry read fails.
        }

        return true;
    }

    public static Rect GetActiveMonitorWorkAreaDips(Window referenceWindow, IntPtr preferredTargetHwnd = default)
    {
        IntPtr hMonitor = IntPtr.Zero;
        var targetHwnd = preferredTargetHwnd != IntPtr.Zero ? preferredTargetHwnd : GetForegroundWindow();
        if (targetHwnd != IntPtr.Zero)
        {
            hMonitor = MonitorFromWindow(targetHwnd, MONITOR_DEFAULTTONEAREST);
        }

        if (hMonitor == IntPtr.Zero)
        {
            var cursor = GetCursorScreenPosition();
            hMonitor = MonitorFromPoint(new POINT { X = (int)cursor.X, Y = (int)cursor.Y }, MONITOR_DEFAULTTONEAREST);
        }

        return GetMonitorWorkAreaDips(hMonitor, referenceWindow);
    }

    public static Rect GetWindowMonitorWorkAreaDips(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd != IntPtr.Zero)
        {
            var hMonitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            if (hMonitor != IntPtr.Zero)
            {
                return GetMonitorWorkAreaDips(hMonitor, window);
            }
        }

        return GetActiveMonitorWorkAreaDips(window);
    }

    private static Rect GetMonitorWorkAreaDips(IntPtr hMonitor, Window fallbackWindow)
    {
        var (scaleX, scaleY) = GetMonitorDpiScale(hMonitor, fallbackWindow);

        // Query live OS monitor work area directly via GetMonitorInfoW so tablet rotations
        // never read stale cached WinForms.Screen bounds.
        if (hMonitor != IntPtr.Zero)
        {
            var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (GetMonitorInfoW(hMonitor, ref info))
            {
                var rc = info.rcWork;
                return new Rect(
                    rc.Left / scaleX,
                    rc.Top / scaleY,
                    (rc.Right - rc.Left) / scaleX,
                    (rc.Bottom - rc.Top) / scaleY);
            }
        }

        var wa = WinForms.Screen.PrimaryScreen?.WorkingArea ?? new System.Drawing.Rectangle(0, 0, 1280, 720);
        return new Rect(
            wa.Left / scaleX,
            wa.Top / scaleY,
            wa.Width / scaleX,
            wa.Height / scaleY);
    }

    private static (double ScaleX, double ScaleY) GetMonitorDpiScale(IntPtr hMonitor, Window fallbackWindow)
    {
        if (hMonitor != IntPtr.Zero)
        {
            try
            {
                if (GetDpiForMonitor(hMonitor, MDT_EFFECTIVE_DPI, out uint dpiX, out uint dpiY) == 0 &&
                    dpiX >= 96 && dpiY >= 96)
                {
                    return (dpiX / 96.0, dpiY / 96.0);
                }
            }
            catch
            {
                // Fall back to WPF VisualTreeHelper DPI.
            }
        }

        var dpi = VisualTreeHelper.GetDpi(fallbackWindow);
        return (dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0, dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0);
    }

    private static bool NeedsTopMostReassert(IntPtr hwnd)
    {
        var exStyle = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        if ((exStyle & WS_EX_TOPMOST) == 0)
        {
            return true;
        }

        // Walk windows above ours in z-order; if an external visible window overlaps our rect, re-assert topmost.
        if (!GetWindowRect(hwnd, out var selfRect))
        {
            return false;
        }

        IntPtr prev = GetWindow(hwnd, GW_HWNDPREV);
        int guard = 0;
        while (prev != IntPtr.Zero && guard++ < 64)
        {
            if (IsWindowVisible(prev))
            {
                _ = GetWindowThreadProcessId(prev, out uint pid);
                if (pid != OwnProcessId &&
                    GetWindowRect(prev, out var otherRect) &&
                    RectsIntersect(selfRect, otherRect))
                {
                    return true;
                }
            }

            prev = GetWindow(prev, GW_HWNDPREV);
        }

        return false;
    }

    private static bool RectsIntersect(RECT a, RECT b) =>
        a.Left < b.Right && a.Right > b.Left && a.Top < b.Bottom && a.Bottom > b.Top;

    private static IntPtr NoActivateWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_MOUSEACTIVATE)
        {
            handled = true;
            return new IntPtr(MA_NOACTIVATE);
        }

        if (msg == WM_WINDOWPOSCHANGING && lParam != IntPtr.Zero && IsWindowVisible(hwnd))
        {
            var pos = Marshal.PtrToStructure<WINDOWPOS>(lParam);
            bool isHiding = (pos.flags & SWP_HIDEWINDOW) != 0;
            bool changingZOrder = (pos.flags & SWP_NOZORDER) == 0;
            if (!isHiding && changingZOrder && pos.hwndInsertAfter != HWND_TOPMOST)
            {
                pos.hwndInsertAfter = HWND_TOPMOST;
                Marshal.StructureToPtr(pos, lParam, fDeleteOld: false);
            }
        }

        return IntPtr.Zero;
    }

    private sealed class ForegroundWinEventMonitor : IDisposable
    {
        private readonly Action _callback;
        private readonly WinEventDelegate _proc;
        private IntPtr _foregroundHook;
        private IntPtr _minimizeEndHook;
        private bool _disposed;

        public ForegroundWinEventMonitor(Action callback)
        {
            _callback = callback;
            _proc = OnWinEvent;

            _foregroundHook = SetWinEventHook(
                EVENT_SYSTEM_FOREGROUND,
                EVENT_SYSTEM_FOREGROUND,
                IntPtr.Zero,
                _proc,
                0,
                0,
                WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);

            _minimizeEndHook = SetWinEventHook(
                EVENT_SYSTEM_SWITCHEND,
                EVENT_SYSTEM_MINIMIZEEND,
                IntPtr.Zero,
                _proc,
                0,
                0,
                WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        }

        private void OnWinEvent(
            IntPtr hWinEventHook,
            uint eventType,
            IntPtr hwnd,
            int idObject,
            int idChild,
            uint dwEventThread,
            uint dwmsEventTime)
        {
            if (_disposed)
            {
                return;
            }

            if (eventType is EVENT_SYSTEM_FOREGROUND or EVENT_SYSTEM_SWITCHEND or EVENT_SYSTEM_MINIMIZEEND)
            {
                _callback();
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_foregroundHook != IntPtr.Zero)
            {
                _ = UnhookWinEvent(_foregroundHook);
                _foregroundHook = IntPtr.Zero;
            }

            if (_minimizeEndHook != IntPtr.Zero)
            {
                _ = UnhookWinEvent(_minimizeEndHook);
                _minimizeEndHook = IntPtr.Zero;
            }
        }
    }

    private static IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex) =>
        IntPtr.Size == 8 ? GetWindowLongPtr64(hWnd, nIndex) : new IntPtr(GetWindowLong32(hWnd, nIndex));

    private static IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong) =>
        IntPtr.Size == 8 ? SetWindowLongPtr64(hWnd, nIndex, dwNewLong) : new IntPtr(SetWindowLong32(hWnd, nIndex, dwNewLong.ToInt32()));

    private delegate void WinEventDelegate(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime);

    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWPOS
    {
        public IntPtr hwnd;
        public IntPtr hwndInsertAfter;
        public int x;
        public int y;
        public int cx;
        public int cy;
        public uint flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLong", SetLastError = true)]
    private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLong", SetLastError = true)]
    private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int X,
        int Y,
        int cx,
        int cy,
        uint uFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfoW(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(
        uint eventMin,
        uint eventMax,
        IntPtr hmodWinEventProc,
        WinEventDelegate lpfnWinEventProc,
        uint idProcess,
        uint idThread,
        uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private const uint TOKEN_QUERY = 0x0008;
    private const int TokenUIAccess = 26;

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr processHandle, uint desiredAccess, out IntPtr tokenHandle);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(
        IntPtr tokenHandle,
        int tokenInformationClass,
        out int tokenInformation,
        int tokenInformationLength,
        out int returnLength);
}
