using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SlidePanel.Browser;

namespace SlidePanel.Windows;

public partial class PanelWindow
{
    private readonly HomeSite[] defaultHomeSites;

    private HomeSite[] CreateHomePresets() =>
    [
        new("谷歌", new Uri("https://www.google.com/"), "谷", SiteIcon("google")),
        new("百度", new Uri("https://www.baidu.com/"), "百", SiteIcon("baidu")),
        new("ChatGpt", new Uri("https://chatgpt.com/"), "C", SiteIcon("chatgpt")),
        new("DeepSeek", new Uri("https://chat.deepseek.com/"), "D", SiteIcon("deepseek")),
        new("Gemini", new Uri("https://gemini.google.com/"), "G", SiteIcon("gemini")),
        new("豆包", new Uri("https://www.doubao.com/"), "豆", SiteIcon("doubao")),
        new("百度翻译", new Uri("https://fanyi.baidu.com/"), "译", SiteIcon("baidu_fanyi")),
        new("谷歌翻译", new Uri("https://translate.google.com/"), "译", SiteIcon("google_translate")),
        new("GitHub", new Uri("https://github.com/"), "G", SiteIcon("github"))
    ];

    private static BitmapImage SiteIcon(string name) =>
        new(new Uri($"pack://application:,,,/SlidePanel;component/Assets/Home/{name}.png"));

    private sealed record HomeSite(string Name, Uri Address, string Initial, ImageSource? Icon, BrowserTab? Tab = null);

    private HomeSite? PresetFor(Uri? address) =>
        defaultHomeSites.FirstOrDefault(site => site.Address.IdnHost == address?.IdnHost);

    private static bool IsHomeTab(BrowserTab? tab) =>
        tab is { RequestedAddress: null, Failure: null } && tab.View.CoreWebView2 is null;

    private void HomeClicked(object sender, RoutedEventArgs e)
    {
        Tabs.SelectedItem = workspace.Tabs.FirstOrDefault(IsHomeTab) ?? workspace.Create("首页");
        FocusAddress();
    }

    private void RefreshHomeSites()
    {
        var favorites = workspace.Tabs
            .Where(tab => tab.FavoriteAddress is not null)
            .Select(tab =>
            {
                var address = tab.FavoriteAddress!;
                var preset = PresetFor(address);
                var icon = preset?.Icon
                    ?? (tab.CommittedAddress?.IdnHost == address.IdnHost ? tab.Icon : null);
                var name = tab.CustomTitle ?? (preset?.Address == address ? preset.Name : tab.Title);
                return new HomeSite(name, address, tab.FavoriteInitial, icon, tab);
            })
            .ToArray();
        var addresses = favorites.Select(site => site.Address.AbsoluteUri).ToHashSet(StringComparer.Ordinal);
        HomeSites.ItemsSource = favorites.Concat(defaultHomeSites.Where(site =>
            !addresses.Contains(site.Address.AbsoluteUri) &&
            !settings.HiddenHomeSites.Contains(site.Address.AbsoluteUri, StringComparer.Ordinal))).ToArray();
        RestoreHomeSitesButton.Visibility = settings.HiddenHomeSites.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        RestorePresetsSettingsButton.IsEnabled = settings.HiddenHomeSites.Length > 0;
    }

    private void HomeSitesSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (FindDescendant<UniformGrid>(HomeSites) is not { } grid)
            return;
        double width = e.NewSize.Width;
        grid.Columns = width >= 660 ? 6 : width >= 510 ? 5 : width >= 350 ? 4 : 3;
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
                return match;
            if (FindDescendant<T>(child) is { } nested)
                return nested;
        }
        return null;
    }

    private void InitializeSearchMenu()
    {
        foreach (var provider in SearchProvider.Choices)
        {
            var item = new MenuItem { Header = provider.Name, Tag = provider, IsCheckable = true };
            item.Click += SearchEngineSelected;
            EngineButton.ContextMenu.Items.Add(item);
        }
        DisplaySearchProvider(SearchProvider.FromId(settings.SearchEngine));
    }

    private void DisplaySearchProvider(SearchProvider provider)
    {
        EngineName.Text = provider.Name;
        AutomationProperties.SetName(EngineButton, $"选择搜索引擎，当前为{provider.Name}");
        foreach (var item in EngineButton.ContextMenu.Items.OfType<MenuItem>())
            item.IsChecked = Equals(item.Tag, provider);
    }

    private void EngineClicked(object sender, RoutedEventArgs e)
    {
        var menu = EngineButton.ContextMenu;
        menu.PlacementTarget = EngineButton;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private void SearchEngineSelected(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: SearchProvider provider })
            return;
        settings.SearchEngine = provider.Id;
        DisplaySearchProvider(provider);
        QueueSave();
        Dispatcher.BeginInvoke(new Action(() => HomeQuery.Focus()), DispatcherPriority.Input);
    }

    private async void HomeSubmitClicked(object sender, RoutedEventArgs e) =>
        await NavigateInputAsync(HomeQuery);

    private async void HomeSiteClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: HomeSite site })
            return;

        if (site.Tab is { } savedTab)
        {
            var previous = Current;
            Tabs.SelectedItem = savedTab;
            if (previous is { IsFavorite: false } && IsHomeTab(previous) &&
                !ReferenceEquals(previous, savedTab) && workspace.Tabs.Count > 1)
                workspace.Close(previous);
        }
        else if (Current is { } current)
            await workspace.NavigateAsync(current, site.Address);
    }

    private void AddHomeSiteClicked(object sender, RoutedEventArgs e)
    {
        var input = new TextBox();
        var name = new TextBox { MaxLength = 100 };
        ShowPrompt("添加快捷网站", "保存后，可从首页或侧栏一键打开。", "网站地址", input, () =>
        {
            var address = ParseWebInput(input.Text.Trim());
            if (address is null || !PadWorkspace.CanFavorite(address))
                return "请输入有效的网址，例如 example.com。";
            if (FindHomeFavorite(address) is not null)
                return "这个网址已经收藏，可在侧栏右键修改名称。";

            string? customName = string.IsNullOrWhiteSpace(name.Text) ? null : name.Text.Trim();
            var tab = workspace.Tabs.FirstOrDefault(item => SameHomeAddress(item.CommittedAddress, address));
            if (tab is null)
                workspace.Create(PageTitle(address), restoreAddress: address, favoriteAddress: address, customTitle: customName)
                    .Icon = PresetFor(address)?.Icon;
            else
            {
                workspace.SetFavorite(tab, address);
                if (customName is not null) workspace.Rename(tab, customName);
            }
            ShowTransientStatus("已添加到快捷访问");
            return null;
        }, "添加网站", name);
    }

    private void RemoveHomeSiteClicked(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { DataContext: HomeSite site })
            RemoveHomeSite(site);
    }

    private void RemoveHomeSiteButtonClicked(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is Button { DataContext: HomeSite site })
            RemoveHomeSite(site);
    }

    private void RemoveHomeSite(HomeSite site)
    {
        if (defaultHomeSites.Any(preset => SameHomeAddress(preset.Address, site.Address)) &&
            !settings.HiddenHomeSites.Contains(site.Address.AbsoluteUri, StringComparer.Ordinal))
            settings.HiddenHomeSites = [.. settings.HiddenHomeSites, site.Address.AbsoluteUri];
        if (site.Tab is { } tab)
            workspace.SetFavorite(tab, null);
        RefreshHomeSites();
        QueueSave();
        ShowTransientStatus($"已从快捷访问移除「{site.Name}」");
    }

    private void RestoreHomeSitesClicked(object sender, RoutedEventArgs e)
    {
        if (settings.HiddenHomeSites.Length == 0)
            return;
        settings.HiddenHomeSites = [];
        RefreshHomeSites();
        QueueSave();
        ShowTransientStatus("已恢复默认快捷网站");
    }

    private void WallpaperCaptionClicked(object sender, MouseButtonEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(HomeWallpaperCaption.Text))
            ShowTransientStatus(HomeWallpaperCaption.Text);
    }

    private void HomeMenuOpened(object sender, RoutedEventArgs e) => tabMenu = (ContextMenu)sender;

    private BrowserTab? FindHomeFavorite(Uri address) =>
        workspace.Tabs.FirstOrDefault(tab => SameHomeAddress(tab.FavoriteAddress, address));

    private static bool SameHomeAddress(Uri? left, Uri right) =>
        string.Equals(left?.AbsoluteUri, right.AbsoluteUri, StringComparison.Ordinal);

    private async Task NavigateInputAsync(TextBox input)
    {
        string text = input.Text.Trim();
        if (text.Length == 0 || Current is not { } tab)
        {
            input.Focus();
            return;
        }

        var destination = ParseWebInput(text);
        if (destination is null)
        {
            if (!text.Any(char.IsWhiteSpace) && text.Contains("://", StringComparison.Ordinal))
            {
                const string message = "请输入有效的 HTTP 或 HTTPS 网址。";
                if (input == HomeQuery)
                {
                    HomeInputHint.Text = message;
                    HomeInputHint.Visibility = Visibility.Visible;
                }
                else
                    ShowTransientStatus(message);
                return;
            }
            destination = SearchProvider.FromId(settings.SearchEngine).Search(text);
        }
        HomeInputHint.Visibility = Visibility.Collapsed;
        if (input == HomeQuery)
            HomeQuery.Clear();
        await workspace.NavigateAsync(tab, destination);
        if (ReferenceEquals(tab, Current) && !SettingsOpen)
        {
            if (tab.View.Visibility == Visibility.Visible && tab.View.CoreWebView2 is not null)
                tab.View.Focus();
            else
                Tabs.Focus();
        }
    }

    private static Uri? ParseWebInput(string text)
    {
        if (text.Length == 0 || text.Any(char.IsWhiteSpace))
            return null;
        if (Uri.TryCreate(text, UriKind.Absolute, out var absolute) && PadWorkspace.IsWebAddress(absolute))
            return absolute;
        if (!text.Contains("://", StringComparison.Ordinal) &&
            Uri.TryCreate("https://" + text, UriKind.Absolute, out var assumed) &&
            (assumed.Host.Contains('.') || assumed.HostNameType == UriHostNameType.IPv6 ||
                assumed.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)))
            return assumed;
        return null;
    }
}
