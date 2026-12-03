using System;
using System.Drawing;
using SlidePanel.Interaction;
using SlidePanel.Windows;

var primary = new PanelDisplay("Primary", new(0, 0, 1920, 1080), new(0, 0, 1920, 1040));
var left = new PanelDisplay("Left", new(-2560, -200, 2560, 1440), new(-2560, -200, 2560, 1440), 150);
PanelDisplay[] displays = [primary, left];

Check(Hits(left, new(-2560, 500), DockSide.Left), "negative-coordinate left edge");
Check(Hits(primary, new(1919, 500), DockSide.Right), "primary right edge");
Check(!Hits(primary, new(0, 500), DockSide.Left), "shared seam is excluded");
Check(Hits(left, new(-1, -100), DockSide.Right), "exposed part of a partially shared seam works");
Check(!Hits(left, new(-2560, -200), DockSide.Left), "ordinary edge avoids corners");
Check(Hits(left, new(-2560, -200), DockSide.Left, EdgeTrigger.TopCorner), "left top corner");
Check(Hits(primary, new(1919, 1039), DockSide.Right, EdgeTrigger.BottomCorner), "bottom corner respects taskbar");
Check(!Hits(primary, new(1919, 1079), DockSide.Right, EdgeTrigger.BottomCorner), "taskbar never triggers");
Check(!Hits(primary, new(1919, 500), DockSide.Right, EdgeTrigger.ShortcutOnly), "keyboard-only disables pointer");
Check(left.Pixels(2) == 3 && left.Pixels(16) == 24, "150 percent scales the trigger");
var reserved = primary with { WorkArea = Rectangle.FromLTRB(0, 0, 1918, 1040) };
Check(!Hits(reserved, new(1919, 500), DockSide.Right), "auto-hide reveal strip stays available");

var leftOpen = left.OpenBounds(DockSide.Left, 930);
var rightOpen = primary.OpenBounds(DockSide.Right, 620);
Check(leftOpen.X == -2560 && leftOpen.Width == 930 && rightOpen.X == 1300, "placement follows scale and side");
Check(left.CanSlide(DockSide.Left, leftOpen, displays), "external left slide is safe");
Check(primary.CanSlide(DockSide.Right, rightOpen, displays), "external right slide is safe");
Check(!left.CanSlide(DockSide.Right, left.OpenBounds(DockSide.Right, 930), displays),
    "partially shared display never receives a moving panel");
Check(PanelDisplay.SlideX(DockSide.Left, leftOpen, 0) == -3490 &&
    PanelDisplay.SlideX(DockSide.Right, rightOpen, 0) == 1920, "hidden endpoints go outward on both sides");

var shortDock = primary.OpenBounds(DockSide.Right, 520, 400, 110);
Check(shortDock == new Rectangle(1400, 118, 520, 400), "short dock retains vertical offset");
Check(primary.OpenBounds(DockSide.Left, 500, 400, 3000).Bottom == 1032,
    "docked height stays inside the work area");
Check(primary.OpenBounds(DockSide.Right, 520, 5000, 110).Height == rightOpen.Height,
    "oversized dock fits a smaller monitor");
Check(left.FloatBounds(-2800, -500, 900, 560) == new Rectangle(-2560, -200, 900, 560),
    "floating window clamps on negative-coordinate screens");
Check(primary.FloatBounds(1800, 950, 640, 1000).Bottom == 1040 &&
    primary.FloatBounds(1800, 950, 640, 1000).Right == 1920, "floating window stays clear of the taskbar");
Check(left.SnapSide(new(-2240, 50), new(-2540, 20, 600, 500)) == DockSide.Left &&
    left.SnapSide(new(-300, 50), new(-610, 20, 600, 500)) == DockSide.Right,
    "either window edge snaps with the pointer in the middle of the title at 150 percent");
Check(left.SnapSide(new(-1000, 50), new(-1300, 20, 600, 500)) is null &&
    left.SnapSide(new(-1, left.WorkArea.Bottom), left.WorkArea) is null,
    "release away from a side or outside the work-area height stays floating");
Check(primary.SnapSide(new(1800, 50), primary.WorkArea) == DockSide.Right,
    "a full-width window chooses the side nearest the pointer");
Check(left.Dips(left.Pixels(640)) == 640, "floating dimensions round-trip at 150 percent");
var highDpi = primary with { ScalePercent = 175 };
Check(highDpi.PlacementPixels(highDpi.Dips(29)) == 29,
    "fractional logical offsets restore to the original physical pixel");

foreach (double reverseAt in new[] { .05, .10, .15 })
{
    var motion = new PanelMotion();
    motion.Retarget(true, 0, 0);
    motion.Retarget(false, 1, .2);
    double before = motion.Advance(1 + reverseAt);
    motion.Retarget(true, 1 + reverseAt, .26);
    Check(Math.Abs(motion.Advance(1 + reverseAt) - before) < 1e-9 &&
        motion.Advance(1.5) == 1, $"retarget is continuous at {reverseAt * 1000} ms");
}

bool Hits(PanelDisplay display, Point point, DockSide side, EdgeTrigger trigger = EdgeTrigger.Edge) =>
    display.CanTrigger(point, side, trigger, display.Pixels(2), display.Pixels(16), displays);

static void Check(bool condition, string name)
{
    if (!condition)
        throw new InvalidOperationException(name);
    Console.WriteLine($"PASS {name}");
}
