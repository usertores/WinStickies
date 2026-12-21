using WinStickies.Core.Models;

namespace WinStickies.Core.Services;

public sealed record ContextMatchResult(StickyNote Note, NoteContextLink MatchedLink, int Score);

public sealed class ContextMatcher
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

    public static int ScoreLink(NoteContextLink link, ActiveContext context)
    {
        if (string.IsNullOrWhiteSpace(link.MatchValue))
        {
            return 0;
        }

        var target = link.MatchValue.Trim();

        return link.LinkType switch
        {
            ContextLinkType.Url =>
                !string.IsNullOrWhiteSpace(context.Url) &&
                NormalizeUrl(context.Url).StartsWith(NormalizeUrl(target), StringComparison.OrdinalIgnoreCase)
                    ? 100
                    : 0,

            ContextLinkType.FilePath =>
                !string.IsNullOrWhiteSpace(context.FilePath) &&
                string.Equals(context.FilePath.Trim(), target, StringComparison.OrdinalIgnoreCase)
                    ? 95
                    : 0,

            ContextLinkType.Domain =>
                !string.IsNullOrWhiteSpace(context.Domain) &&
                (string.Equals(context.Domain, target, StringComparison.OrdinalIgnoreCase) ||
                 context.Domain.EndsWith("." + target, StringComparison.OrdinalIgnoreCase))
                    ? 70
                    : 0,

            ContextLinkType.WindowTitle =>
                !string.IsNullOrWhiteSpace(context.WindowTitle) &&
                context.WindowTitle.Contains(target, StringComparison.OrdinalIgnoreCase)
                    ? 50
                    : 0,

            ContextLinkType.App =>
                !string.IsNullOrWhiteSpace(context.ProcessName) &&
                string.Equals(NormalizeProcess(context.ProcessName), NormalizeProcess(target), StringComparison.OrdinalIgnoreCase)
                    ? 30
                    : 0,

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

    private static string NormalizeUrl(string url) => url.Trim().TrimEnd('/');

    private static string NormalizeProcess(string processName)
    {
        var p = processName.Trim();
        return p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? p[..^4] : p;
    }
}
