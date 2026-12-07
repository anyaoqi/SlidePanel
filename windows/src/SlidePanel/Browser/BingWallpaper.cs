using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using System.Windows.Media.Imaging;

namespace SlidePanel.Browser;

internal sealed class BingWallpaper
{
    private const string FeedUrl = "https://cn.bing.com/HPImageArchive.aspx?format=js&idx=0&n=1&mkt=zh-CN";
    private const string ImageHost = "https://cn.bing.com";

    private readonly string dataDirectory;
    private readonly string imagePath;
    private readonly string metadataPath;
    private readonly string copyrightPath;
    private readonly HttpClient http;
    private readonly DispatcherTimer refreshTimer;
    private readonly SemaphoreSlim gate = new(1, 1);
    private CancellationTokenSource? refreshToken;
    private DateTime? lastAttempt;
    private bool loaded;

    public event Action<BitmapImage?, string?>? ImageChanged;

    public BingWallpaper(string dataDirectory)
    {
        this.dataDirectory = dataDirectory;
        imagePath = Path.Combine(dataDirectory, "bing-wallpaper.jpg");
        metadataPath = Path.Combine(dataDirectory, "bing-wallpaper.txt");
        copyrightPath = Path.Combine(dataDirectory, "bing-wallpaper-copyright.txt");
        http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        refreshTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMinutes(30)
        };
        refreshTimer.Tick += (_, _) => Refresh();
    }

    public void SetEnabled(bool enabled)
    {
        if (enabled == refreshTimer.IsEnabled)
            return;

        if (enabled)
        {
            refreshTimer.Start();
            Refresh();
        }
        else
        {
            refreshTimer.Stop();
            refreshToken?.Cancel();
            refreshToken?.Dispose();
            refreshToken = null;
            lastAttempt = null;
        }
    }

    private void Refresh()
    {
        if (!loaded)
        {
            loaded = true;
            _ = LoadCachedAsync();
        }

        DateTime today = DateTime.Today;
        if (lastAttempt == today)
            return;

        lastAttempt = today;
        refreshToken?.Cancel();
        refreshToken?.Dispose();
        var tokenSource = new CancellationTokenSource();
        refreshToken = tokenSource;
        _ = RefreshAsync(tokenSource.Token);
    }

    private async Task LoadCachedAsync()
    {
        try
        {
            await gate.WaitAsync();
            try
            {
                if (File.Exists(imagePath))
                    Publish(await Task.Run(() => Load(imagePath)), ReadCopyright());
            }
            finally
            {
                gate.Release();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        try
        {
            await gate.WaitAsync(cancellationToken);
            try
            {
                if (ReadStamp(metadataPath) == DateOnly.FromDateTime(DateTime.Today) && File.Exists(imagePath))
                {
                    Publish(await Task.Run(() => Load(imagePath), cancellationToken), ReadCopyright());
                    return;
                }

                using var feed = await http.GetAsync(FeedUrl, cancellationToken);
                feed.EnsureSuccessStatusCode();
                using var json = JsonDocument.Parse(await feed.Content.ReadAsStringAsync(cancellationToken));
                string? relativeUrl = json.RootElement.GetProperty("images")[0].GetProperty("url").GetString();
                string? copyright = json.RootElement.GetProperty("images")[0].TryGetProperty("copyright", out var text)
                    ? text.GetString()
                    : null;
                if (string.IsNullOrWhiteSpace(relativeUrl))
                    return;

                Uri imageUrl = new(new Uri(ImageHost), relativeUrl);
                using var image = await http.GetAsync(imageUrl, cancellationToken);
                image.EnsureSuccessStatusCode();
                Directory.CreateDirectory(dataDirectory);
                string temporaryPath = imagePath + ".tmp";
                await using (var stream = File.Create(temporaryPath))
                    await image.Content.CopyToAsync(stream, cancellationToken);
                File.Move(temporaryPath, imagePath, overwrite: true);
                await File.WriteAllTextAsync(metadataPath, DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd"),
                    cancellationToken);
                await File.WriteAllTextAsync(copyrightPath, copyright ?? "", cancellationToken);
                Publish(await Task.Run(() => Load(imagePath), cancellationToken), copyright);
            }
            catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException or IOException or
                                       UnauthorizedAccessException or JsonException or IndexOutOfRangeException or
                                       KeyNotFoundException or InvalidOperationException or UriFormatException)
            {
                Trace.WriteLine(ex);
                if (!cancellationToken.IsCancellationRequested && File.Exists(imagePath))
                    Publish(Load(imagePath), ReadCopyright());
            }
            finally
            {
                gate.Release();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static DateOnly? ReadStamp(string path)
    {
        if (!File.Exists(path) || !DateOnly.TryParse(File.ReadAllText(path), out var stamp))
            return null;
        return stamp;
    }

    private string? ReadCopyright()
    {
        try
        {
            string text = File.Exists(copyrightPath) ? File.ReadAllText(copyrightPath) : "";
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.WriteLine(ex);
            return null;
        }
    }

    private static BitmapImage? Load(string path)
    {
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Windows.Media.InvalidWmpVersionException)
        {
            Trace.WriteLine(ex);
            return null;
        }
    }

    private void Publish(BitmapImage? image, string? copyright)
    {
        if (image is not null)
            ImageChanged?.Invoke(image, copyright);
    }
}
