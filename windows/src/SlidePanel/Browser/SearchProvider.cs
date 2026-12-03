using System;
using System.Linq;

namespace SlidePanel.Browser;

internal sealed record SearchProvider(string Id, string Name, string QueryPrefix)
{
    public static readonly SearchProvider Default = new("bing", "必应", "https://www.bing.com/search?q=");
    public static readonly SearchProvider[] Choices =
    [
        new("baidu", "百度", "https://www.baidu.com/s?wd="),
        new("google", "谷歌", "https://www.google.com/search?q="),
        Default
    ];

    public static SearchProvider FromId(string? id) =>
        Choices.FirstOrDefault(provider => provider.Id == id) ?? Default;

    public Uri Search(string text) => new(QueryPrefix + Uri.EscapeDataString(text));
}
