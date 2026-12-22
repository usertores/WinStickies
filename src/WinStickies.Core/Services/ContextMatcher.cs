using System.Text.RegularExpressions;
using WinStickies.Core.Models;

namespace WinStickies.Core.Services;

public sealed record ContextMatchResult(StickyNote Note, NoteContextLink MatchedLink, int Score);

public sealed partial class ContextMatcher
{
    public IReadOnlyList<ContextMatchResult> MatchNotes(IEnumerable<StickyNote> notes, ActiveContext activeContext)
    {
        if (activeContext.IsEmpty)
        {
            return [];
        }

        var results = new List<ContextMatchResult>();

        foreach (var note in notes)
        {
            if (note.IsArchived || note.ContextLinks.Count == 0)
            {
                continue;
            }

            ContextMatchResult? bestForNote = null;
            foreach (var link in note.ContextLinks)
            {
                var score = ScoreLink(link, activeContext);
                if (score > 0 && (bestForNote is null || score > bestForNote.Score))
                {
                    bestForNote = new ContextMatchResult(note, link, score);
                }
            }

            if (bestForNote is not null)
            {
                results.Add(bestForNote);
            }
        }

        return results
            .OrderByDescending(r => r.Score)
            .ThenByDescending(r => r.Note.UpdatedAtUtc)
            .ToList();
    }

    public static string CleanBrowserWindowTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return string.Empty;
        }

        var normalized = title
            .Replace("\u200B", string.Empty, StringComparison.Ordinal)
            .Replace("\uFEFF", string.Empty, StringComparison.Ordinal)
            .Trim();

        if (normalized.Length == 0)
        {
            return string.Empty;
        }

        var cleaned = BrowserThenProfileOrMemorySuffixRegex().Replace(normalized, string.Empty).Trim();
        cleaned = ProfileOrMemoryThenBrowserSuffixRegex().Replace(cleaned, string.Empty).Trim();
        return cleaned;
    }

    public static NoteContextLink BuildSourceLink(string noteId, ActiveContext context)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(noteId);
        ArgumentNullException.ThrowIfNull(context);

        if (!string.IsNullOrWhiteSpace(context.Url))
        {
            var trimmedUrl = context.Url.Trim();
            if (Uri.TryCreate(trimmedUrl, UriKind.Absolute, out var uri) &&
                (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)))
            {
                var cleanedTitle = !string.IsNullOrWhiteSpace(context.WindowTitle)
                    ? CleanBrowserWindowTitle(context.WindowTitle)
                    : string.Empty;

                var label = !string.IsNullOrWhiteSpace(cleanedTitle)
                    ? cleanedTitle
                    : (!string.IsNullOrWhiteSpace(context.Domain) ? context.Domain.Trim() : trimmedUrl);

                return new NoteContextLink
                {
                    NoteId = noteId,
                    LinkType = ContextLinkType.Url,
                    MatchValue = trimmedUrl,
                    DisplayLabel = label,
                    IconBase64 = context.IconBase64
                };
            }
        }

        if (!string.IsNullOrWhiteSpace(context.FilePath))
        {
            var trimmedPath = context.FilePath.Trim();
            var label = !string.IsNullOrWhiteSpace(context.WindowTitle)
                ? context.WindowTitle.Trim()
                : Path.GetFileName(trimmedPath);

            return new NoteContextLink
            {
                NoteId = noteId,
                LinkType = ContextLinkType.FilePath,
                MatchValue = trimmedPath,
                DisplayLabel = label,
                IconBase64 = context.IconBase64
            };
        }

        var processName = context.ProcessName?.Trim() ?? string.Empty;
        var appLabel = !string.IsNullOrWhiteSpace(context.WindowTitle)
            ? context.WindowTitle.Trim()
            : processName;

        return new NoteContextLink
        {
            NoteId = noteId,
            LinkType = ContextLinkType.App,
            MatchValue = processName,
            DisplayLabel = appLabel,
            IconBase64 = context.IconBase64
        };
    }

    public static int ScoreLink(NoteContextLink link, ActiveContext context)
    {
        if (string.IsNullOrWhiteSpace(link.MatchValue))
        {
            return 0;
        }

        var target = link.MatchValue.Trim();

        return link.LinkType switch
        {
            ContextLinkType.Url => ScoreUrlLink(link, context, target),

            ContextLinkType.FilePath =>
                ScoreFilePath(context.FilePath, target),

            ContextLinkType.Domain =>
                !string.IsNullOrWhiteSpace(context.Domain) &&
                (string.Equals(context.Domain, target, StringComparison.OrdinalIgnoreCase) ||
                 context.Domain.EndsWith("." + target, StringComparison.OrdinalIgnoreCase))
                    ? 70
                    : 0,

            ContextLinkType.WindowTitle => ScoreWindowTitleLink(link, context, target),

            ContextLinkType.App => ScoreAppLink(link, context, target),

            _ => 0
        };
    }

    public static string? ExtractDomain(string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            return null;
        }

        var candidate = rawUrl.Trim();
        if (!candidate.Contains("://", StringComparison.Ordinal))
        {
            candidate = "https://" + candidate;
        }

        if (Uri.TryCreate(candidate, UriKind.Absolute, out var uri) && !string.IsNullOrWhiteSpace(uri.Host))
        {
            var host = uri.Host.ToLowerInvariant();
            return host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host;
        }

        return null;
    }

    private static int ScoreUrlLink(NoteContextLink link, ActiveContext context, string target)
    {
        if (!string.IsNullOrWhiteSpace(context.Url))
        {
            var normalizedCtx = NormalizeUrl(context.Url);
            var normalizedTarget = NormalizeUrl(target);

            if (normalizedTarget.Length > 0 &&
                normalizedCtx.StartsWith(normalizedTarget, StringComparison.OrdinalIgnoreCase) &&
                (normalizedCtx.Length == normalizedTarget.Length ||
                 normalizedCtx[normalizedTarget.Length] is '/' or '?' or '#'))
            {
                return 100;
            }
        }

        if (string.IsNullOrWhiteSpace(context.Url) &&
            MatchesCleanedDisplayLabel(link.DisplayLabel, context.WindowTitle))
        {
            return 55;
        }

        return 0;
    }

    private static int ScoreWindowTitleLink(NoteContextLink link, ActiveContext context, string target)
    {
        if (string.IsNullOrWhiteSpace(context.WindowTitle))
        {
            return 0;
        }

        if (context.WindowTitle.Contains(target, StringComparison.OrdinalIgnoreCase))
        {
            return 50;
        }

        var cleanedTitle = CleanBrowserWindowTitle(context.WindowTitle);
        if (cleanedTitle.Contains(target, StringComparison.OrdinalIgnoreCase) ||
            MatchesCleanedDisplayLabel(link.DisplayLabel, context.WindowTitle))
        {
            return 50;
        }

        return 0;
    }

    private static int ScoreAppLink(NoteContextLink link, ActiveContext context, string target)
    {
        var matchesProcess = !string.IsNullOrWhiteSpace(context.ProcessName) &&
                             string.Equals(NormalizeProcess(context.ProcessName), NormalizeProcess(target), StringComparison.OrdinalIgnoreCase);

        if (matchesProcess)
        {
            return MatchesCleanedDisplayLabel(link.DisplayLabel, context.WindowTitle) ? 45 : 30;
        }

        return 0;
    }

    private static bool MatchesCleanedDisplayLabel(string? displayLabel, string? windowTitle)
    {
        if (string.IsNullOrWhiteSpace(displayLabel) || string.IsNullOrWhiteSpace(windowTitle))
        {
            return false;
        }

        var cleanedLabel = CleanBrowserWindowTitle(displayLabel);
        var cleanedTitle = CleanBrowserWindowTitle(windowTitle);

        return cleanedLabel.Length > 0 &&
               string.Equals(cleanedLabel, cleanedTitle, StringComparison.OrdinalIgnoreCase);
    }

    private static int ScoreFilePath(string? activeFilePath, string target)
    {
        if (string.IsNullOrWhiteSpace(activeFilePath))
        {
            return 0;
        }

        var active = activeFilePath.Trim();
        if (string.Equals(active, target, StringComparison.OrdinalIgnoreCase))
        {
            return 95;
        }

        // Fallback por nombre de archivo cuando al menos uno no incluye ruta completa
        // (p. ej. "C:\...\Informe.docx" vinculado vs "Informe.docx" extraído del título de Word).
        if (HasDirectorySeparator(active) && HasDirectorySeparator(target))
        {
            return 0;
        }

        var activeFileName = Path.GetFileName(active);
        var targetFileName = Path.GetFileName(target);
        if (string.IsNullOrWhiteSpace(activeFileName) ||
            string.IsNullOrWhiteSpace(targetFileName) ||
            string.IsNullOrWhiteSpace(Path.GetExtension(activeFileName)) ||
            string.IsNullOrWhiteSpace(Path.GetExtension(targetFileName)))
        {
            return 0;
        }

        return string.Equals(activeFileName, targetFileName, StringComparison.OrdinalIgnoreCase)
            ? 85
            : 0;
    }

    private static bool HasDirectorySeparator(string path) =>
        path.Contains('\\', StringComparison.Ordinal) || path.Contains('/', StringComparison.Ordinal);

    private static string NormalizeUrl(string url) => url.Trim().TrimEnd('/');

    private static string NormalizeProcess(string processName)
    {
        var p = processName.Trim();
        return p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? p[..^4] : p;
    }

    [GeneratedRegex(
        @"\s*-\s*[^-]*\b(?:Chrome|Edge|Brave|Firefox|Opera|Vivaldi|Arc|Chromium)\b[^-]*(?:\s*-\s*[^-]*(?:Memory\s+usage|Uso\s+de\s+memoria|\bPerfil\b|\bProfile\b|\b\d+(?:[.,]\d+)?\s*(?:MB|GB|KB)\b)[^-]*)+$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase)]
    private static partial Regex BrowserThenProfileOrMemorySuffixRegex();

    [GeneratedRegex(
        @"\s*-\s*[^-]*(?:Memory\s+usage|Uso\s+de\s+memoria|\bPerfil\s+\d+\b|\bProfile\s+\d+\b|\b\d+(?:[.,]\d+)?\s*(?:MB|GB|KB)\b)[^-]*\s*-\s*[^-]*\b(?:Chrome|Edge|Brave|Firefox|Opera|Vivaldi|Arc|Chromium)\b[^-]*$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase)]
    private static partial Regex ProfileOrMemoryThenBrowserSuffixRegex();
}
