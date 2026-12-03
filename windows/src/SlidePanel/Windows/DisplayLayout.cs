using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace SlidePanel.Windows;

internal enum DockSide { Right, Left }
internal enum EdgeTrigger { Edge, TopCorner, BottomCorner, ShortcutOnly }
internal sealed record FloatingPosition(string Display, double Left, double Top);

internal sealed record PanelDisplay(string Name, Rectangle Bounds, Rectangle WorkArea, int ScalePercent = 100)
{
    public int Pixels(double dip) => (int)Math.Ceiling(dip * ScalePercent / 100);
    public int PlacementPixels(double dip) => (int)Math.Round(dip * ScalePercent / 100);
    public double Dips(int pixels) => pixels * 100d / ScalePercent;

    public bool NearSide(Point point, DockSide side, int distance) =>
        side == DockSide.Left ? point.X < Bounds.Left + distance : point.X >= Bounds.Right - distance;

    public bool CanTrigger(Point point, DockSide side, EdgeTrigger trigger, int distance,
        int cornerHeight, IReadOnlyList<PanelDisplay> displays)
    {
        if (trigger == EdgeTrigger.ShortcutOnly || !WorkArea.Contains(point) || !NearSide(point, side, distance))
            return false;

        bool touchesSide = side == DockSide.Left ? WorkArea.Left == Bounds.Left : WorkArea.Right == Bounds.Right;
        if (!touchesSide)
            return false;

        int beside = side == DockSide.Left ? Bounds.Left - 1 : Bounds.Right;
        if (displays.Any(other => other.Name != Name && other.Bounds.Contains(beside, point.Y)))
            return false;

        return trigger switch
        {
            EdgeTrigger.TopCorner => point.Y < WorkArea.Top + cornerHeight,
            EdgeTrigger.BottomCorner => point.Y >= WorkArea.Bottom - cornerHeight,
            _ => point.Y >= WorkArea.Top + cornerHeight && point.Y < WorkArea.Bottom - cornerHeight
        };
    }

    public Rectangle OpenBounds(DockSide side, int desiredWidth, int? desiredHeight = null, int offsetTop = 0)
    {
        int width = Math.Clamp(desiredWidth, 1, WorkArea.Width);
        int margin = Math.Min(8, WorkArea.Height / 4);
        int x = side == DockSide.Left ? WorkArea.Left : WorkArea.Right - width;
        int available = WorkArea.Height - 2 * margin;
        int height = Math.Clamp(desiredHeight ?? available, 1, available);
        int top = Math.Clamp(offsetTop, 0, available - height);
        return new Rectangle(x, WorkArea.Top + margin + top, width, height);
    }

    public Rectangle FloatBounds(int x, int y, int desiredWidth, int desiredHeight)
    {
        int width = Math.Clamp(desiredWidth, 1, WorkArea.Width);
        int height = Math.Clamp(desiredHeight, 1, WorkArea.Height);
        return new Rectangle(Math.Clamp(x, WorkArea.Left, WorkArea.Right - width),
            Math.Clamp(y, WorkArea.Top, WorkArea.Bottom - height), width, height);
    }

    public DockSide? SnapSide(Point pointer, Rectangle panel)
    {
        if (!Bounds.Contains(pointer) || pointer.Y < WorkArea.Top || pointer.Y >= WorkArea.Bottom)
            return null;
        int left = Math.Max(0, panel.Left - WorkArea.Left);
        int right = Math.Max(0, WorkArea.Right - panel.Right);
        if (Math.Min(left, right) > Pixels(16)) return null;
        if (left == right)
            return pointer.X < WorkArea.Left + WorkArea.Width / 2 ? DockSide.Left : DockSide.Right;
        return left < right ? DockSide.Left : DockSide.Right;
    }

    public bool CanSlide(DockSide side, Rectangle open, IReadOnlyList<PanelDisplay> displays)
    {
        bool touchesSide = side == DockSide.Left ? open.Left == Bounds.Left : open.Right == Bounds.Right;
        var sweep = new Rectangle(SlideX(side, open, 0), open.Top, open.Width, open.Height);
        return touchesSide && !displays.Any(other => other.Name != Name && sweep.IntersectsWith(other.Bounds));
    }

    public static int SlideX(DockSide side, Rectangle open, double revealed)
    {
        int hiddenWidth = (int)Math.Round(open.Width * (1 - revealed));
        return open.X + (side == DockSide.Left ? -hiddenWidth : hiddenWidth);
    }
}
