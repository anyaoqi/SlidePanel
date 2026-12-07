using System;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SlidePanel.Windows;

internal sealed record UpdateRelease(Version Version, string Tag, string ReleaseUrl)
{
    public string DisplayVersion => $"{Version.Major}.{Version.Minor}.{Math.Max(0, Version.Build)}";
}

internal static class UpdateChecker
{
    private const string RepositoryUrl = "https://github.com/anyaoqi/SlidePanel";
    private const string LatestReleaseUrl = RepositoryUrl + "/releases/latest";
    private const string ReleasesUrl = RepositoryUrl + "/releases";

    private static readonly Lazy<Version> Current = new(ReadCurrentVersion);
    private static readonly HttpClient Http = CreateClient();

    public static Version CurrentVersion => Current.Value;
    public static string CurrentVersionText
    {
        get
        {
            var version = CurrentVersion;
            return $"{version.Major}.{version.Minor}.{Math.Max(0, version.Build)}";
        }
    }

    public static string ReleasesPage => ReleasesUrl;

    public static async Task<UpdateRelease?> GetLatestAsync(CancellationToken cancellationToken = default)
    {
        string? overrideUrl = Environment.GetEnvironmentVariable("SLIDEPANEL_UPDATE_URL");
        return string.IsNullOrWhiteSpace(overrideUrl)
            ? await ReadLatestReleaseAsync(cancellationToken)
            : await ReadManifestAsync(overrideUrl.Trim(), cancellationToken);
    }

    private static async Task<UpdateRelease?> ReadLatestReleaseAsync(CancellationToken cancellationToken)
    {
        using var response = await Http.GetAsync(LatestReleaseUrl, HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"GitHub Releases returned {(int)response.StatusCode}.");

        Uri? finalUri = response.RequestMessage?.RequestUri;
        if (finalUri is null)
            return null;
        if (!finalUri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) &&
            !finalUri.Host.Equals("www.github.com", StringComparison.OrdinalIgnoreCase))
            throw new HttpRequestException("Unexpected GitHub Releases host.");

        const string marker = "/releases/tag/";
        string path = finalUri.AbsolutePath.TrimEnd('/');
        int index = path.LastIndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (index < 0)
        {
            if (!path.EndsWith("/releases", StringComparison.OrdinalIgnoreCase))
                throw new HttpRequestException("Unexpected GitHub Releases response.");
            return null;
        }

        string tag = Uri.UnescapeDataString(path[(index + marker.Length)..]);
        if (!TryParseVersion(tag, out var version))
            throw new HttpRequestException("Unrecognized GitHub release version.");

        return new UpdateRelease(version, tag,
            $"{RepositoryUrl}/releases/tag/{Uri.EscapeDataString(tag)}");
    }

    private static async Task<UpdateRelease?> ReadManifestAsync(string url, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException("更新清单地址无效。");

        using var response = await Http.GetAsync(uri, HttpCompletionOption.ResponseContentRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        var root = document.RootElement;

        string? versionText = ReadString(root, "version") ?? ReadString(root, "tag_name") ??
            ReadString(root, "tag");
        if (!TryParseVersion(versionText, out var version))
            throw new JsonException("更新清单缺少有效的 version 字段。");

        string tag = ReadString(root, "tag") ?? ReadString(root, "tag_name") ?? $"v{version}";
        string? releaseUrl = ReadString(root, "url") ?? ReadString(root, "html_url") ??
            ReadString(root, "release_url");
        return new UpdateRelease(version, tag, SafeReleaseUrl(releaseUrl));
    }

    private static string? ReadString(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value))
            return null;
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString()?.Trim(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null
        };
    }

    private static string SafeReleaseUrl(string? candidate)
    {
        if (Uri.TryCreate(candidate, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
            return uri.AbsoluteUri;
        return ReleasesUrl;
    }

    private static bool TryParseVersion(string? text, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(text))
            return false;

        string value = text.Trim();
        if (value.StartsWith('v') || value.StartsWith('V'))
            value = value[1..];
        int suffix = value.IndexOfAny(['-', '+']);
        if (suffix >= 0)
            value = value[..suffix];
        if (!Version.TryParse(value, out var parsed))
            return false;

        version = new Version(parsed.Major, parsed.Minor, Math.Max(0, parsed.Build));
        return true;
    }

    private static Version ReadCurrentVersion()
    {
        var assembly = typeof(UpdateChecker).Assembly;
        string? informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;
        if (TryParseVersion(informational, out var version))
            return version;

        var assemblyVersion = assembly.GetName().Version;
        return assemblyVersion is null
            ? new Version(0, 0, 0)
            : new Version(assemblyVersion.Major, assemblyVersion.Minor, Math.Max(0, assemblyVersion.Build));
    }

    private static HttpClient CreateClient()
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = true,
            AutomaticDecompression = DecompressionMethods.All
        };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SlidePanel-Updater/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd(
            "text/html,application/xhtml+xml,application/json;q=0.9,*/*;q=0.8");
        return client;
    }
}
