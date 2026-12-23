using System.Globalization;
using System.Windows;
using System.Windows.Media;
using WinStickies.Core.Models;
using WinStickies.Core.Services;

namespace WinStickies.App.Services;

/// <summary>
/// Presentation model for a sticky note card inside HubWindow, carrying
/// resolved theme brushes, cleaned Markdown preview, timestamp, and Source metadata.
/// </summary>
public sealed class NoteCardItem
{
    public StickyNote Note { get; }
    public NoteThemeColors Theme { get; }
    public string Title { get; }
    public string PreviewText { get; }
    public string UpdatedLabel { get; }

    public NoteContextLink? PrimarySource { get; }
    public ImageSource? SourceIcon { get; }
    public string SourceDisplayText { get; }
    public bool HasSource { get; }
    public bool HasSourceIcon { get; }
    public bool IsSourceWebUrl { get; }

    public bool IsOpenInWindow { get; }
    public bool IsEditing { get; }
    public bool IsPinned => Note.AlwaysOnTop;
    public bool IsArchived => Note.IsArchived;
    public double CardOpacity => Note.IsArchived ? 0.72 : 1.0;
    public string ArchiveActionHeader => Note.IsArchived ? "Restore note" : "Archive note";

    public Visibility SourceVisibility => HasSource ? Visibility.Visible : Visibility.Collapsed;
    public Visibility SourceIconVisibility => HasSource && HasSourceIcon ? Visibility.Visible : Visibility.Collapsed;
    public Visibility OpenBadgeVisibility => IsOpenInWindow ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ArchivedBadgeVisibility => IsArchived ? Visibility.Visible : Visibility.Collapsed;
    public string? SourceTooltip =>
        !HasSource || PrimarySource is null
            ? null
            : IsSourceWebUrl
                ? $"{SourceDisplayText}\n{PrimarySource.MatchValue}"
                : SourceDisplayText;

    public NoteCardItem(StickyNote note, NoteContextLink? matchedSource = null, bool isOpenInWindow = false, bool isEditing = false)
    {
        Note = note;
        Theme = NoteThemePalette.Get(note.ColorTheme);
        var cleanedTitle = MarkdownPreviewHelper.StripMarkdownLine(note.Title);
        Title = string.IsNullOrWhiteSpace(cleanedTitle) ? MarkdownPreviewHelper.DefaultTitle : cleanedTitle;
        PreviewText = MarkdownPreviewHelper.ExtractPreview(note.ContentMarkdown, Title, maxLength: 140);
        UpdatedLabel = FormatTimestamp(note.UpdatedAtUtc.ToLocalTime());
        IsOpenInWindow = isOpenInWindow;
        IsEditing = isEditing;

        PrimarySource = matchedSource ?? note.ContextLinks.FirstOrDefault();
        SourceDisplayText = SourceIconHelper.GetSourceDisplayText(PrimarySource);
        HasSource = PrimarySource is not null && !string.IsNullOrWhiteSpace(SourceDisplayText);
        SourceIcon = HasSource ? SourceIconHelper.DecodeIcon(PrimarySource!.IconBase64) : null;
        HasSourceIcon = SourceIcon is not null;
        IsSourceWebUrl = HasSource && SourceIconHelper.IsWebUrl(PrimarySource);
    }

    private static string FormatTimestamp(DateTime localTime)
    {
        var now = DateTime.Now;
        var diff = now - localTime;
        if (diff.TotalMinutes < 1 && diff.TotalSeconds >= -60)
        {
            return "Just now";
        }
        if (localTime.Date == now.Date)
        {
            return localTime.ToString("HH:mm", CultureInfo.CurrentCulture);
        }
        if (localTime.Date == now.Date.AddDays(-1))
        {
            return "Yesterday";
        }
        return localTime.ToString("d", CultureInfo.CurrentCulture);
    }
}
