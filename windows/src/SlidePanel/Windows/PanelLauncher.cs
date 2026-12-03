using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Rectangle = System.Drawing.Rectangle;

namespace SlidePanel.Windows;

internal sealed class PanelLauncher : Window
{
    private const int ButtonSize = 34;
    private readonly Button arrow;
    private Rectangle? placement;
    public IntPtr Handle => new WindowInteropHelper(this).Handle;

    public PanelLauncher(PanelWindow owner, Action expand)
    {
        Title = "展开 SlidePanel";
        Width = Height = ButtonSize;
        Left = Top = -32000;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
        Resources.MergedDictionaries.Add(owner.AppearanceResources);

        arrow = new Button
        {
            Style = (Style)owner.FindResource("RailButton"),
            Margin = new Thickness(0),
            ToolTip = "展开面板 (Ctrl+Shift+Space)"
        };
        AutomationProperties.SetName(arrow, "展开面板");
        arrow.Click += (_, _) => expand();
        var face = new Border
        {
            CornerRadius = new CornerRadius(9),
            BorderThickness = new Thickness(1),
            Child = arrow
        };
        face.SetResourceReference(Border.BackgroundProperty, "PopupSurface");
        face.SetResourceReference(Border.BorderBrushProperty, "Outline");
        Content = face;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        HwndSource.FromHwnd(Handle).AddHook(WindowMessage);
    }

    private static IntPtr WindowMessage(IntPtr handle, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != Desktop.MouseActivateMessage)
            return IntPtr.Zero;
        handled = true;
        return new IntPtr(Desktop.NoMouseActivate);
    }

    public void SetShortcutHint(string? keys) =>
        arrow.ToolTip = keys is null ? "展开面板" : $"展开面板 ({keys})";

    public void Place(PanelDisplay display, DockSide side)
    {
        bool left = side == DockSide.Left;
        arrow.Content = left ? "\uE76C" : "\uE76B";
        var area = display.WorkArea;
        int size = display.Pixels(ButtonSize);
        int inset = display.Pixels(6);
        // Leave the caption controls of maximized windows accessible.
        int top = Math.Min(display.Pixels(48), Math.Max(0, area.Height - size));
        var bounds = new Rectangle(left ? area.Left + inset : area.Right - size - inset,
            area.Top + top, size, size);
        if (placement != bounds)
        {
            var handle = new WindowInteropHelper(this).EnsureHandle();
            Desktop.SetWindowPos(handle, Desktop.Topmost, bounds.X, bounds.Y, bounds.Width, bounds.Height,
                Desktop.NoActivate | Desktop.NoOwnerZOrder);
            placement = bounds;
        }
        if (!IsVisible)
            Show();
    }
}
