using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace SlidePanel.Browser;

internal sealed class BrowserTab : INotifyPropertyChanged
{
    private string title;
    private string? customTitle;
    private string? groupLabel;
    private Uri? favoriteAddress;
    private ImageSource? icon;
    private bool isLoading;

    public BrowserTab(string title, Guid id)
    {
        this.title = title;
        Id = id;
    }

    public Guid Id { get; }
    public WebView2CompositionControl View { get; set; } = new() { Visibility = Visibility.Hidden };
    public Uri? LocalPdf { get; set; }
    public Uri? RequestedAddress { get; set; }
    public Uri? CommittedAddress { get; set; }
    public bool PendingRestore { get; set; }
    public string? Failure { get; set; }
    public string? StatusMessage { get; set; }
    public bool NeedsNewView { get; set; }
    public int RequestRevision { get; set; }
    public string? NavigationUri { get; set; }
    public ulong NavigationId { get; set; }
    public ulong? DownloadNavigationId { get; set; }
    public bool Initialized { get; set; }

    public bool IsLoading
    {
        get => isLoading;
        set
        {
            if (value == isLoading)
                return;
            isLoading = value;
            Changed(nameof(IsLoading));
        }
    }
    public string Title
    {
        get => customTitle ?? title;
        set
        {
            if (value == title)
                return;
            title = value;
            Changed(nameof(Title));
            Changed(nameof(RailTip));
        }
    }

    public string? CustomTitle
    {
        get => customTitle;
        set
        {
            if (value == customTitle)
                return;
            customTitle = value;
            Changed(nameof(Title));
            Changed(nameof(RailTip));
            Changed(nameof(FavoriteInitial));
        }
    }

    public Uri? FavoriteAddress
    {
        get => favoriteAddress;
        set
        {
            if (value == favoriteAddress)
                return;
            favoriteAddress = value;
            Changed(nameof(IsFavorite));
            Changed(nameof(KindLabel));
            Changed(nameof(RailTip));
            Changed(nameof(FavoriteInitial));
        }
    }

    public bool IsFavorite => FavoriteAddress is not null;
    public string KindLabel => IsFavorite ? "常用" : "临时";
    public string RailTip => $"{Title}（{KindLabel}）";

    public string FavoriteInitial
    {
        get
        {
            string label = CustomTitle ?? FavoriteAddress?.Host ?? "";
            if (CustomTitle is null && label.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
                label = label[4..];
            return StringInfo.GetNextTextElement(label).ToUpperInvariant();
        }
    }

    public string? GroupLabel
    {
        get => groupLabel;
        set
        {
            if (value == groupLabel)
                return;
            groupLabel = value;
            Changed(nameof(GroupLabel));
        }
    }

    public ImageSource? Icon
    {
        get => icon;
        set
        {
            if (icon == value)
                return;
            icon = value;
            Changed(nameof(Icon));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}

internal sealed class PadWorkspace(Grid host, string dataDirectory) : IDisposable
{
    public const string StartHost = "start.slidepanel.example";
    public static Uri DraftPage { get; } = new($"https://{StartHost}/draft.html");
    public static Uri GuidePage { get; } = new($"https://{StartHost}/guide.html");

    private const string HorizontalScrollbarScript = """
        (() => {
            const stylesheet = new CSSStyleSheet();
            stylesheet.replaceSync(`
                @media (forced-colors: none) {
                    ::-webkit-scrollbar {
                        height: 14px !important;
                    }
                    ::-webkit-scrollbar-track:horizontal {
                        background: light-dark(rgb(100 116 139 / 4%), rgb(203 213 225 / 5%)) !important;
                    }
                    ::-webkit-scrollbar-track:horizontal:hover,
                    :where(html[data-slidepanel-scrollbar-near], html[data-slidepanel-scrollbar-near] *)::-webkit-scrollbar-track:horizontal {
                        background: light-dark(rgb(100 116 139 / 12%), rgb(203 213 225 / 13%)) !important;
                    }
                    ::-webkit-scrollbar-thumb:horizontal {
                        background: linear-gradient(
                            light-dark(rgb(100 116 139 / 18%), rgb(226 232 240 / 23%)),
                            light-dark(rgb(100 116 139 / 26%), rgb(203 213 225 / 17%))
                        ) padding-box !important;
                        border: 2px solid transparent !important;
                        border-radius: 6px !important;
                    }
                    ::-webkit-scrollbar-thumb:horizontal:hover,
                    :where(html[data-slidepanel-scrollbar-near], html[data-slidepanel-scrollbar-near] *)::-webkit-scrollbar-thumb:horizontal {
                        background: light-dark(rgb(71 85 105 / 65%), rgb(203 213 225 / 62%)) padding-box !important;
                    }
                    ::-webkit-scrollbar-thumb:horizontal:active {
                        background: light-dark(rgb(71 85 105 / 82%), rgb(203 213 225 / 80%)) padding-box !important;
                    }
                }
            `);
            document.adoptedStyleSheets.push(stylesheet);
        })()
        """;

    private Task<CoreWebView2Environment>? environment;
    private readonly DraftBridge draft = new(Path.Combine(dataDirectory, "draft.txt"));
    private readonly string faviconDirectory = Path.Combine(dataDirectory, "favicons");
    private string? pagesDirectory;
    private bool disposed;
    private bool darkTheme;
    private CoreWebView2PreferredColorScheme colorScheme;

    public ObservableCollection<BrowserTab> Tabs { get; } = [];
    public BrowserTab? Active { get; private set; }
    public BrowserTab? LastDownloadTab { get; private set; }
    public event Action? Changed;
    public event Action? StateChanged;
    public event Action<BrowserTab>? SelectRequested;
    public event Action<BrowserTab>? ViewReady;
    public event Action<string>? Report;

    public void SetAppearance(CoreWebView2PreferredColorScheme scheme, bool dark)
    {
        colorScheme = scheme;
        darkTheme = dark;
        foreach (var tab in Tabs)
            ApplyViewBackground(tab.View, tab.RequestedAddress);
        var web = Tabs.Select(tab => tab.View.CoreWebView2).FirstOrDefault(view => view is not null);
        if (web is not null)
            ApplyColorScheme(web);
    }

    private string EnsurePagesDirectory()
    {
        if (pagesDirectory is not null)
            return pagesDirectory;
        string targetDir = Path.Combine(dataDirectory, "Pages");
        Directory.CreateDirectory(targetDir);
        var assembly = typeof(PadWorkspace).Assembly;
        foreach (string name in new[] { "draft.html", "guide.html" })
        {
            using var stream = assembly.GetManifestResourceStream($"SlidePanel.Pages.{name}");
            if (stream is null)
                continue;
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            byte[] content = buffer.ToArray();
            string path = Path.Combine(targetDir, name);
            if (!File.Exists(path) || !File.ReadAllBytes(path).AsSpan().SequenceEqual(content))
                File.WriteAllBytes(path, content);
        }
        return pagesDirectory = targetDir;
    }

    private System.Drawing.Color DefaultPageColor(Uri? address) =>
        address?.Host == StartHost
            ? System.Drawing.Color.Transparent
            : (darkTheme ? System.Drawing.Color.FromArgb(255, 35, 40, 59) : System.Drawing.Color.White);

    private void ApplyViewBackground(WebView2CompositionControl view, Uri? address)
    {
        try { view.DefaultBackgroundColor = DefaultPageColor(address); }
        catch (Exception ex) when (ex is InvalidOperationException or COMException)
        {
            Trace.WriteLine(ex);
        }
    }

    private void ApplyColorScheme(CoreWebView2 web)
    {
        try { web.Profile.PreferredColorScheme = colorScheme; }
        catch (Exception ex) when (ex is NotImplementedException or COMException or InvalidOperationException)
        {
            Trace.WriteLine(ex);
        }
    }

    public BrowserTab Create(string title, Guid? id = null, Uri? restoreAddress = null,
        Uri? favoriteAddress = null, string? customTitle = null)
    {
        var tab = new BrowserTab(title, id ?? Guid.NewGuid())
        {
            RequestedAddress = restoreAddress,
            PendingRestore = restoreAddress is not null,
            FavoriteAddress = favoriteAddress,
            CustomTitle = customTitle
        };
        ApplyViewBackground(tab.View, restoreAddress);
        tab.Icon = TryLoadCachedFavicon(favoriteAddress ?? restoreAddress);
        host.Children.Add(tab.View);
        if (tab.IsFavorite)
            Tabs.Insert(Tabs.TakeWhile(item => item.IsFavorite).Count(), tab);
        else
            Tabs.Add(tab);
        UpdateGroups();
        StateChanged?.Invoke();
        return tab;
    }

    public void Select(BrowserTab? tab, bool restore = true)
    {
        if (Active is not null && Active != tab)
            Active.View.Visibility = Visibility.Hidden;
        Active = tab;
        if (tab is not null)
        {
            tab.View.Visibility = tab.Failure is null &&
                (tab.RequestedAddress is not null || tab.View.CoreWebView2 is not null)
                ? Visibility.Visible : Visibility.Hidden;
            if (restore)
                RestoreActiveTab();
        }
        Changed?.Invoke();
        StateChanged?.Invoke();
    }

    public void RestoreActiveTab()
    {
        if (Active is { PendingRestore: true, RequestedAddress: { } address } tab)
            _ = NavigateAsync(tab, address);
    }

    public void SetFavorite(BrowserTab tab, Uri? address)
    {
        if (tab.FavoriteAddress == address || address is not null && !CanFavorite(address))
            return;
        tab.FavoriteAddress = address;
        int firstTemporary = Tabs.Count(item => item.IsFavorite);
        Tabs.Move(Tabs.IndexOf(tab), tab.IsFavorite ? firstTemporary - 1 : firstTemporary);
        UpdateGroups();
        StateChanged?.Invoke();
    }

    public void MoveFavorite(BrowserTab tab, int offset)
    {
        int from = Tabs.IndexOf(tab);
        int to = from + offset;
        if (from < 0 || !tab.IsFavorite || to < 0 || to >= Tabs.Count || !Tabs[to].IsFavorite)
            return;
        Tabs.Move(from, to);
        UpdateGroups();
        StateChanged?.Invoke();
    }

    public void Rename(BrowserTab tab, string? title)
    {
        tab.CustomTitle = title;
        StateChanged?.Invoke();
    }

    public void ResetFavorite(BrowserTab tab)
    {
        tab.RequestRevision++;
        ReplaceView(tab);
        tab.CommittedAddress = null;
        tab.Failure = null;
        tab.IsLoading = false;
        tab.StatusMessage = null;
        tab.PendingRestore = true;
        RecordAddress(tab, tab.FavoriteAddress);
        if (tab.Icon is null)
            tab.Icon = TryLoadCachedFavicon(tab.FavoriteAddress);
    }

    public void Stop(BrowserTab tab)
    {
        tab.IsLoading = false;
        tab.StatusMessage = null;
        try { tab.View.CoreWebView2?.Stop(); }
        catch (Exception ex) when (ex is InvalidOperationException or COMException)
        {
            Trace.WriteLine(ex);
        }
        if (ReferenceEquals(tab, Active))
        {
            Report?.Invoke("");
            Changed?.Invoke();
        }
    }

    private void UpdateGroups()
    {
        bool firstFavorite = true;
        bool firstTemporary = true;
        foreach (var tab in Tabs)
        {
            tab.GroupLabel = tab.IsFavorite ? (firstFavorite ? "常用" : null) :
                (firstTemporary && !firstFavorite ? "临时" : null);
            if (tab.IsFavorite)
                firstFavorite = false;
            else
                firstTemporary = false;
        }
    }

    public async Task NavigateAsync(BrowserTab tab, Uri uri)
    {
        int revision = ++tab.RequestRevision;
        tab.PendingRestore = false;
        tab.Failure = null;
        tab.IsLoading = true;
        tab.StatusMessage = "正在加载…";
        RecordAddress(tab, uri);
        ApplyViewBackground(tab.View, uri);
        if (IsLocalPdf(uri))
        {
            tab.LocalPdf = uri;
            if (!File.Exists(uri.LocalPath))
            {
                Fail(tab, "找不到此 PDF 文件。可能已被移动或重命名，请重新选择。");
                return;
            }
        }

        try
        {
            if (tab.NeedsNewView)
                ReplaceView(tab);
            tab.View.Visibility = ReferenceEquals(tab, Active) ? Visibility.Visible : Visibility.Hidden;
            NotifyIfActive(tab);
            if (await PrepareAsync(tab) is { } web)
            {
                if (tab.RequestRevision == revision)
                {
                    web.Navigate(uri.AbsoluteUri);
                    ViewReady?.Invoke(tab);
                }
            }
        }
        catch (WebView2RuntimeNotFoundException)
        {
            if (!disposed && Tabs.Contains(tab) && tab.RequestRevision == revision)
                Fail(tab, "请先安装 Microsoft Edge WebView2 Runtime，再重试打开页面。");
        }
        catch (Exception ex)
        {
            Trace.WriteLine(ex);
            if (!disposed && Tabs.Contains(tab) && tab.RequestRevision == revision)
                Fail(tab, "浏览器无法打开此页面。");
        }
    }

    private void RecordAddress(BrowserTab tab, Uri? address)
    {
        if (string.Equals(tab.RequestedAddress?.AbsoluteUri, address?.AbsoluteUri, StringComparison.Ordinal))
            return;
        tab.RequestedAddress = address;
        StateChanged?.Invoke();
    }

    private void Fail(BrowserTab tab, string message)
    {
        tab.IsLoading = false;
        tab.StatusMessage = null;
        tab.Failure = message;
        tab.View.Visibility = Visibility.Hidden;
        if (ReferenceEquals(tab, Active))
        {
            Report?.Invoke("");
            Changed?.Invoke();
        }
    }

    private void ReplaceView(BrowserTab tab)
    {
        var old = tab.View;
        tab.View = new WebView2CompositionControl { Visibility = Visibility.Hidden };
        ApplyViewBackground(tab.View, tab.FavoriteAddress ?? tab.RequestedAddress);
        tab.Initialized = false;
        tab.NeedsNewView = false;
        tab.IsLoading = false;
        tab.StatusMessage = null;
        tab.Icon = TryLoadCachedFavicon(tab.FavoriteAddress);
        tab.NavigationUri = null;
        tab.NavigationId = 0;
        tab.DownloadNavigationId = null;
        if (LastDownloadTab == tab)
            LastDownloadTab = null;
        host.Children.Remove(old);
        old.Dispose();
        host.Children.Add(tab.View);
    }

    public void Close(BrowserTab tab)
    {
        if (ReferenceEquals(Active, tab))
            Select(null);
        Tabs.Remove(tab);
        if (LastDownloadTab == tab)
            LastDownloadTab = null;
        host.Children.Remove(tab.View);
        tab.View.Dispose();
        UpdateGroups();
        StateChanged?.Invoke();
    }

    public void Dispose()
    {
        disposed = true;
        while (Tabs.Count > 0)
            Close(Tabs[^1]);
    }

    public static bool IsWebAddress(Uri? uri) => uri?.Scheme is "https" or "http";
    public static bool CanFavorite(Uri? uri) => IsWebAddress(uri) && uri!.Host != StartHost;

    public static bool IsLocalPdf(Uri? uri) =>
        uri is { IsFile: true } && string.Equals(Path.GetExtension(uri.LocalPath), ".pdf", StringComparison.OrdinalIgnoreCase);

    private async Task<CoreWebView2?> PrepareAsync(BrowserTab tab)
    {
        var view = tab.View;
        if (view.CoreWebView2 is { } existing)
            return existing;

        if (environment is null || environment.IsFaulted)
            environment = CoreWebView2Environment.CreateAsync(userDataFolder: Path.Combine(dataDirectory, "Browser"));
        var profile = await environment;
        if (disposed || !Tabs.Contains(tab) || tab.View != view)
            return null;

        await view.EnsureCoreWebView2Async(profile);
        if (disposed || !Tabs.Contains(tab) || tab.View != view)
            return null;

        var web = view.CoreWebView2;
        // Concurrent callers can await the same WebView initialization.
        if (tab.Initialized)
            return web;
        tab.Initialized = true;
        ApplyColorScheme(web);
        web.SetVirtualHostNameToFolderMapping(StartHost, EnsurePagesDirectory(),
            CoreWebView2HostResourceAccessKind.Deny);
        web.Settings.AreHostObjectsAllowed = false;
        web.Settings.IsWebMessageEnabled = false;
        web.Settings.AreDevToolsEnabled = false;
        ulong? scrollbarNavigation = null;
        bool scrollbarNearby = false;

        void UpdateScrollbarProximity(bool pointerInside)
        {
            if (scrollbarNavigation != tab.NavigationId)
                return;

            double revealDepth = scrollbarNearby ? 40 : 28;
            bool nearby = pointerInside && Mouse.GetPosition(view).Y >= view.ActualHeight - revealDepth;
            if (nearby == scrollbarNearby)
                return;

            scrollbarNearby = nearby;
            string show = nearby ? "true" : "false";
            _ = ApplyScrollbarScriptAsync(web, $"document.documentElement.toggleAttribute('data-slidepanel-scrollbar-near', {show})");
        }

        view.AddHandler(UIElement.MouseMoveEvent, new MouseEventHandler((_, _) => UpdateScrollbarProximity(true)),
            handledEventsToo: true);
        view.MouseLeave += (_, _) => UpdateScrollbarProximity(false);
        web.WebMessageReceived += (_, args) => draft.Receive(web, args);
        web.NavigationStarting += (_, args) =>
        {
            if (!Uri.TryCreate(args.Uri, UriKind.Absolute, out var destination) ||
                !(IsWebAddress(destination) || destination.AbsoluteUri == "about:blank" || destination == tab.LocalPdf))
            {
                args.Cancel = true;
                if (ReferenceEquals(tab, Active))
                    Report?.Invoke("此地址需要使用其他应用打开。");
                return;
            }
            web.Settings.IsWebMessageEnabled = destination == DraftPage;
            ApplyViewBackground(view, destination);
            scrollbarNavigation = null;
            scrollbarNearby = false;
            tab.NavigationId = args.NavigationId;
            tab.NavigationUri = args.Uri;
            tab.IsLoading = true;
            tab.StatusMessage = "正在加载…";
            NotifyIfActive(tab);
            if (ReferenceEquals(tab, Active))
                Report?.Invoke("正在加载…");
        };
        web.DOMContentLoaded += async (_, args) =>
        {
            if (args.NavigationId != tab.NavigationId ||
                !Uri.TryCreate(web.Source, UriKind.Absolute, out var address) ||
                !IsWebAddress(address) || address.Host == StartHost)
                return;

            await ApplyScrollbarScriptAsync(web, HorizontalScrollbarScript);
            if (args.NavigationId != tab.NavigationId || tab.View != view)
                return;
            scrollbarNavigation = args.NavigationId;
            UpdateScrollbarProximity(view.IsMouseOver);
        };
        web.NavigationCompleted += (_, args) =>
        {
            if (args.NavigationId != tab.NavigationId || args.NavigationId == tab.DownloadNavigationId)
                return;
            tab.IsLoading = false;
            tab.StatusMessage = null;
            if (args.IsSuccess)
            {
                CommitAddress(tab, web.Source);
                if (ReferenceEquals(tab, Active))
                    Report?.Invoke("");
            }
            else if (args.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
            {
                if (Uri.TryCreate(tab.NavigationUri, UriKind.Absolute, out var attempted) &&
                    (IsWebAddress(attempted) || IsLocalPdf(attempted)))
                    RecordAddress(tab, attempted);
                Fail(tab, DescribeWebError(args.WebErrorStatus));
            }
            else if (ReferenceEquals(tab, Active))
                Report?.Invoke("");
            NotifyIfActive(tab);
        };
        web.HistoryChanged += (_, _) => NotifyIfActive(tab);
        web.SourceChanged += (_, args) =>
        {
            if (!args.IsNewDocument)
                CommitAddress(tab, web.Source);
            NotifyIfActive(tab);
        };
        web.DocumentTitleChanged += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(web.DocumentTitle))
            {
                tab.Title = web.DocumentTitle;
                NotifyIfActive(tab);
                if (tab.IsFavorite && tab.CustomTitle is null)
                    StateChanged?.Invoke();
            }
        };
        TrackFavicon(tab, view, web);
        web.NewWindowRequested += OpenPopup;
        web.DownloadStarting += (_, args) => TrackDownload(tab, args.DownloadOperation);
        web.ProcessFailed += (_, args) =>
        {
            if (args.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited or
                CoreWebView2ProcessFailedKind.RenderProcessExited)
                host.Dispatcher.BeginInvoke(() => HandleProcessFailure(tab, view), DispatcherPriority.Normal);
        };
        Changed?.Invoke();
        return web;
    }

    private static async Task ApplyScrollbarScriptAsync(CoreWebView2 web, string script)
    {
        try { await web.ExecuteScriptAsync(script); }
        catch (Exception ex) when (ex is COMException or InvalidOperationException)
        {
            Trace.WriteLine(ex);
        }
    }

    private void CommitAddress(BrowserTab tab, string source)
    {
        if (Uri.TryCreate(source, UriKind.Absolute, out var address) &&
            (IsWebAddress(address) || IsLocalPdf(address)))
        {
            tab.CommittedAddress = address;
            RecordAddress(tab, address);
        }
    }

    private void HandleProcessFailure(BrowserTab tab, WebView2CompositionControl view)
    {
        if (disposed || tab.View != view || !Tabs.Contains(tab))
            return;
        tab.NeedsNewView = true;
        Fail(tab, "网页进程已退出。可以重新打开此页面。");
    }

    private static string DescribeWebError(CoreWebView2WebErrorStatus status) => status switch
    {
        CoreWebView2WebErrorStatus.HostNameNotResolved => "找不到该网页，请检查网址拼写或 DNS 设置。",
        CoreWebView2WebErrorStatus.ConnectionAborted or
        CoreWebView2WebErrorStatus.ConnectionReset or
        CoreWebView2WebErrorStatus.Disconnected => "网络连接已中断，请检查网络后重试。",
        CoreWebView2WebErrorStatus.Timeout => "连接超时，目标服务器长时间未响应。",
        CoreWebView2WebErrorStatus.CannotConnect => "无法连接到目标服务器。",
        CoreWebView2WebErrorStatus.ServerUnreachable => "服务器暂不可达，请稍后再试。",
        CoreWebView2WebErrorStatus.RedirectFailed => "页面重定向失败或跳转次数过多。",
        CoreWebView2WebErrorStatus.ErrorHttpInvalidServerResponse => "目标服务器返回了无效响应。",
        CoreWebView2WebErrorStatus.CertificateCommonNameIsIncorrect or
        CoreWebView2WebErrorStatus.CertificateExpired or
        CoreWebView2WebErrorStatus.CertificateRevoked or
        CoreWebView2WebErrorStatus.CertificateIsInvalid => "网站安全证书无效或已过期，已阻止加载。",
        CoreWebView2WebErrorStatus.ClientCertificateContainsErrors => "客户端证书存在错误，无法建立安全连接。",
        CoreWebView2WebErrorStatus.ValidAuthenticationCredentialsRequired or
        CoreWebView2WebErrorStatus.ValidProxyAuthenticationRequired => "需要身份验证或代理凭据才能访问此页面。",
        _ => "页面加载失败，请检查网络连接或稍后重试。"
    };

    private string FaviconPath(Uri address)
    {
        string key = address.IsDefaultPort ? address.IdnHost : $"{address.IdnHost}:{address.Port}";
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(key.ToLowerInvariant()));
        return Path.Combine(faviconDirectory, Convert.ToHexString(hash)[..24] + ".png");
    }

    private ImageSource? TryLoadCachedFavicon(Uri? address)
    {
        if (!CanFavorite(address))
            return null;
        try
        {
            string path = FaviconPath(address!);
            if (!File.Exists(path))
                return null;
            using var stream = File.OpenRead(path);
            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            frame.Freeze();
            return frame;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or FormatException)
        {
            Trace.WriteLine(ex);
            return null;
        }
    }

    private void SaveFaviconCache(Uri? address, byte[] pngBytes)
    {
        if (!CanFavorite(address) || pngBytes.Length == 0)
            return;
        string path = FaviconPath(address!);
        _ = Task.Run(() =>
        {
            try
            {
                Directory.CreateDirectory(faviconDirectory);
                string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllBytes(temp, pngBytes);
                File.Move(temp, path, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Trace.WriteLine(ex);
            }
        });
    }

    private void TrackFavicon(BrowserTab tab, WebView2CompositionControl view, CoreWebView2 web)
    {
        int revision = 0;
        web.FaviconChanged += async (_, _) =>
        {
            int request = ++revision;
            try
            {
                if (string.IsNullOrEmpty(web.FaviconUri))
                {
                    if (!tab.IsFavorite)
                        tab.Icon = null;
                    return;
                }

                using var stream = await web.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png);
                if (stream is null || disposed || tab.View != view || request != revision || !Tabs.Contains(tab))
                    return;

                using var buffer = new MemoryStream();
                await stream.CopyToAsync(buffer);
                byte[] bytes = buffer.ToArray();
                if (bytes.Length == 0)
                    return;

                using var imageStream = new MemoryStream(bytes);
                var frame = BitmapFrame.Create(imageStream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                frame.Freeze();
                tab.Icon = frame;
                if (Uri.TryCreate(web.Source, UriKind.Absolute, out var sourceUri))
                    SaveFaviconCache(sourceUri, bytes);
                if (tab.FavoriteAddress is { } fav && CanFavorite(fav) &&
                    (Uri.TryCreate(web.Source, UriKind.Absolute, out var currentUri) &&
                     string.Equals(currentUri.IdnHost, fav.IdnHost, StringComparison.OrdinalIgnoreCase)))
                    SaveFaviconCache(fav, bytes);
                StateChanged?.Invoke();
            }
            catch (Exception ex) when (ex is IOException or FormatException or ArgumentException or
                InvalidOperationException or NotSupportedException or COMException)
            {
                Trace.WriteLine(ex);
            }
        };
    }

    private void NotifyIfActive(BrowserTab tab)
    {
        if (ReferenceEquals(tab, Active))
            Changed?.Invoke();
    }

    private void TrackDownload(BrowserTab tab, CoreWebView2DownloadOperation operation)
    {
        LastDownloadTab = tab;
        if (!string.Equals(operation.Uri, tab.NavigationUri, StringComparison.Ordinal))
            return;

        ulong navigationId = tab.NavigationId;
        tab.DownloadNavigationId = navigationId;
        tab.IsLoading = false;
        tab.StatusMessage = null;
        RecordAddress(tab, tab.CommittedAddress);
        NotifyIfActive(tab);

        void ReportDownloadState()
        {
            if (!ReferenceEquals(tab, Active) || tab.NavigationId != navigationId)
                return;
            Report?.Invoke(operation.State switch
            {
                CoreWebView2DownloadState.Completed => "下载完成",
                CoreWebView2DownloadState.Interrupted when operation.InterruptReason ==
                    CoreWebView2DownloadInterruptReason.UserCanceled => "下载已取消",
                CoreWebView2DownloadState.Interrupted => "下载中断，可在下载列表查看",
                _ => "正在下载…"
            });
        }

        operation.StateChanged += (_, _) => ReportDownloadState();
        ReportDownloadState();
    }

    private async void OpenPopup(object? sender, CoreWebView2NewWindowRequestedEventArgs args)
    {
        if (!args.IsUserInitiated || !Uri.TryCreate(args.Uri, UriKind.Absolute, out var uri) ||
            !(IsWebAddress(uri) || uri.AbsoluteUri == "about:blank"))
        {
            args.Handled = true;
            return;
        }

        using var deferral = args.GetDeferral();
        args.Handled = true;
        var opener = Tabs.FirstOrDefault(candidate => ReferenceEquals(candidate.View.CoreWebView2, sender));
        var tab = Create("新页面");
        try
        {
            if (await PrepareAsync(tab) is { } popup)
            {
                if (IsWebAddress(uri))
                    RecordAddress(tab, uri);
                args.NewWindow = popup;
                popup.WindowCloseRequested += (_, _) =>
                {
                    if (disposed || !Tabs.Contains(tab))
                        return;
                    bool wasActive = ReferenceEquals(tab, Active);
                    Close(tab);
                    if (wasActive && (opener is not null && Tabs.Contains(opener) ? opener : Tabs.FirstOrDefault()) is { } next)
                        SelectRequested?.Invoke(next);
                };
                SelectRequested?.Invoke(tab);
            }
        }
        catch (Exception ex)
        {
            if (!disposed && Tabs.Contains(tab))
                Close(tab);
            if (!disposed)
                Report?.Invoke($"无法打开新页面。{ex.Message}");
        }
    }
}
