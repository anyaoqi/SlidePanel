using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Microsoft.Web.WebView2.Core;

namespace SlidePanel.Windows;

public partial class PanelWindow
{
    private const string Personalize = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    private static readonly (string Key, string Light, string Dark)[] Palette =
    [
        ("BaseSurface", "#C9D2EA", "#23283B"),
        ("FieldSurface", "#B8FFFFFF", "#AA40495F"),
        ("FieldFocused", "#D8FFFFFF", "#D54B566E"),
        ("TileSurface", "#B2FFFFFF", "#6E4A5978"),
        ("PopupSurface", "#EDF0F8", "#30374B"),
        ("RailSurface", "#A9B8C7DD", "#B21D2331"),
        ("SettingSurface", "#7DFBFCFF", "#70475167"),
        ("SettingsMenuTint", "#186478A4", "#1E7D8FAC"),
        ("SettingsMenuSurface", "#246478A4", "#2A7D8FAC"),
        ("AmbientTint", "#38FFFFFF", "#227D99D1"),
        ("Outline", "#2A43516F", "#4397A5C1"),
        ("TextPrimary", "#182037", "#F3F4FB"),
        ("TextSecondary", "#3C4863", "#C4CBDF"),
        ("ControlHover", "#265C709D", "#3698A8CA"),
        ("ControlPressed", "#40526897", "#5093A6CD"),
        ("ControlActive", "#8CFFFFFF", "#614E5E82"),
        ("Accent", "#354D85", "#C0D1FF"),
        ("ActionSurface", "#2E5985", "#3C6694"),
        ("ActionText", "#FFFFFF", "#FFFFFF"),
        ("ActionHover", "#234C75", "#4A77A9"),
        ("ActionPressed", "#193E61", "#365985"),
        ("GripMark", "#8397B0", "#8298B4"),
        ("IconSurface", "#F8FAFF", "#F8FAFF"),
        ("DangerText", "#8D3B38", "#FFB1AD"),
        ("DangerHover", "#24C42B1C", "#36FF6B6B"),
        ("DangerPressed", "#3CC42B1C", "#50FF6B6B")
    ];

    internal ResourceDictionary AppearanceResources { get; } = new();
    private bool? darkAppearance;
    private bool? highContrastAppearance;
    private bool? acrylicRequested;
    private bool acrylicEnabled;
    private GradientStop? wallpaperVeilTop;
    private GradientStop? wallpaperVeilMiddle;
    private GradientStop? wallpaperVeilBottom;

    private static bool SystemPrefersDark() => Equals(Registry.GetValue(Personalize, "AppsUseLightTheme", 1), 0);

    private void ApplyAppearance()
    {
        bool dark = settings.Theme == PanelTheme.Dark || settings.Theme == PanelTheme.System && SystemPrefersDark();
        bool highContrast = SystemParameters.HighContrast;
        bool paletteChanged = darkAppearance != dark || highContrastAppearance != highContrast;
        if (paletteChanged || highContrast)
        {
            darkAppearance = dark;
            highContrastAppearance = highContrast;
            foreach (var (key, light, night) in Palette)
                AppearanceResources[key] = highContrast ? HighContrastBrush(key)
                    : new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? night : light));
        }

        if (source is not null)
        {
            bool enable = settings.GlassEnabled && !highContrast &&
                !Equals(Registry.GetValue(Personalize, "EnableTransparency", 1), 0);
            if (acrylicRequested != enable || paletteChanged)
            {
                acrylicRequested = enable;
                acrylicEnabled = Desktop.SetAcrylic(hwnd, enable, dark);
            }
            var surface = acrylicEnabled ? Brushes.Transparent : (SolidColorBrush)AppearanceResources["BaseSurface"];
            Background = surface;
            source.CompositionTarget.BackgroundColor = surface.Color;
        }
        if (source is null)
            return;
        UpdateGlassTint();
        UpdateWallpaperVeil(dark);
        UpdateWallpaperLayerVisibility();
    }

    private static Brush HighContrastBrush(string key) => key switch
    {
        "TextPrimary" or "TextSecondary" or "Outline" or "GripMark" => SystemColors.WindowTextBrush,
        "Accent" or "DangerText" => SystemColors.HotTrackBrush,
        "ActionSurface" or "ActionHover" or "ActionPressed" => SystemColors.HighlightBrush,
        "ActionText" => SystemColors.HighlightTextBrush,
        "ControlHover" or "ControlPressed" or "ControlActive" or "FieldFocused" or
            "DangerHover" or "DangerPressed" => SystemColors.ControlBrush,
        "AmbientTint" or "SettingsMenuTint" => Brushes.Transparent,
        _ => SystemColors.WindowBrush
    };

    private void UpdateWallpaperLayerVisibility()
    {
        bool showImage = settings.ShowWallpaper && !SystemParameters.HighContrast && HomeWallpaperBrush.ImageSource is not null;
        HomeWallpaperLayer.Visibility = showImage ? Visibility.Visible : Visibility.Collapsed;
        HomeWallpaperCaptionPill.Visibility = showImage && !string.IsNullOrWhiteSpace(HomeWallpaperCaption.Text)
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateWallpaperVeil(bool dark)
    {
        wallpaperVeilTop ??= ((LinearGradientBrush)HomeWallpaperVeil.Fill).GradientStops[0];
        wallpaperVeilMiddle ??= ((LinearGradientBrush)HomeWallpaperVeil.Fill).GradientStops[1];
        wallpaperVeilBottom ??= ((LinearGradientBrush)HomeWallpaperVeil.Fill).GradientStops[2];
        if (dark)
        {
            wallpaperVeilTop.Color = Color.FromArgb(214, 20, 26, 42);
            wallpaperVeilMiddle.Color = Color.FromArgb(180, 20, 26, 42);
            wallpaperVeilBottom.Color = Color.FromArgb(128, 20, 26, 42);
        }
        else
        {
            wallpaperVeilTop.Color = Color.FromArgb(204, 255, 255, 255);
            wallpaperVeilMiddle.Color = Color.FromArgb(155, 255, 255, 255);
            wallpaperVeilBottom.Color = Color.FromArgb(102, 255, 255, 255);
        }
    }

    private void UpdateGlassTint()
    {
        var color = ((SolidColorBrush)AppearanceResources["BaseSurface"]).Color;
        if (acrylicEnabled)
        {
            // Keep light-mode tint high enough so dark slate text stays legible over dark desktops.
            double maxTransparency = darkAppearance == true ? .58 : .72;
            color.A = (byte)Math.Round(255 * (1 - settings.GlassTransparency / 100d * maxTransparency));
        }
        AppearanceResources["GlassTint"] = new SolidColorBrush(color);
        // The floating header sits on top of page content, so keep it more opaque than the shell.
        var header = color;
        header.A = (byte)Math.Round(color.A + (255 - color.A) * .92);
        AppearanceResources["HeaderTint"] = new SolidColorBrush(header);
    }

    private void ApplyBrowserTheme()
    {
        bool dark = darkAppearance == true;
        var scheme = settings.Theme switch
        {
            PanelTheme.Light => CoreWebView2PreferredColorScheme.Light,
            PanelTheme.Dark => CoreWebView2PreferredColorScheme.Dark,
            _ => CoreWebView2PreferredColorScheme.Auto
        };
        workspace?.SetAppearance(scheme, dark);
    }

    private void ThemeClicked(object sender, RoutedEventArgs e)
    {
        if (refreshingSettings) return;
        settings.Theme = Enum.Parse<PanelTheme>((string)((RadioButton)sender).Tag);
        ApplyAppearance();
        ApplyBrowserTheme();
        ConfigureHeaderChrome(!settings.PinHeader);
        QueueSave();
    }

    private void GlassClicked(object sender, RoutedEventArgs e)
    {
        settings.GlassEnabled = GlassToggle.IsChecked == true;
        ApplyAppearance();
        RefreshGlassControls();
        QueueSave();
    }

    private void TransparencyChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!SettingsOpen) return;
        settings.GlassTransparency = (int)e.NewValue;
        UpdateGlassTint();
        RefreshGlassControls();
        QueueSave();
    }

    private void RefreshGlassControls()
    {
        GlassTransparencySlider.IsEnabled = acrylicEnabled;
        TransparencyValue.Text = $"{settings.GlassTransparency}%";
        GlassHint.Visibility = settings.GlassEnabled && !acrylicEnabled ? Visibility.Visible : Visibility.Collapsed;
    }

    private void WallpaperToggleClicked(object sender, RoutedEventArgs e)
    {
        settings.ShowWallpaper = WallpaperToggle.IsChecked == true;
        bingWallpaper.SetEnabled(settings.ShowWallpaper);
        UpdateWallpaperLayerVisibility();
        QueueSave();
    }
}
