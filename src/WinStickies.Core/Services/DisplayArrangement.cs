using System.Globalization;
using WinStickies.Core.Models;

namespace WinStickies.Core.Services;

/// <summary>
/// Identifies a set of connected displays with a text key, and decides where a note goes when that set changes.
/// </summary>
public static class DisplayArrangement
{
    private const int TitleBarMiddle = 16;

    /// <summary>The key does not depend on the order in which Windows lists the displays.</summary>
    public static string Describe(IEnumerable<DisplayArea> displays) =>
        string.Join('|', displays
            .Select(d => string.Create(
                CultureInfo.InvariantCulture,
                $"{d.Model.Replace(',', '_').Replace('|', '_')},{d.Left},{d.Top},{d.Right},{d.Bottom},{d.Dpi}"))
            .Order(StringComparer.Ordinal));

    public static IReadOnlyList<DisplayArea> Parse(string arrangement)
    {
        var displays = new List<DisplayArea>();
        foreach (var part in arrangement.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = part.Split(',');
            if (fields.Length == 6 &&
                TryParse(fields[1], out var left) &&
                TryParse(fields[2], out var top) &&
                TryParse(fields[3], out var right) &&
                TryParse(fields[4], out var bottom) &&
                TryParse(fields[5], out var dpi))
            {
                displays.Add(new DisplayArea(fields[0], left, top, right, bottom, dpi));
            }
        }

        return displays;
    }

    /// <summary>
    /// Picks the placement for the current displays, or <c>null</c> when none applies and the note should stay
    /// where Windows put it. A note goes back to the place it had with these same displays, unless it was last
    /// left on a display that is still there: moving it on the main screen must survive unplugging another one.
    /// </summary>
    public static NotePlacement? Resolve(IReadOnlyList<NotePlacement> newestFirst, string current)
    {
        if (newestFirst.Count == 0 || string.IsNullOrEmpty(current))
        {
            return null;
        }

        var latest = newestFirst[0];
        if (string.Equals(latest.Arrangement, current, StringComparison.Ordinal))
        {
            return latest;
        }

        var saved = newestFirst.FirstOrDefault(p => string.Equals(p.Arrangement, current, StringComparison.Ordinal));
        var currentDisplays = Parse(current);
        var latestDisplay = FindDisplay(latest, Parse(latest.Arrangement));
        if (latestDisplay is not null &&
            currentDisplays.Contains(latestDisplay) &&
            (saved is null || latestDisplay.Equals(FindDisplay(saved, currentDisplays))))
        {
            return latest;
        }

        return saved;
    }

    /// <summary>The display that holds the middle of the note's title bar, or the nearest one.</summary>
    private static DisplayArea? FindDisplay(NotePlacement placement, IReadOnlyList<DisplayArea> displays)
    {
        return displays.MinBy(display =>
        {
            var scale = display.Dpi / 96.0;
            var x = placement.X + placement.Width * scale / 2;
            var y = placement.Y + TitleBarMiddle * scale;
            var dx = Math.Max(0, Math.Max(display.Left - x, x - (display.Right - 1)));
            var dy = Math.Max(0, Math.Max(display.Top - y, y - (display.Bottom - 1)));
            return dx * dx + dy * dy;
        });
    }

    private static bool TryParse(string text, out int value) =>
        int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
}
