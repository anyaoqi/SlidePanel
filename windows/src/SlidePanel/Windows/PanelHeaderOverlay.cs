using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Rectangle = System.Drawing.Rectangle;

namespace SlidePanel.Windows;

/// <summary>
/// Transparent owned window hosting the floating header above native WebView2 child HWNDs.
/// </summary>
internal sealed class PanelHeaderOverlay : Window
{
    private readonly Grid clipRoot;
    private readonly Border headerSlot;
    private readonly TranslateTransform slideTransform = new();
    private IntPtr handle;
    private Rectangle? placement;
    private int animationToken;
    private bool targetShown;
    private bool animating;

    public IntPtr Handle => handle != IntPtr.Zero ? handle : (handle = new WindowInteropHelper(this).Handle);
    public Rectangle CurrentBounds => placement ?? Rectangle.Empty;

    public PanelHeaderOverlay(PanelWindow owner, Action<object, KeyEventArgs> keyForwarder, ExecutedRoutedEventHandler clearHandler)
    {
        Owner = owner;
        Title = "SlidePanel 顶部栏";
        Width = 400;
        Height = 96;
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
        FontSize = 13;
        Resources.MergedDictionaries.Add(owner.AppearanceResources);

        CommandBindings.Add(new CommandBinding(PanelWindow.ClearFieldCommand, clearHandler));
        PreviewKeyDown += (s, e) => keyForwarder(s, e);

        headerSlot = new Border
        {
            VerticalAlignment = VerticalAlignment.Top,
            Opacity = 0,
            RenderTransform = slideTransform
        };

        clipRoot = new Grid
        {
            ClipToBounds = true,
            Background = Brushes.Transparent
        };
        clipRoot.Children.Add(headerSlot);
        Content = clipRoot;
    }

    public void AttachHeader(UIElement? header)
    {
        if (ReferenceEquals(headerSlot.Child, header))
            return;
        headerSlot.Child = header;
    }

    public double MeasureHeaderDipHeight(double contentWidthDips)
    {
        if (headerSlot.Child is not FrameworkElement element)
            return 76;
        element.Measure(new Size(Math.Max(120, contentWidthDips), double.PositiveInfinity));
        return Math.Max(68, element.DesiredSize.Height);
    }

    public void ShowAt(Rectangle bounds)
    {
        IntPtr hwnd = new WindowInteropHelper(this).EnsureHandle();
        handle = hwnd;
        if (!IsVisible)
            Show();
        if (placement != bounds)
        {
            Desktop.SetWindowPos(hwnd, Desktop.Topmost, bounds.X, bounds.Y, bounds.Width, bounds.Height,
                Desktop.NoActivate | Desktop.NoOwnerZOrder | Desktop.Show);
            placement = bounds;
        }
    }

    public void Animate(bool show, double cardHeightDips, bool activateOnShow = false)
    {
        targetShown = show;
        int token = ++animationToken;
        double hiddenY = -(cardHeightDips + 10);
        bool currentlyActive = IsVisible && (animating || headerSlot.Opacity > 0.01);
        double fromY = show && !currentlyActive ? hiddenY : slideTransform.Value.OffsetY;
        double toY = show ? 0 : hiddenY;
        double fromOpacity = show && !currentlyActive ? 0 : headerSlot.Opacity;
        double toOpacity = show ? 1 : 0;
        animating = true;

        if (show)
        {
            headerSlot.IsHitTestVisible = true;
            if (activateOnShow && handle != IntPtr.Zero)
                Desktop.SetForegroundWindow(handle);
        }
        else
        {
            headerSlot.IsHitTestVisible = false;
        }

        if (!SystemParameters.ClientAreaAnimation)
        {
            if (!show)
            {
                HideOverlay();
                return;
            }

            animating = false;
            slideTransform.BeginAnimation(TranslateTransform.YProperty, null);
            headerSlot.BeginAnimation(OpacityProperty, null);
            slideTransform.Y = 0;
            headerSlot.Opacity = 1;
            return;
        }

        var duration = TimeSpan.FromMilliseconds(220);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var slide = new DoubleAnimation(fromY, toY, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop };
        var fade = new DoubleAnimation(fromOpacity, toOpacity, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop };
        slide.Completed += (_, _) =>
        {
            if (token != animationToken)
                return;
            animating = false;
            slideTransform.BeginAnimation(TranslateTransform.YProperty, null);
            headerSlot.BeginAnimation(OpacityProperty, null);
            slideTransform.Y = toY;
            headerSlot.Opacity = toOpacity;
            if (!targetShown)
                HideOverlay();
        };
        slideTransform.BeginAnimation(TranslateTransform.YProperty, slide);
        headerSlot.BeginAnimation(OpacityProperty, fade);
    }

    public void HideOverlay()
    {
        targetShown = false;
        animating = false;
        animationToken++;
        slideTransform.BeginAnimation(TranslateTransform.YProperty, null);
        headerSlot.BeginAnimation(OpacityProperty, null);
        slideTransform.Y = 0;
        headerSlot.Opacity = 0;
        headerSlot.IsHitTestVisible = false;
        placement = null;
        if (handle != IntPtr.Zero)
            Desktop.SetWindowPos(handle, IntPtr.Zero, 0, 0, 0, 0,
                Desktop.NoActivate | Desktop.NoZOrder | Desktop.NoSize | Desktop.NoMove | Desktop.Hide);
        if (IsVisible)
            Hide();
    }
}
