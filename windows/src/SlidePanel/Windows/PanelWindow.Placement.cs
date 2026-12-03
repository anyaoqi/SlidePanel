using System;
using System.Drawing;
using System.Linq;
using System.Windows;
using System.Windows.Controls.Primitives;
using Point = System.Drawing.Point;

namespace SlidePanel.Windows;

public partial class PanelWindow
{
    private sealed record WindowGesture(Thumb Grip, Point Start, Rectangle Bounds, PanelDisplay Display,
        FloatingPosition? Floating, double Width, double? Height, double DockTop);

    private WindowGesture? gesture;
    private bool movedWindow;

    private void GripStarted(object sender, DragStartedEventArgs e)
    {
        if (monitor is null || motion.IsMoving) return;
        var grip = (Thumb)sender;
        var origin = grip.PointToScreen(new System.Windows.Point(e.HorizontalOffset, e.VerticalOffset));
        gesture = new WindowGesture(grip, new Point((int)Math.Round(origin.X), (int)Math.Round(origin.Y)), openBounds, monitor,
            settings.Floating, settings.Width, settings.Height, settings.DockTop);
        movedWindow = false;
    }

    private void GripDragged(object sender, DragDeltaEventArgs e) => DragGripTo(Desktop.Pointer);

    private bool IsTitleGrip(Thumb grip) =>
        grip == TitleGrip || grip == SettingsTitleGrip || grip == HomeTitleGrip;

    private void DragGripTo(Point pointer)
    {
        if (gesture is not { } drag) return;
        var display = drag.Display;
        var bounds = drag.Bounds;
        int dx = pointer.X - drag.Start.X;
        int dy = pointer.Y - drag.Start.Y;
        if (IsTitleGrip(drag.Grip))
        {
            if (!movedWindow && Math.Abs(dx) < display.Pixels(SystemParameters.MinimumHorizontalDragDistance) &&
                Math.Abs(dy) < display.Pixels(SystemParameters.MinimumVerticalDragDistance)) return;
            movedWindow = true;
            var target = displays.FirstOrDefault(item => item.Bounds.Contains(pointer)) ?? monitor ?? display;
            int width = Math.Min(target.WorkArea.Width, target.PlacementPixels(settings.Width));
            int x = pointer.X - (int)Math.Round((drag.Start.X - bounds.Left) * (double)width / bounds.Width);
            int y = pointer.Y - target.PlacementPixels(display.Dips(drag.Start.Y - bounds.Top));
            var placed = target.FloatBounds(x, y, width, target.PlacementPixels(settings.Height ?? 640));
            RememberFloat(target, placed);
            var snap = target.SnapSide(pointer, placed);
            Status.Text = snap switch
            {
                DockSide.Left => "松开以停靠到左侧",
                DockSide.Right => "松开以停靠到右侧",
                _ => "浮动窗口 · 拖到屏幕左右边缘可停靠"
            };
        }
        else
            ResizeFromGrip(drag, dx, dy);
        PlaceCurrent();
    }

    private void ResizeFromGrip(WindowGesture drag, int dx, int dy)
    {
        var display = drag.Display;
        var bounds = drag.Bounds;
        var grip = drag.Grip;
        bool adjustWidth = grip != TopGrip && grip != BottomGrip;
        bool adjustHeight = grip != SizeGrip;
        bool fromLeft = grip == SizeGrip
            ? drag.Floating is null && settings.Side == DockSide.Right
            : grip == TopLeftGrip || grip == BottomLeftGrip;
        bool fromTop = grip == TopGrip || grip == TopLeftGrip || grip == TopRightGrip;

        int width = bounds.Width;
        if (adjustWidth)
        {
            int available = fromLeft ? bounds.Right - display.WorkArea.Left : display.WorkArea.Right - bounds.Left;
            int maximum = Math.Min(available, display.PlacementPixels(1200));
            width = Math.Clamp(width + (fromLeft ? -dx : dx), Math.Min(maximum, display.PlacementPixels(440)), maximum);
            settings.Width = width == bounds.Width ? drag.Width : display.Dips(width);
        }

        var area = drag.Floating is null ? display.OpenBounds(settings.Side, bounds.Width) : display.WorkArea;
        int height = bounds.Height;
        if (adjustHeight)
        {
            int available = fromTop ? bounds.Bottom - area.Top : area.Bottom - bounds.Top;
            height = Math.Clamp(height + (fromTop ? -dy : dy), Math.Min(available, display.PlacementPixels(320)), available);
            settings.Height = height == bounds.Height ? drag.Height : Math.Max(320, display.Dips(height));
        }

        int x = adjustWidth && fromLeft ? bounds.Right - width : bounds.Left;
        int y = adjustHeight && fromTop ? bounds.Bottom - height : bounds.Top;
        if (drag.Floating is not null)
            RememberFloat(display, new Rectangle(x, y, width, height));
        else if (adjustHeight)
            settings.DockTop = y == bounds.Top ? drag.DockTop : display.Dips(y - area.Top);
    }

    private void RememberFloat(PanelDisplay display, Rectangle bounds)
    {
        monitor = display;
        settings.Floating = new(display.Name, display.Dips(bounds.Left - display.WorkArea.Left),
            display.Dips(bounds.Top - display.WorkArea.Top));
    }

    private void GripCompleted(object sender, DragCompletedEventArgs e)
    {
        // Moving the HWND can deliver a final mouse move after button-up. Thumb then reports capture loss.
        bool interrupted = e.Canceled && System.Windows.Input.Mouse.LeftButton == System.Windows.Input.MouseButtonState.Pressed;
        FinishGrip(Desktop.Pointer, interrupted);
    }

    private void FinishGrip(Point pointer, bool canceled)
    {
        if (gesture is not { } drag) return;
        if (!canceled && (pointer != drag.Start || openBounds != drag.Bounds)) DragGripTo(pointer);
        gesture = null;
        if (canceled)
        {
            monitor = displays.FirstOrDefault(item => item.Name == drag.Display.Name) ?? monitor;
            settings.Floating = drag.Floating;
            settings.Width = drag.Width;
            settings.Height = drag.Height;
            settings.DockTop = drag.DockTop;
        }
        else if (movedWindow && monitor?.SnapSide(pointer, openBounds) is { } side)
        {
            settings.Side = side;
            settings.Floating = null;
            PinButton.IsChecked = false;
            pointerEnteredPanel = true;
            outsideAt = null;
            settings.DockTop = settings.Height is null ? 0 :
                Math.Max(0, monitor.Dips(openBounds.Top - monitor.OpenBounds(side, openBounds.Width).Top));
        }
        if (movedWindow) Status.Text = "";
        movedWindow = false;
        PlaceCurrent();
        UpdatePlacementControls();
        QueueSave();
    }

    private void PlaceCurrent()
    {
        if (monitor is null || !visible) return;
        Arrange(monitor);
        Place(openBounds.Left, show: false);
    }

    private void SelectPlacement(string placement)
    {
        if (monitor is null) return;
        if (placement == "Float")
        {
            if (settings.Floating is null)
            {
                var size = monitor.FloatBounds(0, 0, monitor.PlacementPixels(settings.Width), monitor.PlacementPixels(settings.Height ?? 640));
                RememberFloat(monitor, new Rectangle(monitor.WorkArea.Left + (monitor.WorkArea.Width - size.Width) / 2,
                    monitor.WorkArea.Top + (monitor.WorkArea.Height - size.Height) / 2, size.Width, size.Height));
            }
        }
        else if (Enum.TryParse<DockSide>(placement, out var side))
        {
            settings.Side = side;
            settings.Floating = null;
        }
        PlaceCurrent();
        UpdatePlacementControls();
        QueueSave();
    }

    private void UpdatePlacementControls()
    {
        bool floating = settings.Floating is not null;
        bool left = settings.Side == DockSide.Left;
        CollapseButton.Content = floating ? "\uE70D" : left ? "\uE76B" : "\uE76C";
        UpdateCollapseButtonHint();
        PinButton.Visibility = floating ? Visibility.Collapsed : Visibility.Visible;
        bool gripRight = floating || left;
        SizeGrip.HorizontalAlignment = gripRight ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        // A native WebView covers WPF hit targets. Reserve its exposed resize edge.
        PageHost.Margin = new Thickness(0, 0, gripRight ? SizeGrip.Width : 0, 0);
        TopLeftGrip.Visibility = BottomLeftGrip.Visibility = floating || !left ? Visibility.Visible : Visibility.Collapsed;
        TopRightGrip.Visibility = BottomRightGrip.Visibility = floating || left ? Visibility.Visible : Visibility.Collapsed;
        if (SettingsOpen) RefreshSettingsPage();
    }
}
