using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;

namespace SlidePanel.Windows;

internal static class Desktop
{
    private const uint SystemBackdropType = 38;
    private const uint WindowCornerPreference = 33;
    private const uint UseImmersiveDarkMode = 20;
    private const int NoBackdrop = 1;
    private const int DesktopAcrylic = 3;
    private const int RoundCorners = 2;

    internal const int HotKeyMessage = 0x0312;
    internal const int ActivateMessage = 0x0006;
    internal const int MouseActivateMessage = 0x0021;
    internal const int NoMouseActivate = 3;
    internal const int DisplayChangeMessage = 0x007e;
    internal const int SettingChangeMessage = 0x001a;
    internal const int ThemeChangedMessage = 0x031a;
    internal const int DpiChangedMessage = 0x02e0;
    internal static IntPtr Topmost => new(-1);
    internal const uint NoActivate = 0x0010;
    internal const uint NoSize = 0x0001;
    internal const uint NoMove = 0x0002;
    internal const uint NoZOrder = 0x0004;
    internal const uint Show = 0x0040;
    internal const uint Hide = 0x0080;
    internal const uint NoOwnerZOrder = 0x0200;

    internal static Point Pointer => Forms.Cursor.Position;
    internal static IntPtr ForegroundWindow => GetForegroundWindow();

    internal static bool SetAcrylic(IntPtr hwnd, bool enable, bool dark)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621))
            return false;

        DwmSetWindowAttribute(hwnd, UseImmersiveDarkMode, dark ? 1 : 0, sizeof(int));
        DwmSetWindowAttribute(hwnd, WindowCornerPreference, RoundCorners, sizeof(int));
        if (enable && DwmSetWindowAttribute(hwnd, SystemBackdropType, DesktopAcrylic, sizeof(int)) == 0 &&
            DwmExtendFrameIntoClientArea(hwnd, new FrameMargins(-1, -1, -1, -1)) == 0)
            return true;

        DwmSetWindowAttribute(hwnd, SystemBackdropType, NoBackdrop, sizeof(int));
        DwmExtendFrameIntoClientArea(hwnd, new FrameMargins(0, 0, 0, 0));
        return false;
    }

    internal static bool ForegroundBelongsTo(IntPtr hwnd) => WindowBelongsTo(hwnd, ForegroundWindow);

    internal static bool IsOwnedPopup(IntPtr hwnd, IntPtr window) =>
        window != IntPtr.Zero && window != hwnd && !IsChild(hwnd, window) && WindowBelongsTo(hwnd, window);

    internal static bool WindowBelongsTo(IntPtr parent, IntPtr window)
    {
        // WebView2 dialogs can be owned by a child HWND instead of the WPF window.
        while (window != IntPtr.Zero)
        {
            if (window == parent || IsChild(parent, window))
                return true;
            window = GetWindow(window, 4); // GW_OWNER
        }
        return false;
    }

    internal static bool CanRestoreFocus(IntPtr window) =>
        window != IntPtr.Zero && IsWindowVisible(window) && !IsIconic(window);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hwnd, uint relation);

    [DllImport("user32.dll")]
    private static extern bool IsChild(IntPtr parent, IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr window);

    internal static PanelDisplay[] ReadDisplays() => Forms.Screen.AllScreens.Select(screen =>
    {
        Rectangle area = screen.WorkingArea;
        var bounds = screen.Bounds;
        var data = new AppBarData
        {
            Size = (uint)Marshal.SizeOf<AppBarData>(),
            Bounds = new NativeRect(bounds)
        };
        // Reserve the reveal strip of an auto-hidden taskbar if Windows reports a full work area.
        for (uint edge = 0; edge < 4; edge++)
        {
            data.Edge = edge;
            if (SHAppBarMessage(0x0b, ref data) == 0)
                continue;
            area = Rectangle.FromLTRB(
                edge == 0 && area.Left == bounds.Left ? area.Left + 2 : area.Left,
                edge == 1 && area.Top == bounds.Top ? area.Top + 2 : area.Top,
                edge == 2 && area.Right == bounds.Right ? area.Right - 2 : area.Right,
                edge == 3 && area.Bottom == bounds.Bottom ? area.Bottom - 2 : area.Bottom);
        }
        var handle = MonitorFromPoint(new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2), 2);
        return new PanelDisplay(screen.DeviceName, bounds, area,
            GetScaleFactorForMonitor(handle, out int scale) == 0 && scale > 0 ? scale : 100);
    }).ToArray();

    internal static bool ForegroundIsFullscreen(Rectangle screen, IntPtr panel)
    {
        IntPtr window = GetForegroundWindow();
        if (window == IntPtr.Zero || window == panel || window == GetShellWindow() || IsZoomed(window))
            return false;
        return DwmGetWindowAttribute(window, 9, out var frame, Marshal.SizeOf<NativeRect>()) == 0 &&
            frame.Left == screen.Left && frame.Top == screen.Top &&
            frame.Right == screen.Right && frame.Bottom == screen.Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect(Rectangle rectangle)
    {
        public int Left = rectangle.Left;
        public int Top = rectangle.Top;
        public int Right = rectangle.Right;
        public int Bottom = rectangle.Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct FrameMargins(int left, int right, int top, int bottom)
    {
        public readonly int Left = left;
        public readonly int Right = right;
        public readonly int Top = top;
        public readonly int Bottom = bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AppBarData
    {
        public uint Size;
        public IntPtr Window;
        public uint Callback;
        public uint Edge;
        public NativeRect Bounds;
        public IntPtr Parameter;
    }

    [DllImport("shell32.dll")]
    private static extern nuint SHAppBarMessage(uint message, ref AppBarData data);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, uint attribute, out NativeRect value, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, uint attribute, in int value, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, in FrameMargins margins);

    [DllImport("user32.dll")]
    private static extern IntPtr GetShellWindow();

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(Point point, uint flags);

    [DllImport("shcore.dll")]
    private static extern int GetScaleFactorForMonitor(IntPtr monitor, out int scale);

    [DllImport("user32.dll")]
    internal static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    internal static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    internal static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    internal static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint virtualKey);

    [DllImport("user32.dll")]
    internal static extern bool UnregisterHotKey(IntPtr hwnd, int id);
}
