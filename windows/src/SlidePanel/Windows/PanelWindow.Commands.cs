using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SlidePanel.Browser;

namespace SlidePanel.Windows;

public partial class PanelWindow
{
    private void EscapePanel()
    {
        if (gesture is { } drag)
        {
            FinishGrip(Desktop.Pointer, canceled: true);
            drag.Grip.CancelDrag();
        }
        else if (tabMenu is { IsOpen: true } contextual)
            contextual.IsOpen = false;
        else if (SettingsOpen)
            ReturnToTab();
        else if (Address.IsKeyboardFocusWithin)
        {
            UpdateBrowserControls(forceAddress: true);
            FocusCurrentPage();
        }
        else if (HomeQuery.IsKeyboardFocusWithin)
        {
            HomeQuery.Clear();
            Tabs.Focus();
        }
        else
            Dismiss();
    }

    private void FavoriteClicked(object sender, RoutedEventArgs e)
    {
        if (Current is not { } tab)
            return;
        workspace.SetFavorite(tab, tab.IsFavorite ? null : tab.CommittedAddress);
        Tabs.SelectedItem = tab;
        UpdateBrowserControls();
        ShowTransientStatus(tab.IsFavorite ? "已加入常用站点" : "已移到临时页签");
    }

    private void TabMenuOpened(object sender, RoutedEventArgs e)
    {
        tabMenu = (ContextMenu)sender;
        if (tabMenu.PlacementTarget is not FrameworkElement { DataContext: BrowserTab tab })
            return;

        int from = workspace.Tabs.IndexOf(tab);
        foreach (var item in tabMenu.Items.OfType<MenuItem>())
        {
            if (item.Tag is "-1" or "1")
            {
                int to = from + int.Parse((string)item.Tag);
                item.IsEnabled = from >= 0 && to >= 0 && to < workspace.Tabs.Count && workspace.Tabs[to].IsFavorite;
            }
            else if (item.Tag is "favorite")
                item.IsEnabled = tab.Failure is null && PadWorkspace.CanFavorite(tab.CommittedAddress);
            else if (item.Tag is "other-temp")
                item.IsEnabled = workspace.Tabs.Any(candidate => !candidate.IsFavorite && !ReferenceEquals(candidate, tab));
        }
    }
    private void TabMenuClosed(object sender, RoutedEventArgs e) => tabMenu = null;

    private void AddFavoriteFromMenuClicked(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: BrowserTab { IsFavorite: false } tab } &&
            tab.Failure is null && PadWorkspace.CanFavorite(tab.CommittedAddress))
        {
            workspace.SetFavorite(tab, tab.CommittedAddress);
            UpdateBrowserControls();
            ShowTransientStatus("已加入常用站点");
        }
    }

    private void CloseTemporaryClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { DataContext: BrowserTab { IsFavorite: false } tab })
            return;
        CloseSpecificTab(tab);
    }

    private void CloseOtherTemporaryClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { DataContext: BrowserTab target })
            return;
        var toClose = workspace.Tabs.Where(t => !t.IsFavorite && !ReferenceEquals(t, target)).ToArray();
        if (toClose.Length == 0)
            return;
        bool closingActive = toClose.Contains(Current);
        foreach (var tab in toClose)
            workspace.Close(tab);
        if (closingActive && workspace.Tabs.Contains(target))
            Tabs.SelectedItem = target;
        ShowTransientStatus($"已关闭 {toClose.Length} 个临时页签");
    }

    private async void OpenFavoriteClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { DataContext: BrowserTab { FavoriteAddress: { } address } tab })
            return;
        var navigation = workspace.NavigateAsync(tab, address);
        Tabs.SelectedItem = tab;
        await navigation;
    }

    private void RemoveFavoriteClicked(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: BrowserTab tab })
        {
            workspace.SetFavorite(tab, null);
            UpdateBrowserControls();
        }
    }

    private void MoveFavoriteClicked(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: BrowserTab tab, Tag: string tag } && int.TryParse(tag, out int offset))
            workspace.MoveFavorite(tab, offset);
    }

    private void RenameFavoriteClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { DataContext: BrowserTab { IsFavorite: true } tab })
            return;
        var input = new TextBox { Text = tab.Title, MaxLength = 100 };
        ShowPrompt("重命名常用站点", "这个名称会显示在首页和页签提示中。", "站点名称", input, () =>
        {
            string name = input.Text.Trim();
            if (name.Length == 0)
                return "请输入站点名称。";
            workspace.Rename(tab, name);
            return null;
        });
    }

    private void DraftClicked(object sender, RoutedEventArgs e) => OpenBuiltIn(PadWorkspace.DraftPage);
    private void GuideClicked(object sender, RoutedEventArgs e) => OpenBuiltIn(PadWorkspace.GuidePage);

    private void OpenBuiltIn(Uri address)
    {
        LeaveSettings();
        Tabs.SelectedItem = workspace.Tabs.FirstOrDefault(tab => tab.RequestedAddress == address) ??
            workspace.Create(PageTitle(address), restoreAddress: address);
    }

    private bool TryRegisterShortcut(PanelShortcut candidate)
    {
        if (shortcutId != 0 && settings.Shortcut == candidate)
            return true;

        int nextId = shortcutId == 1 ? 2 : 1;
        if (!candidate.Register(hwnd, nextId))
            return false;

        UnregisterShortcut();
        shortcutId = nextId;
        return true;
    }

    private void UnregisterShortcut()
    {
        if (shortcutId == 0)
            return;
        Desktop.UnregisterHotKey(hwnd, shortcutId);
        shortcutId = 0;
    }

    private void RefreshShortcutControls()
    {
        string combination = settings.Shortcut.ToString();
        Shortcut.Content = shortcutId == 0 ? "快捷键被占用 · 修改" : combination;
        Shortcut.Visibility = settings.ShortcutTriggerEnabled ? Visibility.Visible : Visibility.Collapsed;
        ShortcutSettingsButton.Content = settings.ShortcutTriggerEnabled ? Shortcut.Content : combination;
        GlobalShortcutHint.Text = settings.ShortcutTriggerEnabled
            ? "在任何应用中使用全局快捷键展开或收起面板。"
            : "仅鼠标触边模式下，全局快捷键已停用。";
        UpdateCollapseButtonHint();
        launcher?.SetShortcutHint(shortcutId == 0 ? null : combination);
    }

    private string? SaveShortcut(PanelShortcut candidate)
    {
        if (settings.ShortcutTriggerEnabled && !TryRegisterShortcut(candidate))
            return "这个组合已被其他程序占用，请换一个。";

        settings.Shortcut = candidate;
        RefreshShortcutControls();
        QueueSave();
        return null;
    }

    private void UpdateCollapseButtonHint()
    {
        string verb = settings.Floating is not null ? "隐藏窗口" : "收起面板";
        CollapseButton.ToolTip = shortcutId == 0 ? verb : $"{verb} ({settings.Shortcut})";
    }

    private void ShortcutSettingsClicked(object sender, RoutedEventArgs e)
    {
        PanelShortcut candidate = settings.Shortcut;
        var input = new TextBox { Text = candidate.ToString(), IsReadOnly = true };
        PanelPrompt? dialog = null;
        input.PreviewKeyDown += (_, keyEvent) =>
        {
            var key = keyEvent.Key == Key.System ? keyEvent.SystemKey : keyEvent.Key;
            if (key is Key.Enter or Key.Escape or Key.Tab)
                return;
            keyEvent.Handled = true;
            if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or
                Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
                return;
            var combination = new PanelShortcut(key, Keyboard.Modifiers);
            if (!combination.IsValid)
            {
                dialog?.ShowError("请同时按住 Ctrl、Alt 或 Win，再搭配字母、数字、空格或 F 键。");
                return;
            }
            candidate = combination;
            input.Text = candidate.ToString();
        };
        dialog = new PanelPrompt(this, "全局快捷键", "按住 Ctrl、Alt 或 Win，再按字母、数字、空格或 F 键。", "快捷键组合",
            input, () => SaveShortcut(candidate), "保存", null,
            ("恢复默认", () =>
            {
                candidate = PanelShortcut.Default;
                input.Text = candidate.ToString();
            }));
        RunDialog(dialog);
    }

    private void ShowPrompt(string title, string description, string label, TextBox input, Func<string?> apply,
        string submit = "保存", TextBox? siteName = null) =>
        RunDialog(new PanelPrompt(this, title, description, label, input, apply, submit, siteName));

    private void RunDialog(PanelPrompt dialog)
    {
        dialogOpen = true;
        try { dialog.ShowDialog(); }
        finally { dialogOpen = false; }
    }
}
