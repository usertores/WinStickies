using System.Globalization;
using System.Windows;
using WinStickies.Core.Models;
using WinStickies.Core.Services;

namespace WinStickies.App.Services;

/// <summary>
/// Presentation model for a sticky note card inside HubWindow, carrying
/// resolved theme brushes, cleaned Markdown preview, timestamp, and badges.
/// </summary>
public sealed class NoteCardItem
{
    public StickyNote Note { get; }
    public NoteThemeColors Theme { get; }
    public string Title => Note.Title;
    public string PreviewText { get; }
    public string UpdatedLabel { get; }
    public string? ContextBadgeText { get; }
    public Visibility OpenBadgeVisibility => Note.IsOpen ? Visibility.Visible : Visibility.Collapsed;
    public Visibility PinnedBadgeVisibility => Note.AlwaysOnTop ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ArchivedBadgeVisibility => Note.IsArchived ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ContextBadgeVisibility =>
        string.IsNullOrWhiteSpace(ContextBadgeText) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility FooterVisibility =>
        Note.IsOpen || Note.AlwaysOnTop || Note.IsArchived || !string.IsNullOrWhiteSpace(ContextBadgeText)
            ? Visibility.Visible
            : Visibility.Collapsed;
    public double CardOpacity => Note.IsArchived ? 0.72 : 1.0;
    public string ArchiveActionHeader => Note.IsArchived ? "Restaurar nota" : "Archivar nota";

    public NoteCardItem(StickyNote note, string? matchedLinkLabel = null)
    {
        Note = note;
        Theme = NoteThemePalette.Get(note.ColorTheme);
        PreviewText = MarkdownPreviewHelper.ExtractPreview(note.ContentMarkdown, note.Title, maxLength: 115);
        UpdatedLabel = FormatTimestamp(note.UpdatedAtUtc.ToLocalTime());

        if (!string.IsNullOrWhiteSpace(matchedLinkLabel))
        {
            ContextBadgeText = matchedLinkLabel;
        }
        else if (note.ContextLinks.Count > 0)
        {
            var first = note.ContextLinks[0];
            var label = string.IsNullOrWhiteSpace(first.DisplayLabel) ? first.MatchValue : first.DisplayLabel;
            ContextBadgeText = note.ContextLinks.Count > 1
                ? $"{label} +{note.ContextLinks.Count - 1}"
                : label;
        }
    }

    private static string FormatTimestamp(DateTime localTime)
    {
        var now = DateTime.Now;
        var diff = now - localTime;
        if (diff.TotalMinutes < 1)
        {
            return "Ahora";
        }
        if (localTime.Date == now.Date)
        {
            return localTime.ToString("HH:mm", CultureInfo.CurrentCulture);
        }
        if (localTime.Date == now.Date.AddDays(-1))
        {
            return "Ayer";
        }
        return localTime.ToString("d MMM", CultureInfo.CurrentCulture);
    }
}
