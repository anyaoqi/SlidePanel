using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace SlidePanel.Windows;

public partial class PanelWindow
{
    private static readonly TimeSpan UpdateCheckInterval = TimeSpan.FromHours(24);
    private static readonly TimeSpan UpdateCheckStartupDelay = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan UpdateCheckRetryDelay = TimeSpan.FromHours(1);

    private readonly DispatcherTimer updateTimer = new(DispatcherPriority.Background);
    private UpdateRelease? availableUpdate;
    private bool checkingUpdates;
    private bool updateStatusIsError;
    private string updateStatus = "";

    private void InitializeUpdateChecks()
    {
        RefreshUpdateUi();
        ScheduleAutomaticUpdateCheck();
    }

    private void ScheduleAutomaticUpdateCheck(TimeSpan? delayOverride = null)
    {
        updateTimer.Stop();
        if (!settings.AutoCheckUpdates || closing)
            return;

        var now = DateTimeOffset.UtcNow;
        TimeSpan delay;
        if (delayOverride is { } requested)
        {
            delay = requested;
        }
        else if (settings.LastUpdateCheckUtc is { } last && last <= now &&
                 now - last < UpdateCheckInterval)
        {
            delay = UpdateCheckInterval - (now - last);
        }
        else
        {
            delay = UpdateCheckStartupDelay;
        }

        if (delay < TimeSpan.FromSeconds(1))
            delay = TimeSpan.FromSeconds(1);
        updateTimer.Interval = delay;
        updateTimer.Start();
    }

    private async void UpdateTimerTick(object? sender, EventArgs e)
    {
        updateTimer.Stop();
        if (!settings.AutoCheckUpdates || closing)
            return;

        bool success = await CheckForUpdatesAsync(manual: false);
        if (!closing)
        {
            if (success)
                ScheduleAutomaticUpdateCheck();
            else
                ScheduleAutomaticUpdateCheck(UpdateCheckRetryDelay);
        }
    }

    private async Task<bool> CheckForUpdatesAsync(bool manual)
    {
        if (checkingUpdates || closing)
            return false;

        checkingUpdates = true;
        updateStatus = "正在检查更新…";
        updateStatusIsError = false;
        RefreshUpdateUi();
        bool balloonShown = false;
        bool success = false;
        try
        {
            var release = await UpdateChecker.GetLatestAsync();
            if (release is null)
            {
                availableUpdate = null;
                updateStatus = "发布页暂无正式版本。";
            }
            else if (release.Version > UpdateChecker.CurrentVersion)
            {
                availableUpdate = release;
                updateStatus = $"发现新版本 v{release.DisplayVersion}。";
                bool notify = !manual || !SettingsOpen;
                if (notify && settings.LastNotifiedUpdateVersion != release.Tag && NotifyUpdate(release))
                {
                    settings.LastNotifiedUpdateVersion = release.Tag;
                    balloonShown = true;
                }
            }
            else
            {
                availableUpdate = null;
                updateStatus = "已是最新版本。";
            }
            settings.LastUpdateCheckUtc = DateTimeOffset.UtcNow;
            success = true;
        }
        catch (Exception ex)
        {
            updateStatus = "检查更新失败，请检查网络后重试。";
            updateStatusIsError = true;
            Trace.WriteLine(ex);
        }
        finally
        {
            checkingUpdates = false;
            QueueSave();
            if (!closing)
            {
                RefreshUpdateUi();
                if (manual)
                {
                    ShowTransientStatus(updateStatus);
                    if (!visible && !balloonShown)
                        ShowUpdateBalloon("SlidePanel 更新", updateStatus);
                }
                if (manual && success && settings.AutoCheckUpdates)
                    ScheduleAutomaticUpdateCheck();
            }
        }
        return success;
    }

    private void RefreshUpdateUi()
    {
        UpdateVersionText.Text = $"当前版本 v{UpdateChecker.CurrentVersionText}";
        CheckUpdateButton.IsEnabled = !checkingUpdates;
        CheckUpdateButton.Content = checkingUpdates ? "检查中…" : "检查更新";
        OpenReleaseButton.Visibility = availableUpdate is null ? Visibility.Collapsed : Visibility.Visible;
        OpenReleaseButton.Content = availableUpdate is null
            ? "前往下载"
            : $"下载 v{availableUpdate.DisplayVersion}";

        string status = updateStatus;
        if (string.IsNullOrWhiteSpace(status))
        {
            status = settings.LastUpdateCheckUtc is { } last
                ? $"上次检查：{last.ToLocalTime():yyyy-MM-dd HH:mm}"
                : "尚未检查更新。";
        }
        UpdateStatusText.Text = status;
        UpdateStatusText.SetResourceReference(TextBlock.ForegroundProperty,
            updateStatusIsError ? "DangerText" : "TextSecondary");
    }

    private void AutoUpdateClicked(object sender, RoutedEventArgs e)
    {
        if (refreshingSettings)
            return;
        settings.AutoCheckUpdates = AutoUpdateToggle.IsChecked == true;
        QueueSave();
        if (settings.AutoCheckUpdates)
        {
            ScheduleAutomaticUpdateCheck(UpdateCheckStartupDelay);
            ShowTransientStatus("已开启自动检查更新");
        }
        else
        {
            updateTimer.Stop();
            ShowTransientStatus("已关闭自动检查更新");
        }
    }

    private async void CheckUpdatesClicked(object sender, RoutedEventArgs e) =>
        await CheckForUpdatesAsync(manual: true);

    private void OpenReleaseClicked(object sender, RoutedEventArgs e) => OpenReleasePage();

    private bool NotifyUpdate(UpdateRelease release)
    {
        if (!tray.Visible)
            return false;
        ShowUpdateBalloon("SlidePanel 有新版本", $"v{release.DisplayVersion} 已发布，点击查看下载页面。");
        return true;
    }

    private void ShowUpdateBalloon(string title, string text)
    {
        if (!tray.Visible)
            return;
        tray.BalloonTipTitle = title;
        tray.BalloonTipText = text;
        tray.BalloonTipIcon = Forms.ToolTipIcon.Info;
        tray.ShowBalloonTip(6000);
    }

    private void OpenReleasePage()
    {
        string url = availableUpdate?.ReleaseUrl ?? UpdateChecker.ReleasesPage;
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            ShowTransientStatus("无法打开默认浏览器。");
            Trace.WriteLine(ex);
        }
    }
}
