using System.Text.RegularExpressions;

namespace WinStickies.Core.Services;

/// <summary>
/// Produces clean, readable plain-text snippets from Markdown note bodies
/// for display inside HubWindow note cards.
/// </summary>
public static partial class MarkdownPreviewHelper
{
    public static string ExtractPreview(string? markdown, string? title = null, int maxLength = 120)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return "Nota vacía";
        }

        var rawLines = markdown.Replace("\r\n", "\n").Split('\n');
        var cleanedLines = new List<string>();
        var skippedTitleLine = false;
        var normalizedTitle = title?.Trim() ?? string.Empty;

        foreach (var raw in rawLines)
        {
            var line = CleanMarkdownLine(raw);
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            // Avoid repeating the title as the first line of the preview snippet
            if (!skippedTitleLine &&
                !string.IsNullOrEmpty(normalizedTitle) &&
                string.Equals(line, normalizedTitle, StringComparison.OrdinalIgnoreCase))
            {
                skippedTitleLine = true;
                continue;
            }

            cleanedLines.Add(line);
            if (cleanedLines.Count >= 3)
            {
                break;
            }
        }

        if (cleanedLines.Count == 0)
        {
            return "Sin contenido adicional";
        }

        var joined = string.Join(" · ", cleanedLines);
        return joined.Length <= maxLength ? joined : joined[..(maxLength - 1)].TrimEnd() + "…";
    }

    private static string CleanMarkdownLine(string line)
    {
        var s = line.Trim();
        if (s.Length == 0)
        {
            return string.Empty;
        }

        // Images ![alt](url) -> [Imagen]
        s = ImageRegex().Replace(s, "[Imagen]");
        // Links [text](url) -> text
        s = LinkRegex().Replace(s, "$1");
        // Checklists
        s = TaskPrefixRegex().Replace(s, "• ");
        // Headings, blockquotes, list markers
        s = LeadingMarkersRegex().Replace(s, string.Empty);
        // Inline formatting markers (** __ * _ ~~ `)
        s = InlineFormattingRegex().Replace(s, string.Empty);
        // Collapse extra whitespace
        s = MultiSpaceRegex().Replace(s, " ").Trim();
        return s;
    }

    [GeneratedRegex(@"!\[[^\]]*\]\([^)]+\)", RegexOptions.Compiled)]
    private static partial Regex ImageRegex();

    [GeneratedRegex(@"\[([^\]]+)\]\([^)]+\)", RegexOptions.Compiled)]
    private static partial Regex LinkRegex();

    [GeneratedRegex(@"^[-*+]\s+\[[ xX]\]\s*", RegexOptions.Compiled)]
    private static partial Regex TaskPrefixRegex();

    [GeneratedRegex(@"^(?:#{1,6}\s+|>\s*|[-*+]\s+|\d+\.\s+)", RegexOptions.Compiled)]
    private static partial Regex LeadingMarkersRegex();

    [GeneratedRegex(@"[*_~`]+", RegexOptions.Compiled)]
    private static partial Regex InlineFormattingRegex();

    [GeneratedRegex(@"\s{2,}", RegexOptions.Compiled)]
    private static partial Regex MultiSpaceRegex();
}
