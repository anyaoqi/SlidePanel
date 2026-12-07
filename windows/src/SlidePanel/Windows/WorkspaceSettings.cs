using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using SlidePanel.Browser;
using SlidePanel.Storage;

namespace SlidePanel.Windows;

internal enum PanelTheme { System, Light, Dark }
internal enum PanelTriggerMode { MouseAndShortcut, ShortcutOnly, MouseOnly }

internal sealed class WorkspaceSettings
{
    public SavedTab[]? Tabs { get; set; }
    public Guid? ActiveTab { get; set; }
    public string[] HiddenHomeSites { get; set; } = [];
    public string SearchEngine { get; set; } = SearchProvider.Default.Id;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? Pages { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? ActivePage { get; set; }
    public double Width { get; set; } = 620;
    public double? Height { get; set; }
    public double DockTop { get; set; }
    public FloatingPosition? Floating { get; set; }
    public bool SlowMotion { get; set; }
    public int DwellMilliseconds { get; set; } = DefaultDelay;
    public int HideMilliseconds { get; set; } = DefaultDelay;
    public bool? SyncPointerDelays { get; set; }
    public PanelTheme Theme { get; set; }
    public bool GlassEnabled { get; set; } = true;
    public int GlassTransparency { get; set; } = 72;
    public bool ShowWallpaper { get; set; } = true;
    public bool ShowLauncher { get; set; } = true;
    public bool PinHeader { get; set; }
    public bool AutoCheckUpdates { get; set; } = true;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? LastUpdateCheckUtc { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LastNotifiedUpdateVersion { get; set; }
    public DockSide Side { get; set; }
    public EdgeTrigger Trigger { get; set; }
    public PanelTriggerMode TriggerMode { get; set; }
    public PanelShortcut Shortcut { get; set; } = PanelShortcut.Default;

    [JsonIgnore]
    public bool MouseTriggerEnabled => TriggerMode != PanelTriggerMode.ShortcutOnly;
    [JsonIgnore]
    public bool ShortcutTriggerEnabled => TriggerMode != PanelTriggerMode.MouseOnly;

    public const int DefaultDelay = 120;
    public const int MinPointerDelay = 0;
    public const int MaxPointerDelay = 2000;
    public const int PointerDelayStep = 10;
}

internal sealed record SavedTab(Guid Id, string? Address, string? Favorite, string? Name, string? Title = null);

internal sealed class WorkspaceStore(string path)
{
    private string? lastSaved;
    private bool canSave = true;
    public static string LegacyDataDirectory => Path.GetFullPath(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EdgePanel"));
    public static string DataDirectory => Path.GetFullPath(
        Environment.GetEnvironmentVariable("SLIDEPANEL_DATA_DIR") ??
        Environment.GetEnvironmentVariable("EDGEPANEL_DATA_DIR") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SlidePanel"));

    public WorkspaceSettings Read()
    {
        WorkspaceSettings settings = new();
        try
        {
            settings = JsonSerializer.Deserialize<WorkspaceSettings>(File.ReadAllText(path)) ?? new();
        }
        catch (IOException ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { }
        catch (JsonException ex)
        {
            Trace.WriteLine(ex);
            try { File.Copy(path, path + "." + Guid.NewGuid().ToString("N") + ".damaged"); }
            catch (Exception backupError) when (backupError is IOException or UnauthorizedAccessException)
            {
                Trace.WriteLine(backupError);
                canSave = false;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.WriteLine(ex);
            canSave = false;
        }

        if (settings.Tabs is null && settings.Pages is { Length: > 0 } pages)
        {
            var selectedIndex = Math.Clamp(settings.ActivePage ?? 0, 0, pages.Length - 1);
            var tabs = new List<SavedTab>();
            for (int index = 0; index < pages.Length; index++)
            {
                if (ParseAddress(pages[index]) is not { } address)
                    continue;
                var tab = new SavedTab(Guid.NewGuid(), address.AbsoluteUri, null, null);
                tabs.Add(tab);
                if (index == selectedIndex)
                    settings.ActiveTab = tab.Id;
            }
            settings.Tabs = tabs.ToArray();
        }
        settings.Pages = null;
        settings.ActivePage = null;
        settings.HiddenHomeSites ??= [];
        settings.SearchEngine = SearchProvider.FromId(settings.SearchEngine).Id;

        var ids = new HashSet<Guid>();
        settings.Tabs = (settings.Tabs ?? []).OfType<SavedTab>().Select(tab =>
        {
            var id = tab.Id;
            if (id == Guid.Empty || !ids.Add(id))
            {
                id = Guid.NewGuid();
                ids.Add(id);
            }
            var address = ParseAddress(tab.Address);
            var favorite = ParseAddress(tab.Favorite);
            if (!PadWorkspace.CanFavorite(favorite))
                favorite = null;
            return new SavedTab(id, (address ?? favorite)?.AbsoluteUri, favorite?.AbsoluteUri,
                string.IsNullOrWhiteSpace(tab.Name) ? null : tab.Name.Trim(),
                favorite is not null && !string.IsNullOrWhiteSpace(tab.Title) ? tab.Title.Trim() : null);
        }).OrderByDescending(tab => tab.Favorite is not null).ToArray();

        settings.Width = double.IsFinite(settings.Width) ? Math.Clamp(settings.Width, 440, 1200) : 620;
        settings.Height = settings.Height is { } height && double.IsFinite(height) ? Math.Clamp(height, 320, 16000) : null;
        settings.DockTop = double.IsFinite(settings.DockTop) ? Math.Clamp(settings.DockTop, 0, 16000) : 0;
        if (settings.Floating is { } position && (string.IsNullOrWhiteSpace(position.Display) ||
            !double.IsFinite(position.Left) || !double.IsFinite(position.Top) ||
            Math.Abs(position.Left) > 64000 || Math.Abs(position.Top) > 64000))
            settings.Floating = null;
        settings.DwellMilliseconds = NormalizeDelay(settings.DwellMilliseconds);
        settings.HideMilliseconds = NormalizeDelay(settings.HideMilliseconds);
        settings.SyncPointerDelays ??= settings.DwellMilliseconds == settings.HideMilliseconds;
        if (settings.SyncPointerDelays == true)
            settings.HideMilliseconds = settings.DwellMilliseconds;
        if (!Enum.IsDefined(settings.Theme))
            settings.Theme = PanelTheme.System;
        settings.GlassTransparency = Math.Clamp(settings.GlassTransparency, 0, 100);
        if (!Enum.IsDefined(settings.Side))
            settings.Side = DockSide.Right;
        if (!Enum.IsDefined(settings.TriggerMode))
            settings.TriggerMode = PanelTriggerMode.MouseAndShortcut;
        if (settings.Trigger == EdgeTrigger.ShortcutOnly)
        {
            settings.TriggerMode = PanelTriggerMode.ShortcutOnly;
            settings.Trigger = EdgeTrigger.Edge;
        }
        else if (!Enum.IsDefined(settings.Trigger))
            settings.Trigger = EdgeTrigger.Edge;
        if (!settings.Shortcut.IsValid)
            settings.Shortcut = PanelShortcut.Default;
        return settings;
    }

    private static int NormalizeDelay(int delay)
    {
        int clamped = Math.Clamp(delay, WorkspaceSettings.MinPointerDelay, WorkspaceSettings.MaxPointerDelay);
        return (int)Math.Round(clamped / (double)WorkspaceSettings.PointerDelayStep, MidpointRounding.AwayFromZero)
            * WorkspaceSettings.PointerDelayStep;
    }

    public void Save(WorkspaceSettings settings)
    {
        if (!canSave)
            throw new IOException("The original workspace could not be read or backed up.");
        string json = JsonSerializer.Serialize(settings);
        if (lastSaved == json)
            return;

        AtomicFile.WriteText(path, json);
        lastSaved = json;
    }

    public static Uri? ParseAddress(string? text) =>
        Uri.TryCreate(text, UriKind.Absolute, out var uri) &&
        (PadWorkspace.IsWebAddress(uri) || PadWorkspace.IsLocalPdf(uri)) ? uri : null;
}
