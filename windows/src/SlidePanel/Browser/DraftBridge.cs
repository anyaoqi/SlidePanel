using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using SlidePanel.Storage;
using Microsoft.Web.WebView2.Core;

namespace SlidePanel.Browser;

internal sealed class DraftBridge(string path)
{
    private const int MaxDraftLength = 65_536;

    public void Receive(CoreWebView2 web, CoreWebView2WebMessageReceivedEventArgs args)
    {
        try
        {
            if (!IsDraft(args.Source) || !IsDraft(web.Source))
                return;

            string message = args.WebMessageAsJson;
            if (message.Length > MaxDraftLength * 6 + 128)
                return;
            using var request = JsonDocument.Parse(message);
            var data = request.RootElement;
            if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("type", out var type) ||
                type.ValueKind != JsonValueKind.String)
                return;

            switch (type.GetString())
            {
                case "read-draft":
                    Read(web);
                    break;
                case "save-draft" when data.TryGetProperty("text", out var text) &&
                    text.ValueKind == JsonValueKind.String && data.TryGetProperty("revision", out var revision) &&
                    revision.ValueKind == JsonValueKind.Number && revision.TryGetInt32(out int version):
                    Save(web, text.GetString()!, version);
                    break;
            }
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or COMException)
        {
            Trace.WriteLine(error);
        }
    }

    private void Read(CoreWebView2 web)
    {
        string? text;
        try { text = File.Exists(path) ? File.ReadAllText(path) : ""; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Trace.WriteLine(error);
            text = null;
        }
        Reply(web, new { type = "draft-loaded", text });
    }

    private void Save(CoreWebView2 web, string text, int revision)
    {
        bool saved = text.Length <= MaxDraftLength;
        if (saved)
        {
            try { AtomicFile.WriteText(path, text); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Trace.WriteLine(error);
                saved = false;
            }
        }
        Reply(web, new { type = "draft-saved", revision, saved });
    }

    private static void Reply(CoreWebView2 web, object message)
    {
        if (IsDraft(web.Source))
            web.PostWebMessageAsJson(JsonSerializer.Serialize(message));
    }

    private static bool IsDraft(string source) => Uri.TryCreate(source, UriKind.Absolute, out var address) &&
        address.GetLeftPart(UriPartial.Path) == PadWorkspace.DraftPage.AbsoluteUri && address.Query.Length == 0;
}
