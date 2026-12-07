using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using SlidePanel.Browser;

namespace SlidePanel.Windows;

public partial class PanelWindow
{
    private bool refreshingSettings;
    private bool SettingsOpen => SettingsPage.Visibility == Visibility.Visible;

    private void SettingsClicked(object sender, RoutedEventArgs e)
    {
        if (SettingsOpen) { ReturnToTab(); return; }
        PageHost.Visibility = Visibility.Collapsed;
        SettingsPage.Visibility = Visibility.Visible;
        MenuButton.SetResourceReference(BackgroundProperty, "ControlActive");
        SetPersistentStatus("");
        SyncHeaderPresentation();
        UpdateBrowserControls();
        if (SettingsCategories.SelectedIndex < 0)
            SettingsCategories.SelectedIndex = 0;
        UpdateSettingsSubtitle();
        RefreshSettingsPage();
        SettingsContent.ScrollToTop();
        SettingsBack.Focus();
    }

    private void LeaveSettings()
    {
        if (!SettingsOpen) return;
        SettingsPage.Visibility = Visibility.Collapsed;
        PageHost.Visibility = Visibility.Visible;
        MenuButton.ClearValue(BackgroundProperty);
        SyncHeaderPresentation();
        UpdateBrowserControls();
    }

    private void ReturnToTab()
    {
        LeaveSettings();
        FocusCurrentPage();
    }

    private void FocusCurrentPage()
    {
        if (IsHomeTab(Current)) HomeQuery.Focus();
        else if (Current is { Failure: null } tab && tab.View.CoreWebView2 is not null) tab.View.Focus();
        else Tabs.Focus();
    }

    private void TabPressed(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject source ||
            ItemsControl.ContainerFromElement(Tabs, source) is not ListBoxItem item)
            return;

        if (e.ChangedButton == MouseButton.Middle && item.DataContext is BrowserTab tab)
        {
            e.Handled = true;
            if (SettingsOpen)
                LeaveSettings();
            CloseSpecificTab(tab);
            return;
        }

        if (e.ChangedButton == MouseButton.Left && SettingsOpen)
            LeaveSettings();
    }

    private void RefreshSettingsPage()
    {
        static void SelectOption(Panel group, string value)
        {
            foreach (var option in group.Children.OfType<RadioButton>())
                option.IsChecked = Equals(option.Tag, value);
        }
        refreshingSettings = true;
        try
        {
            SelectOption(PositionOptions, settings.Floating is null ? settings.Side.ToString() : "Float");
            SelectOption(HeaderModeOptions, settings.PinHeader ? "Pinned" : "Auto");
            SelectOption(TriggerModeOptions, settings.TriggerMode.ToString());
            SelectOption(TriggerOptions, settings.Trigger.ToString());
            RefreshDelayControls();
            SelectOption(ThemeOptions, settings.Theme.ToString());
            GlassToggle.IsChecked = settings.GlassEnabled;
            GlassTransparencySlider.Value = settings.GlassTransparency;
            WallpaperToggle.IsChecked = settings.ShowWallpaper;
            ShowLauncherToggle.IsChecked = settings.ShowLauncher;
            StartupToggle.IsEnabled = StartupManager.IsSupported;
            StartupToggle.IsChecked = StartupManager.IsSupported && StartupManager.IsEnabled();
            AutoUpdateToggle.IsChecked = settings.AutoCheckUpdates;
            RefreshGlassControls();
            SlowMotionSetting.IsChecked = settings.SlowMotion;
            MouseTriggerSection.Visibility = settings.MouseTriggerEnabled ? Visibility.Visible : Visibility.Collapsed;
            SizeReadout.Text = monitor is null ? "" :
                $"当前尺寸  {monitor.Dips(openBounds.Width):0} × {monitor.Dips(openBounds.Height):0}";
            ResetSizeButton.IsEnabled = settings.Height is not null || settings.DockTop != 0 || Math.Abs(settings.Width - 620) > 0.5;
            SettingsDownloads.IsEnabled = (workspace.LastDownloadTab ?? Current)?.View.CoreWebView2 is not null;
            RestorePresetsSettingsButton.IsEnabled = settings.HiddenHomeSites.Length > 0;
            RefreshUpdateUi();
        }
        finally
        {
            refreshingSettings = false;
        }
    }

    private void SettingsCategoryChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.Source, SettingsCategories) || SettingsCategories.SelectedItem is not ListBoxItem category)
            return;
        foreach (var section in SettingsSections.Children.OfType<StackPanel>())
            section.Visibility = Equals(section.Tag, category.Tag) ? Visibility.Visible : Visibility.Collapsed;
        UpdateSettingsSubtitle();
        SettingsContent.ScrollToTop();
    }

    private void UpdateSettingsSubtitle()
    {
        string? tag = (SettingsCategories.SelectedItem as ListBoxItem)?.Tag as string;
        SettingsSubtitle.Text = tag switch
        {
            "Window" => "停靠方向、窗口尺寸与边缘管理",
            "Interaction" => "触发方式、延迟节奏与全局快捷键",
            "Tools" => "内置工具、本地文档与默认项恢复",
            "About" => "版本信息与自动更新",
            _ => "主题、磨砂材质与首页壁纸"
        };
    }

    private static string FormatDelay(int delay) =>
        delay >= 1000
            ? delay % 1000 == 0 ? $"{delay / 1000} 秒" : $"{delay / 1000.0:0.##} 秒"
            : $"{delay} ms";

    private void RefreshDelayControls()
    {
        bool previous = refreshingSettings;
        refreshingSettings = true;
        try
        {
            DelaySyncToggle.IsChecked = settings.SyncPointerDelays == true;
            DwellSlider.Value = settings.DwellMilliseconds;
            HideSlider.Value = settings.HideMilliseconds;
            DwellValue.Text = FormatDelay(settings.DwellMilliseconds);
            HideValue.Text = FormatDelay(settings.HideMilliseconds);
        }
        finally
        {
            refreshingSettings = previous;
        }
    }

    private void PlacementClicked(object sender, RoutedEventArgs e)
    {
        if (refreshingSettings) return;
        SelectPlacement((string)((RadioButton)sender).Tag);
    }

    private void HeaderModeClicked(object sender, RoutedEventArgs e)
    {
        if (refreshingSettings) return;
        settings.PinHeader = Equals(((RadioButton)sender).Tag, "Pinned");
        SyncHeaderPresentation();
        UpdateBrowserControls();
        QueueSave();
    }

    private void TriggerModeChanged(object sender, RoutedEventArgs e)
    {
        if (refreshingSettings) return;
        var mode = Enum.Parse<PanelTriggerMode>((string)((RadioButton)sender).Tag);
        if (mode == settings.TriggerMode)
            return;
        if (mode != PanelTriggerMode.MouseOnly && !TryRegisterShortcut(settings.Shortcut))
        {
            RefreshSettingsPage();
            ShowTransientStatus("全局快捷键被占用，请先修改快捷键。");
            return;
        }

        settings.TriggerMode = mode;
        if (!settings.ShortcutTriggerEnabled)
            UnregisterShortcut();
        approachAt = null;
        outsideAt = null;
        reverseOnReturn = false;
        RefreshShortcutControls();
        RefreshSettingsPage();
        UpdateLauncher();
        QueueSave();
    }

    private void TriggerOptionClicked(object sender, RoutedEventArgs e)
    {
        if (refreshingSettings) return;
        settings.Trigger = Enum.Parse<EdgeTrigger>((string)((RadioButton)sender).Tag);
        approachAt = null;
        UpdateLauncher();
        RefreshSettingsPage();
        QueueSave();
    }

    private void ShowLauncherClicked(object sender, RoutedEventArgs e)
    {
        settings.ShowLauncher = ShowLauncherToggle.IsChecked == true;
        UpdateLauncher();
        QueueSave();
    }

    private void StartupToggleClicked(object sender, RoutedEventArgs e)
    {
        bool enable = StartupToggle.IsChecked == true;
        if (!StartupManager.TrySetEnabled(enable, out string? error))
        {
            StartupToggle.IsChecked = !enable;
            ShowTransientStatus(error ?? "无法更改开机自启动设置。");
            return;
        }
        ShowTransientStatus(enable ? "已开启开机自动启动" : "已关闭开机自动启动");
    }

    private void DelaySyncClicked(object sender, RoutedEventArgs e)
    {
        bool sync = DelaySyncToggle.IsChecked == true;
        settings.SyncPointerDelays = sync;
        if (sync)
        {
            settings.HideMilliseconds = settings.DwellMilliseconds;
            outsideAt = null;
        }
        RefreshDelayControls();
        QueueSave();
    }

    private void DwellSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (refreshingSettings || !SettingsOpen)
            return;
        ApplyDelayChange((int)Math.Round(e.NewValue), fromDwell: true);
    }

    private void HideSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (refreshingSettings || !SettingsOpen)
            return;
        ApplyDelayChange((int)Math.Round(e.NewValue), fromDwell: false);
    }

    private void ApplyDelayChange(int value, bool fromDwell)
    {
        int delay = Math.Clamp(value, WorkspaceSettings.MinPointerDelay, WorkspaceSettings.MaxPointerDelay);
        bool sync = settings.SyncPointerDelays == true;
        bool updateDwell = fromDwell || sync;
        bool updateHide = !fromDwell || sync;
        if ((!updateDwell || settings.DwellMilliseconds == delay) &&
            (!updateHide || settings.HideMilliseconds == delay))
            return;
        if (updateDwell)
        {
            settings.DwellMilliseconds = delay;
            approachAt = null;
        }
        if (updateHide)
        {
            settings.HideMilliseconds = delay;
            outsideAt = null;
        }
        RefreshDelayControls();
        QueueSave();
    }

    private void MotionOptionClicked(object sender, RoutedEventArgs e)
    {
        settings.SlowMotion = SlowMotionSetting.IsChecked == true;
        QueueSave();
    }

    private void ResetSizeClicked(object sender, RoutedEventArgs e)
    {
        settings.Width = 620;
        settings.Height = null;
        settings.DockTop = 0;
        PlaceCurrent();
        RefreshSettingsPage();
        QueueSave();
        ShowTransientStatus("已恢复默认窗口尺寸");
    }

    private void PageToolsClicked(object sender, RoutedEventArgs e)
    {
        ExternalAction.IsEnabled = PadWorkspace.CanFavorite(VisibleAddress ?? Current?.RequestedAddress);
        PageTools.ContextMenu.PlacementTarget = PageTools;
        PageTools.ContextMenu.Placement = PlacementMode.Bottom;
        PageTools.ContextMenu.IsOpen = true;
    }
}
