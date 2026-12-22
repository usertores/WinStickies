using System.Collections.Concurrent;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WinStickies.Core.Models;
using WinStickies.Interop.Context;

namespace WinStickies.App.Services;

public static class SourceIconHelper
{
    private const int MaxCacheEntries = 128;
    private static readonly ConcurrentDictionary<string, ImageSource?> Cache = new(StringComparer.Ordinal);

    public static ImageSource? DecodeIcon(string? iconBase64)
    {
        if (string.IsNullOrWhiteSpace(iconBase64))
        {
            return null;
        }

        if (Cache.TryGetValue(iconBase64, out var cached))
        {
            return cached;
        }

        ImageSource? image = null;
        try
        {
            var bytes = Convert.FromBase64String(iconBase64);
            using var stream = new MemoryStream(bytes);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            image = bitmap;
        }
        catch
        {
            image = null;
        }

        if (Cache.Count >= MaxCacheEntries)
        {
            Cache.Clear();
        }

        Cache[iconBase64] = image;
        return image;
    }

    public static bool IsWebUrl(NoteContextLink? link)
    {
        if (link is null || link.LinkType != ContextLinkType.Url || string.IsNullOrWhiteSpace(link.MatchValue))
        {
            return false;
        }

        return Uri.TryCreate(link.MatchValue, UriKind.Absolute, out var uri) &&
               (uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
                uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase));
    }

    public static bool TryActivateSource(NoteContextLink? link)
    {
        if (link is null)
        {
            return false;
        }

        return SourceActivator.TryOpenOrFocusSource(link.LinkType, link.MatchValue, link.DisplayLabel);
    }

    public static string GetSourceDisplayText(NoteContextLink? link)
    {
        if (link is null)
        {
            return string.Empty;
        }

        return !string.IsNullOrWhiteSpace(link.DisplayLabel)
            ? link.DisplayLabel.Trim()
            : link.MatchValue.Trim();
    }
}
