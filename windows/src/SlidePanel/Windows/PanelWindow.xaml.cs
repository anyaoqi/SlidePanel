using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using SlidePanel.Browser;
using SlidePanel.Interaction;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace SlidePanel.Windows;

public partial class PanelWindow : Window
{
    public static readonly RoutedUICommand ClearFieldCommand = new("清空", "ClearField", typeof(PanelWindow));

    private static readonly TimeSpan IdlePoll = TimeSpan.FromMilliseconds(40);
    private static readonly TimeSpan EdgePoll = TimeSpan.FromMilliseconds(10);
    private static readonly TimeSpan PassivePoll = TimeSpan.FromMilliseconds(250);
    private const double HeaderRevealDip = 32;
    private const double HeaderHideGraceDip = 12;
    private const double HeaderHideDelay = .35;

    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly PanelMotion motion = new();
    private readonly DispatcherTimer pointerTimer = new(DispatcherPriority.Input);
    private readonly DispatcherTimer saveTimer = new(DispatcherPriority.Background)
    {
        Interval = TimeSpan.FromMilliseconds(350)
    };
    private readonly DispatcherTimer statusClearTimer = new(DispatcherPriority.Background)
    {
        Interval = TimeSpan.FromMilliseconds(2600)
    };
    private readonly string dataDirectory = WorkspaceStore.DataDirectory;
    private readonly PadWorkspace workspace;
    private readonly Forms.NotifyIcon tray;
    private readonly WorkspaceStore store;
    private readonly WorkspaceSettings settings;
    private readonly BingWallpaper bingWallpaper;

    private HwndSource? source;
    private IntPtr hwnd;
    private PanelLauncher? launcher;
    private PanelHeaderOverlay? headerOverlay;
    private PanelDisplay[] displays = [];
    private PanelDisplay? monitor;
    private Rectangle openBounds;
    private bool canSlide;
    private bool visible;
    private bool rendering;
    private bool dialogOpen;
    private ContextMenu? tabMenu;
    private bool closing;
    private bool workspaceLoaded;
    private bool sessionActivated;
    private bool pointerEnteredPanel;
    private bool reverseOnReturn;
    private bool inhibitUntilLeave;
    private double explicitOpenUntil;
    private double? approachAt;
    private double? outsideAt;
    private string? approachMonitor;
    private Rectangle? lastPlacement;
    private bool displayRefreshQueued;
    private double refreshDisplaysAt;
    private bool headerShown;
    private double? headerHideAt;
    private int shortcutId;
    private IntPtr previousForeground;
    private bool returnFocusOnHide;

    private double Now => clock.Elapsed.TotalSeconds;
    private BrowserTab? Current => workspace.Active;

    public PanelWindow()
    {
        InitializeComponent();
        store = new WorkspaceStore(Path.Combine(dataDirectory, "workspace.json"));
        settings = store.Read();
        Resources.MergedDictionaries.Add(AppearanceResources);
        ApplyAppearance();
        defaultHomeSites = CreateHomePresets();
        InitializeSearchMenu();
        UpdatePlacementControls();

        workspace = new PadWorkspace(PageHost, dataDirectory);
        bingWallpaper = new BingWallpaper(dataDirectory);
        bingWallpaper.ImageChanged += (image, copyright) =>
        {
            HomeWallpaperBrush.ImageSource = image;
            HomeWallpaperCaption.Text = copyright ?? "";
            UpdateWallpaperLayerVisibility();
        };
        ApplyBrowserTheme();
        Tabs.ItemsSource = workspace.Tabs;
        workspace.SelectRequested += tab => Tabs.SelectedItem = tab;
        workspace.Changed += UpdateBrowserControls;
        workspace.ViewReady += tab =>
        {
            if (visible && Desktop.ForegroundBelongsTo(hwnd) &&
                ReferenceEquals(tab, Current) && !SettingsOpen &&
                !Address.IsKeyboardFocusWithin && !HomeQuery.IsKeyboardFocusWithin &&
                (Keyboard.FocusedElement is null or ListBoxItem or ListBox))
                tab.View.Focus();
        };
        workspace.StateChanged += () =>
        {
            QueueSave();
            if (IsHomeTab(Current) && HomePage.Visibility == Visibility.Visible)
                RefreshHomeSites();
        };
        workspace.Report += SetPersistentStatus;
        statusClearTimer.Tick += (_, _) =>
        {
            statusClearTimer.Stop();
            if (Current is not { IsLoading: true })
                Status.Text = "";
        };
        HomeQuery.TextChanged += (_, _) => HomeInputHint.Visibility = Visibility.Collapsed;
        saveTimer.Tick += (_, _) => SaveSettings();
        updateTimer.Tick += UpdateTimerTick;

        tray = new Forms.NotifyIcon
        {
            Icon = LoadAppIcon(),
            Text = "SlidePanel",
            ContextMenuStrip = new Forms.ContextMenuStrip()
        };
        tray.ContextMenuStrip.Items.Add("显示 / 收起", null, (_, _) => Toggle());
        tray.ContextMenuStrip.Items.Add("检查更新", null, (_, _) =>
        {
            _ = CheckForUpdatesAsync(manual: true);
        });
        tray.ContextMenuStrip.Items.Add(new Forms.ToolStripSeparator());
        tray.ContextMenuStrip.Items.Add("退出", null, (_, _) => Close());
        tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) Toggle(); };
        tray.BalloonTipClicked += (_, _) => OpenReleasePage();

        pointerTimer.Tick += ObservePointer;
        PreviewKeyDown += PanelKeyDown;
        Activated += (_, _) =>
        {
            sessionActivated = true;
            if (visible && reverseOnReturn && motion.Target == 0)
                Open(activate: false);
        };
        Loaded += LoadWorkspace;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        hwnd = new WindowInteropHelper(this).Handle;
        source = HwndSource.FromHwnd(hwnd);
        source.AddHook(WindowMessage);
        ApplyAppearance();
        if (settings.ShortcutTriggerEnabled)
            TryRegisterShortcut(settings.Shortcut);
        RefreshShortcutControls();
    }

    private void LoadWorkspace(object sender, RoutedEventArgs e)
    {
        Loaded -= LoadWorkspace;
        RefreshDisplays();
        HideNative();
        tray.Visible = true;
        pointerTimer.Interval = IdlePoll;
        pointerTimer.Start();
        bool startInBackground = Environment.GetCommandLineArgs().Any(arg =>
            string.Equals(arg, "--background", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(arg, "--tray", StringComparison.OrdinalIgnoreCase));
        if (!startInBackground)
            Open(activate: true);
        else
            UpdateLauncher();

        var tabs = settings.Tabs!.Select(entry =>
        {
            var address = WorkspaceStore.ParseAddress(entry.Address);
            var tab = workspace.Create(entry.Title ?? PageTitle(address), entry.Id, address,
                WorkspaceStore.ParseAddress(entry.Favorite), entry.Name);
            tab.Icon = PresetFor(address)?.Icon ?? tab.Icon;
            return tab;
        }).ToArray();
        Tabs.SelectedItem = tabs.FirstOrDefault(tab => tab.Id == settings.ActiveTab) ??
            tabs.FirstOrDefault() ?? workspace.Create("首页");
        workspaceLoaded = true;
        QueueSave();
        InitializeUpdateChecks();
    }

    private static string PageTitle(Uri? address) =>
        address == PadWorkspace.DraftPage ? "草稿" :
        address == PadWorkspace.GuidePage ? "使用指南" :
        address is { IsFile: true } ? Path.GetFileName(address.LocalPath) :
        address?.Host ?? "首页";

    private void ObservePointer(object? sender, EventArgs e) => ObservePointerAt(Desktop.Pointer);

    private void ObservePointerAt(System.Drawing.Point pointer)
    {
        if (Now >= refreshDisplaysAt)
            RefreshDisplays();
        var display = displays.FirstOrDefault(item => item.Bounds.Contains(pointer));
        bool canTriggerFromEdge = settings.MouseTriggerEnabled && settings.Floating is null;
        bool near = canTriggerFromEdge &&
            display?.NearSide(pointer, settings.Side, 48) == true;
        bool onEdge = near && display!.CanTrigger(pointer, settings.Side, settings.Trigger,
            display.Pixels(2), display.Pixels(16), displays);
        TimeSpan poll = near || visible ? EdgePoll : canTriggerFromEdge ? IdlePoll : PassivePoll;
        double tick = poll.TotalMilliseconds;

        if (!onEdge)
        {
            approachAt = null;
            approachMonitor = null;
            inhibitUntilLeave = false;
        }
        else if (!inhibitUntilLeave && motion.Target == 0)
        {
            if (approachMonitor != display!.Name)
                approachAt = null;
            approachMonitor = display.Name;
            approachAt ??= Now;
            double remaining = settings.DwellMilliseconds - (Now - approachAt.Value) * 1000;
            if (remaining <= 0)
            {
                if (Desktop.ForegroundIsFullscreen(display.Bounds, hwnd))
                    approachAt = Now;
                else
                    OpenOnDisplay(activate: false, display);
            }
            else
                tick = Math.Min(tick, remaining);
        }
        pointerTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(1, tick));

        if (settings.MouseTriggerEnabled && visible && motion.Target == 0 && reverseOnReturn && openBounds.Contains(pointer))
            Open(activate: false);

        if (!visible || motion.Target == 0)
            return;

        UpdateHeaderReveal(pointer);
        if (!settings.MouseTriggerEnabled)
            return;

        bool inside = openBounds.Contains(pointer) || InPanelTopGap(pointer);
        pointerEnteredPanel |= inside;
        var foreground = Desktop.ForegroundWindow;
        bool focused = IsActive || Desktop.WindowBelongsTo(hwnd, foreground);
        if (settings.Floating is not null || PinButton.IsChecked == true || gesture is not null || dialogOpen ||
            tabMenu?.IsOpen == true || PageTools.ContextMenu?.IsOpen == true ||
            (Current is { Failure: null } tab && tab.View.CoreWebView2?.IsDefaultDownloadDialogOpen == true) ||
            Mouse.Captured is not null || Now < explicitOpenUntil ||
            (focused && Desktop.IsOwnedPopup(hwnd, foreground)) ||
            inside || (focused && !pointerEnteredPanel) ||
            (!sessionActivated && onEdge && display?.Name == monitor?.Name))
        {
            outsideAt = null;
            return;
        }

        outsideAt ??= Now;
        double untilHide = settings.HideMilliseconds - (Now - outsideAt.Value) * 1000;
        if (untilHide <= 0)
        {
            reverseOnReturn = !inside;
            returnFocusOnHide = focused;
            Collapse();
        }
        else
            pointerTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(1, Math.Min(tick, untilHide)));
    }

    private bool InPanelTopGap(System.Drawing.Point pointer)
    {
        if (monitor is null)
            return false;
        bool inWidth = pointer.X >= openBounds.Left && pointer.X < openBounds.Right;
        int top = openBounds.Top;
        // Panels dock against the work area top sit a few pixels below the screen edge; include that gap.
        if (top - monitor.WorkArea.Top <= monitor.Pixels(16))
            top = monitor.WorkArea.Top;
        return inWidth && pointer.Y >= top && pointer.Y < openBounds.Top + monitor.Pixels(HeaderRevealDip);
    }

    private bool InHeaderReveal(System.Drawing.Point pointer)
    {
        if (monitor is null)
            return false;
        int contentLeft = openBounds.Left + monitor.PlacementPixels(38);
        bool inWidth = pointer.X >= contentLeft && pointer.X < openBounds.Right;
        int top = openBounds.Top;
        if (top - monitor.WorkArea.Top <= monitor.Pixels(16))
            top = monitor.WorkArea.Top;
        return inWidth && pointer.Y >= top && pointer.Y < openBounds.Top + monitor.Pixels(HeaderRevealDip);
    }

    private void UpdateHeaderReveal(System.Drawing.Point pointer)
    {
        if (monitor is null || motion.IsMoving || settings.PinHeader || SettingsOpen || IsHomeTab(Current))
            return;

        var overlayRect = headerOverlay is { IsVisible: true } ? headerOverlay.CurrentBounds : Rectangle.Empty;
        bool inHeader = headerShown && !overlayRect.IsEmpty &&
            pointer.X >= overlayRect.Left && pointer.X < overlayRect.Right &&
            pointer.Y >= openBounds.Top && pointer.Y < overlayRect.Bottom + monitor.Pixels(HeaderHideGraceDip);
        bool keep = InHeaderReveal(pointer) || inHeader || PageHeader.IsKeyboardFocusWithin ||
            (headerOverlay?.IsActive == true) || gesture is not null ||
            tabMenu?.IsOpen == true || PageTools.ContextMenu?.IsOpen == true ||
            (Current is { Failure: null } tab && tab.View.CoreWebView2?.IsDefaultDownloadDialogOpen == true);

        if (keep)
        {
            headerHideAt = null;
            SetHeaderVisible(true);
        }
        else if (headerShown)
        {
            headerHideAt ??= Now;
            if (Now - headerHideAt.Value >= HeaderHideDelay)
                SetHeaderVisible(false);
        }
    }

    private PanelHeaderOverlay EnsureHeaderOverlay() =>
        headerOverlay ??= new PanelHeaderOverlay(this, PanelKeyDown, ClearFieldExecuted);

    private void ConfigureHeaderChrome(bool floating)
    {
        if (floating)
        {
            PageHeader.Margin = new Thickness(8, 4, 8, 12);
            PageHeader.CornerRadius = new CornerRadius(12);
            PageHeader.BorderThickness = new Thickness(1);
            PageHeader.SetResourceReference(Border.BackgroundProperty, "PopupSurface");
            PageHeader.Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = System.Windows.Media.Color.FromRgb(30, 38, 56),
                BlurRadius = 12,
                ShadowDepth = 2,
                Opacity = darkAppearance == true ? 0.36 : 0.20
            };
        }
        else
        {
            PageHeader.Margin = new Thickness(0);
            PageHeader.CornerRadius = new CornerRadius(0);
            PageHeader.BorderThickness = new Thickness(0, 0, 0, 1);
            PageHeader.SetResourceReference(Border.BackgroundProperty, "GlassTint");
            PageHeader.Effect = null;
        }
    }

    private double SyncHeaderOverlayBounds()
    {
        if (monitor is null)
            return 76;
        var overlay = EnsureHeaderOverlay();
        int railPx = monitor.PlacementPixels(38);
        bool gripRight = settings.Floating is not null || settings.Side == DockSide.Left;
        int rightPx = gripRight ? monitor.PlacementPixels(SizeGrip.Width) : 0;
        int topPx = monitor.PlacementPixels(5);
        int x = openBounds.Left + railPx;
        int y = openBounds.Top + topPx;
        int width = Math.Max(monitor.PlacementPixels(180), openBounds.Width - railPx - rightPx);
        double cardDips = overlay.MeasureHeaderDipHeight(monitor.Dips(width));
        int height = monitor.Pixels(cardDips + 16);
        overlay.ShowAt(new Rectangle(x, y, width, height));
        return cardDips;
    }

    private void SyncHeaderPresentation()
    {
        bool showForBrowserPage = !SettingsOpen && !IsHomeTab(Current);
        if (!showForBrowserPage)
        {
            FixedHeaderSlot.Visibility = Visibility.Collapsed;
            HideHeaderOverlayImmediate();
            return;
        }

        if (settings.PinHeader)
        {
            HideHeaderOverlayImmediate();
            headerOverlay?.AttachHeader(null);
            ConfigureHeaderChrome(floating: false);
            PageHeader.Visibility = Visibility.Visible;
            PageHeader.Opacity = 1;
            if (!ReferenceEquals(FixedHeaderSlot.Child, PageHeader))
                FixedHeaderSlot.Child = PageHeader;
            FixedHeaderSlot.Visibility = Visibility.Visible;
            headerShown = true;
            return;
        }

        FixedHeaderSlot.Visibility = Visibility.Collapsed;
        FixedHeaderSlot.Child = null;
        PageHeader.Visibility = Visibility.Visible;
        PageHeader.Opacity = 1;
        var overlay = EnsureHeaderOverlay();
        overlay.AttachHeader(PageHeader);
        ConfigureHeaderChrome(floating: true);
        if (headerShown && visible && !motion.IsMoving)
            SyncHeaderOverlayBounds();
    }

    private void HideHeaderOverlayImmediate()
    {
        headerShown = false;
        headerHideAt = null;
        headerOverlay?.HideOverlay();
    }

    private void SetHeaderVisible(bool show, bool activateOnShow = false)
    {
        if (settings.PinHeader || SettingsOpen || IsHomeTab(Current))
            return;

        if (headerShown == show)
        {
            if (show && activateOnShow && headerOverlay is { Handle: var existing } && existing != IntPtr.Zero)
                Desktop.SetForegroundWindow(existing);
            return;
        }

        headerShown = show;
        headerHideAt = null;

        if (show)
        {
            SyncHeaderPresentation();
            double cardDips = SyncHeaderOverlayBounds();
            headerOverlay!.Animate(true, cardDips, activateOnShow);
            return;
        }

        if (headerOverlay is not { IsVisible: true })
            return;
        if (PageHeader.IsKeyboardFocusWithin || headerOverlay.IsActive)
            FocusCurrentPage();
        double widthDips = monitor?.Dips(headerOverlay.CurrentBounds.Width) ?? 400;
        double currentCardDips = headerOverlay.MeasureHeaderDipHeight(widthDips);
        headerOverlay.Animate(false, currentCardDips);
    }

    internal void WakeFromSecondInstance()
    {
        if (closing || dialogOpen)
            return;
        Open(activate: true);
    }

    private void Open(bool activate) => OpenOnScreen(activate, Forms.Screen.FromPoint(Desktop.Pointer));

    private void OpenOnScreen(bool activate, Forms.Screen screen)
    {
        var display = displays.FirstOrDefault(item => item.Name == screen.DeviceName);
        if (display is not null)
            OpenOnDisplay(activate, display);
    }

    private void OpenOnDisplay(bool activate, PanelDisplay display)
    {
        if (!visible || activate)
        {
            var foreground = Desktop.ForegroundWindow;
            if (foreground != IntPtr.Zero && foreground != launcher?.Handle &&
                !Desktop.WindowBelongsTo(hwnd, foreground))
                previousForeground = foreground;
        }
        returnFocusOnHide = false;
        if (!visible)
        {
            pointerEnteredPanel = false;
            launcher?.Hide();
            if (settings.Floating is { } floating)
                display = displays.FirstOrDefault(item => item.Name == floating.Display) ?? display;
            monitor = display;
            Arrange(monitor);
            // Assign the target monitor's DPI while the window is still hidden.
            Place(openBounds.Left, show: false);
            Arrange(monitor);
            Place(canSlide ? PanelDisplay.SlideX(settings.Side, openBounds, 0) : openBounds.Left, show: true);
            visible = true;
            pointerTimer.Interval = EdgePoll;
            workspace.RestoreActiveTab();
            bingWallpaper.SetEnabled(settings.ShowWallpaper);
        }

        reverseOnReturn = false;
        outsideAt = null;
        Animate(show: true);
        if (activate)
        {
            explicitOpenUntil = Now + .75;
            Desktop.SetForegroundWindow(hwnd);
        }
    }

    private void Arrange(PanelDisplay display)
    {
        int width = display.PlacementPixels(settings.Width);
        if (settings.Floating is { } position)
        {
            openBounds = display.FloatBounds(display.WorkArea.Left + display.PlacementPixels(position.Left),
                display.WorkArea.Top + display.PlacementPixels(position.Top), width, display.PlacementPixels(settings.Height ?? 640));
            canSlide = false;
            return;
        }
        openBounds = display.OpenBounds(settings.Side, width,
            settings.Height is { } height ? display.PlacementPixels(height) : null, display.PlacementPixels(settings.DockTop));
        canSlide = display.CanSlide(settings.Side, openBounds, displays);
    }

    private void Place(int x, bool show)
    {
        var placement = new Rectangle(x, openBounds.Top, openBounds.Width, openBounds.Height);
        if (placement == lastPlacement && !show)
            return;

        uint order = show ? Desktop.Show : Desktop.NoZOrder;
        Desktop.SetWindowPos(hwnd, Desktop.Topmost, x, openBounds.Top, openBounds.Width, openBounds.Height,
            Desktop.NoActivate | Desktop.NoOwnerZOrder | order);
        lastPlacement = placement;
        if (headerOverlay is { IsVisible: true } && !motion.IsMoving && !settings.PinHeader && !SettingsOpen && !IsHomeTab(Current))
            SyncHeaderOverlayBounds();
    }

    private void Collapse()
    {
        if (!visible)
            return;
        HideHeaderOverlayImmediate();
        Animate(show: false);
    }

    private void Animate(bool show)
    {
        var now = Now;
        if (motion.Target != (show ? 1 : 0))
        {
            double seconds = 0;
            if (canSlide && SystemParameters.ClientAreaAnimation)
                seconds = settings.SlowMotion ? (show ? .50 : .38) : (show ? .26 : .20);
            motion.Retarget(show, now, seconds);
        }
        Render(now);
        if (motion.IsMoving && !rendering)
        {
            CompositionTarget.Rendering += OnRendering;
            rendering = true;
        }
    }

    private void OnRendering(object? sender, EventArgs e) => Render(Now);

    private void Render(double now)
    {
        double revealed = motion.Advance(now);
        if (!motion.IsMoving)
            StopRendering();

        if (revealed == 0 && !motion.IsMoving)
        {
            if (returnFocusOnHide && Desktop.ForegroundBelongsTo(hwnd) && Desktop.CanRestoreFocus(previousForeground))
                Desktop.SetForegroundWindow(previousForeground);
            returnFocusOnHide = false;
            HideNative();
            UpdateLauncher();
            return;
        }

        int x = canSlide ? PanelDisplay.SlideX(settings.Side, openBounds, revealed) : openBounds.Left;
        Place(x, show: false);
    }

    private void StopRendering()
    {
        if (!rendering)
            return;
        CompositionTarget.Rendering -= OnRendering;
        rendering = false;
    }

    private void HideNative()
    {
        HideHeaderOverlayImmediate();
        Desktop.SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
            Desktop.NoActivate | Desktop.NoZOrder | Desktop.NoSize | Desktop.Hide | Desktop.NoMove);
        visible = false;
        sessionActivated = false;
        reverseOnReturn = false;
        lastPlacement = null;
    }

    private void Toggle()
    {
        if (motion.Target == 0)
            Open(activate: true);
        else
            Dismiss();
    }

    private IntPtr WindowMessage(IntPtr handle, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == Desktop.HotKeyMessage && shortcutId != 0 && wParam.ToInt32() == shortcutId)
        {
            if (!dialogOpen)
                Toggle();
            handled = true;
        }
        if (message == Desktop.ActivateMessage && (wParam.ToInt64() & 0xffff) != 0 &&
            lParam != IntPtr.Zero && lParam != launcher?.Handle && !Desktop.WindowBelongsTo(hwnd, lParam))
            previousForeground = lParam;
        if ((message is Desktop.DisplayChangeMessage or Desktop.DpiChangedMessage ||
            message is Desktop.SettingChangeMessage or Desktop.ThemeChangedMessage) && !displayRefreshQueued && !closing)
        {
            displayRefreshQueued = true;
            Dispatcher.BeginInvoke(() =>
            {
                displayRefreshQueued = false;
                if (!closing)
                {
                    ApplyAppearance();
                    ApplyBrowserTheme();
                    ConfigureHeaderChrome(!settings.PinHeader);
                    if (SettingsOpen) RefreshGlassControls();
                    lastPlacement = null;
                    RefreshDisplays(forceArrange: true);
                }
            }, DispatcherPriority.Loaded);
        }
        return IntPtr.Zero;
    }

    private void RefreshDisplays(bool forceArrange = false)
    {
        var current = Desktop.ReadDisplays();
        bool changed = !displays.SequenceEqual(current);
        displays = current;
        refreshDisplaysAt = Now + 1.5;
        if (!visible)
        {
            if (pointerTimer.IsEnabled)
                UpdateLauncher();
            return;
        }
        if (gesture is not null || !changed && !forceArrange)
            return;

        string fallback = Forms.Screen.FromPoint(Desktop.Pointer).DeviceName;
        var next = displays.FirstOrDefault(item => item.Name == monitor?.Name) ??
            displays.FirstOrDefault(item => item.Name == fallback);
        if (next is null)
            return;
        monitor = next;
        Arrange(next);
        Render(Now);
    }

    private PanelDisplay? LauncherDisplay() =>
        displays.FirstOrDefault(item => item.Name == monitor?.Name) ??
        displays.FirstOrDefault(item => item.Name == Forms.Screen.PrimaryScreen?.DeviceName) ??
        displays.FirstOrDefault();

    private void UpdateLauncher()
    {
        if (visible || !settings.MouseTriggerEnabled || !settings.ShowLauncher || LauncherDisplay() is not { } display ||
            Desktop.ForegroundIsFullscreen(display.Bounds, hwnd))
        {
            launcher?.Hide();
            return;
        }

        launcher ??= new PanelLauncher(this, () =>
            {
                if (LauncherDisplay() is { } target)
                    OpenOnDisplay(activate: true, target);
            });
        launcher.SetShortcutHint(shortcutId == 0 ? null : settings.Shortcut.ToString());
        launcher.Place(display, settings.Side);
    }

    private void Dismiss()
    {
        returnFocusOnHide = Desktop.ForegroundBelongsTo(hwnd);
        PinButton.IsChecked = false;
        inhibitUntilLeave = true;
        reverseOnReturn = false;
        approachAt = null;
        Collapse();
    }

    private void TabSelected(object sender, SelectionChangedEventArgs e)
    {
        if (closing || !ReferenceEquals(e.Source, Tabs))
            return;
        LeaveSettings();
        var tab = Tabs.SelectedItem as BrowserTab;
        SetPersistentStatus(tab?.StatusMessage ?? "");
        workspace.Select(tab, restore: visible);
        if (tab is not null)
            Tabs.ScrollIntoView(tab);
        UpdateBrowserControls(forceAddress: true);
    }

    private void UpdateBrowserControls() => UpdateBrowserControls(forceAddress: false);

    private void UpdateBrowserControls(bool forceAddress)
    {
        var tab = Current;
        var address = tab?.RequestedAddress;
        var failure = tab?.Failure;
        var view = failure is null ? tab?.View : null;
        bool home = IsHomeTab(tab);
        bool enteringHome = home && HomePage.Visibility != Visibility.Visible;
        HomePage.Visibility = home ? Visibility.Visible : Visibility.Collapsed;
        HomeBackground.Visibility = home && !SettingsOpen ? Visibility.Visible : Visibility.Collapsed;
        if (home && !SettingsOpen)
            UpdateWallpaperLayerVisibility();
        else
            HomeWallpaperCaptionPill.Visibility = Visibility.Collapsed;
        SyncHeaderPresentation();
        PanelCaption.Text = tab?.Title ?? "SlidePanel";
        NavigationBar.Visibility = home || SettingsOpen ? Visibility.Collapsed : Visibility.Visible;
        NavigationButtons.Visibility = NavigationBar.Visibility;
        FavoriteButton.Visibility = PageTools.Visibility = NavigationBar.Visibility;
        bool loading = !home && !SettingsOpen && tab is { IsLoading: true };
        LoadingBar.Visibility = loading ? Visibility.Visible : Visibility.Collapsed;
        ReloadButton.Content = loading ? "\uE711" : "\uE72C";
        ReloadButton.ToolTip = loading ? "停止加载" : "重新加载 (Ctrl+R / F5)";
        System.Windows.Automation.AutomationProperties.SetName(ReloadButton, (string)ReloadButton.ToolTip);
        if (enteringHome)
            RefreshHomeSites();
        PageNotice.Visibility = !home && (failure is not null || view?.CoreWebView2 is null)
            ? Visibility.Visible : Visibility.Collapsed;
        NoticeIcon.Text = failure is not null ? "\uE783" : "\uE774";
        NoticeHeading.Text = failure is not null ? "无法打开此页面" : "正在启动浏览器";
        BrowserMessage.Text = failure ?? "正在准备网页内核，请稍候…";
        RetryButton.Visibility = failure is not null && address is not null ? Visibility.Visible : Visibility.Collapsed;
        LocatePdfButton.Visibility = failure is not null && PadWorkspace.IsLocalPdf(address)
            ? Visibility.Visible : Visibility.Collapsed;
        OpenWebButton.Visibility = failure is not null && PadWorkspace.CanFavorite(address)
            ? Visibility.Visible : Visibility.Collapsed;
        if (forceAddress || !Address.IsKeyboardFocusWithin)
            Address.Text = (VisibleAddress ?? address)?.AbsoluteUri ?? "";
        BackButton.IsEnabled = view?.CanGoBack == true;
        ForwardButton.IsEnabled = view?.CanGoForward == true;
        bool favorite = tab?.IsFavorite == true;
        FavoriteButton.IsEnabled = favorite || failure is null && PadWorkspace.CanFavorite(tab?.CommittedAddress);
        CloseTabButton.ToolTip = favorite ? "关闭此页并保留收藏 (Ctrl+W)" : "关闭当前页签 (Ctrl+W)";
        FavoriteButton.IsChecked = favorite;
        FavoriteButton.Content = favorite ? "\uE735" : "\uE734";
        FavoriteButton.ToolTip = favorite ? "取消收藏" : "收藏站点";
        System.Windows.Automation.AutomationProperties.SetName(FavoriteButton, (string)FavoriteButton.ToolTip);
    }

    private void PanelKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (dialogOpen) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        Action? command = (key, Keyboard.Modifiers) switch
        {
            (Key.L, ModifierKeys.Control) => FocusAddress,
            (Key.T, ModifierKeys.Control) => AddTab,
            (Key.W, ModifierKeys.Control) => CloseTab,
            (Key.R, ModifierKeys.Control) when !SettingsOpen => Reload,
            (Key.F5, ModifierKeys.None) when !SettingsOpen => Reload,
            (Key.J, ModifierKeys.Control) => OpenDownloads,
            (Key.OemComma, ModifierKeys.Control) => () => SettingsClicked(this, new RoutedEventArgs()),
            (Key.Tab, ModifierKeys.Control) => () => CycleTab(1),
            (Key.Tab, ModifierKeys.Control | ModifierKeys.Shift) => () => CycleTab(-1),
            (>= Key.D1 and <= Key.D9, ModifierKeys.Control) => () => SelectTabByNumber(key - Key.D1),
            (Key.Left, ModifierKeys.Alt) when SettingsOpen => ReturnToTab,
            (Key.Left, ModifierKeys.Alt) => Back,
            (Key.Right, ModifierKeys.Alt) when !SettingsOpen => Forward,
            (Key.Escape, ModifierKeys.None) when !dialogOpen => EscapePanel,
            _ => null
        };
        if (command is null)
            return;
        e.Handled = true;
        // WebView2 can forward an accelerator while its renderer is waiting for WPF.
        Dispatcher.BeginInvoke(command, DispatcherPriority.Input);
    }

    private void CycleTab(int step)
    {
        if (workspace.Tabs.Count <= 1)
            return;
        LeaveSettings();
        int current = Tabs.SelectedIndex;
        int next = ((current < 0 ? 0 : current) + step + workspace.Tabs.Count) % workspace.Tabs.Count;
        Tabs.SelectedIndex = next;
        FocusCurrentPage();
    }

    private void SelectTabByNumber(int zeroBasedIndex)
    {
        if (workspace.Tabs.Count == 0)
            return;
        LeaveSettings();
        int target = zeroBasedIndex == 8 ? workspace.Tabs.Count - 1 : Math.Min(zeroBasedIndex, workspace.Tabs.Count - 1);
        Tabs.SelectedIndex = target;
        FocusCurrentPage();
    }

    private void FocusAddress()
    {
        LeaveSettings();
        if (IsHomeTab(Current))
        {
            HomeQuery.Focus();
            HomeQuery.SelectAll();
            return;
        }
        if (!settings.PinHeader)
            SetHeaderVisible(true, activateOnShow: true);
        Address.Focus();
        Address.SelectAll();
    }

    private void AddTab()
    {
        Tabs.SelectedItem = workspace.Create("首页");
        FocusAddress();
    }

    private void CloseTab()
    {
        if (SettingsOpen)
        {
            ReturnToTab();
            return;
        }
        if (Current is not { } tab)
            return;
        if (workspace.Tabs.Count == 1 && IsHomeTab(tab) && !tab.IsFavorite)
        {
            HomeQuery.Clear();
            HomeInputHint.Visibility = Visibility.Collapsed;
            HomeQuery.Focus();
            return;
        }
        CloseSpecificTab(tab);
    }

    private void CloseSpecificTab(BrowserTab tab)
    {
        int index = workspace.Tabs.IndexOf(tab);
        bool wasCurrent = ReferenceEquals(tab, Current);
        if (tab.IsFavorite)
        {
            if (wasCurrent)
            {
                var next = workspace.Tabs.Skip(index + 1).FirstOrDefault() ??
                    workspace.Tabs.Take(index).LastOrDefault();
                Tabs.SelectedItem = next ?? workspace.Create("首页");
                workspace.ResetFavorite(tab);
                FocusCurrentPage();
            }
            else
            {
                workspace.ResetFavorite(tab);
                ShowTransientStatus($"已结束「{tab.Title}」的会话");
            }
            return;
        }
        workspace.Close(tab);
        if (workspace.Tabs.Count == 0)
            AddTab();
        else if (wasCurrent)
        {
            Tabs.SelectedIndex = Math.Min(Math.Max(0, index), workspace.Tabs.Count - 1);
            FocusCurrentPage();
        }
    }

    private async void AddressKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != Key.Enter || sender is not TextBox input)
            return;
        e.Handled = true;
        await NavigateInputAsync(input);
    }

    private void Back() { if (Current is { Failure: null } tab && tab.View.CanGoBack) tab.View.GoBack(); }
    private void Forward() { if (Current is { Failure: null } tab && tab.View.CanGoForward) tab.View.GoForward(); }
    private void Reload()
    {
        if (Current is not { RequestedAddress: { } address } tab)
            return;
        if (tab.Failure is not null || tab.View.CoreWebView2 is null)
            _ = workspace.NavigateAsync(tab, address);
        else
            tab.View.Reload();
    }
    private void BackClicked(object sender, RoutedEventArgs e) => Back();
    private void ForwardClicked(object sender, RoutedEventArgs e) => Forward();
    private void ReloadClicked(object sender, RoutedEventArgs e)
    {
        if (Current is { IsLoading: true } tab && ReferenceEquals(sender, ReloadButton))
        {
            workspace.Stop(tab);
            return;
        }
        Reload();
    }
    private void AddClicked(object sender, RoutedEventArgs e) => AddTab();
    private void CloseTabClicked(object sender, RoutedEventArgs e) => CloseTab();
    private void CollapseClicked(object sender, RoutedEventArgs e) => Dismiss();
    private void ExitClicked(object sender, RoutedEventArgs e) => Close();
    private void DownloadsClicked(object sender, RoutedEventArgs e) => OpenDownloads();

    private void OpenDownloads()
    {
        var tab = workspace.LastDownloadTab ?? Current;
        if (tab is not { Failure: null } || tab.View.CoreWebView2 is not { } web)
        {
            ShowTransientStatus("请先打开任意网页后再查看下载列表。");
            return;
        }
        LeaveSettings();
        Tabs.SelectedItem = tab;
        web.OpenDefaultDownloadDialog();
    }

    private void CopyClicked(object sender, RoutedEventArgs e)
    {
        if ((VisibleAddress ?? Current?.RequestedAddress) is { } uri)
            CopyToClipboard(uri.AbsoluteUri, "已复制网址");
    }

    private void CopyTitleAndUrlClicked(object sender, RoutedEventArgs e)
    {
        if ((VisibleAddress ?? Current?.RequestedAddress) is { } uri && Current is { } tab)
            CopyToClipboard($"{tab.Title} - {uri.AbsoluteUri}", "已复制标题与网址");
    }

    private void CopyToClipboard(string text, string successMessage)
    {
        try
        {
            System.Windows.Clipboard.SetText(text);
            ShowTransientStatus(successMessage);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            ShowTransientStatus("剪贴板正被占用，请重试。");
        }
    }

    private void ClearFieldExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        if (e.Parameter is not TextBox input)
            return;
        input.Clear();
        if (input == HomeQuery)
            HomeInputHint.Visibility = Visibility.Collapsed;
        input.Focus();
    }

    private void SetPersistentStatus(string message)
    {
        statusClearTimer.Stop();
        Status.Text = message;
    }

    private void ShowTransientStatus(string message)
    {
        Status.Text = message;
        statusClearTimer.Stop();
        statusClearTimer.Start();
    }

    private static Icon LoadAppIcon()
    {
        try
        {
            var info = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"));
            if (info is not null)
            {
                using var stream = info.Stream;
                return new Icon(stream);
            }
        }
        catch (Exception ex) when (ex is IOException or UriFormatException)
        {
            Trace.WriteLine(ex);
        }
        return SystemIcons.Application;
    }

    private void ExternalClicked(object sender, RoutedEventArgs e)
    {
        var uri = VisibleAddress ?? Current?.RequestedAddress;
        if (uri is not null && PadWorkspace.CanFavorite(uri))
        {
            try { Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); }
            catch (Win32Exception) { Status.Text = "无法打开默认浏览器。"; }
        }
    }

    private Uri? VisibleAddress
    {
        get
        {
            var uri = Current is { Failure: null } tab ? tab.View.Source : null;
            return PadWorkspace.IsWebAddress(uri) || PadWorkspace.IsLocalPdf(uri) ? uri : null;
        }
    }

    private void PdfClicked(object sender, RoutedEventArgs e) => OpenPdf(null);
    private void LocatePdfClicked(object sender, RoutedEventArgs e) => OpenPdf(Current);

    private async void OpenPdf(BrowserTab? existing)
    {
        dialogOpen = true;
        try
        {
            var dialog = new OpenFileDialog { Filter = "PDF 文件|*.pdf", CheckFileExists = true };
            if (dialog.ShowDialog(this) == true)
            {
                LeaveSettings();
                var tab = existing ?? workspace.Create(Path.GetFileName(dialog.FileName));
                tab.Title = Path.GetFileName(dialog.FileName);
                Tabs.SelectedItem = tab;
                await workspace.NavigateAsync(tab, new Uri(dialog.FileName));
            }
        }
        finally
        {
            dialogOpen = false;
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel)
            return;
        closing = true;
        bingWallpaper.SetEnabled(false);
        updateTimer.Stop();
        pointerTimer.Stop();
        statusClearTimer.Stop();
        StopRendering();
        launcher?.Close();
        headerOverlay?.Close();
        UnregisterShortcut();
        source?.RemoveHook(WindowMessage);
        tray.Visible = false;
        tray.ContextMenuStrip?.Dispose();
        tray.Dispose();
        SaveSettings();
        workspace.Dispose();
    }

    private void QueueSave()
    {
        if (!workspaceLoaded || closing)
            return;
        saveTimer.Stop();
        saveTimer.Start();
    }

    private void SaveSettings()
    {
        saveTimer.Stop();
        if (!workspaceLoaded)
            return;

        try
        {
            settings.Tabs = workspace.Tabs.Select(tab => new SavedTab(tab.Id,
                tab.RequestedAddress?.AbsoluteUri, tab.FavoriteAddress?.AbsoluteUri, tab.CustomTitle,
                tab.IsFavorite && tab.CustomTitle is null ? tab.Title : null)).ToArray();
            settings.ActiveTab = Current?.Id;
            store.Save(settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.WriteLine(ex);
            if (!closing)
                Status.Text = "无法保存工作区。请检查存储空间或目录权限。";
        }
    }
}
