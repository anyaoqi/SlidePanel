using System;
using System.Text.Json.Serialization;
using System.Windows.Input;

namespace SlidePanel.Windows;

internal readonly record struct PanelShortcut(Key Key, ModifierKeys Modifiers)
{
    public static PanelShortcut Default => new(Key.Space, ModifierKeys.Control | ModifierKeys.Shift);

    [JsonIgnore]
    public bool IsValid =>
        (Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) != 0 &&
        (Modifiers & ~(ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows | ModifierKeys.Shift)) == 0 &&
        (Key is >= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9 or >= Key.F1 and <= Key.F24 or Key.Space);

    public bool Register(IntPtr window, int id) =>
        Desktop.RegisterHotKey(window, id, (uint)Modifiers | 0x4000, (uint)KeyInterop.VirtualKeyFromKey(Key));

    public override string ToString()
    {
        string key = Key is >= Key.D0 and <= Key.D9 ? (Key - Key.D0).ToString() : Key.ToString();
        return (Modifiers.HasFlag(ModifierKeys.Control) ? "Ctrl + " : "") +
            (Modifiers.HasFlag(ModifierKeys.Alt) ? "Alt + " : "") +
            (Modifiers.HasFlag(ModifierKeys.Shift) ? "Shift + " : "") +
            (Modifiers.HasFlag(ModifierKeys.Windows) ? "Win + " : "") + key;
    }
}
