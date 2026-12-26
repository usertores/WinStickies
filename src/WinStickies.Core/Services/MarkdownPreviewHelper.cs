using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace WinStickies.Core.Services;

/// <summary>
/// Produces clean, readable plain-text titles and snippets from Markdown/HTML note bodies
/// produced by TipTap + tiptap-markdown.
/// </summary>
public static partial class MarkdownPreviewHelper
{
    public const string DefaultTitle = "New note";
    private const string LegacySpanishDefaultTitle = "Nueva nota";

    public static string StripMarkdownLine(string? line) =>
        StripMarkdownLineCore(line, imagePlaceholder: null, preserveTaskMarker: false);

    public static string StripMarkdown(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return string.Empty;
        }

        var rawLines = markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var cleaned = new List<string>(rawLines.Length);

        foreach (var raw in rawLines)
        {
            var line = StripMarkdownLine(raw);
            if (!string.IsNullOrWhiteSpace(line))
            {
                cleaned.Add(line);
            }
        }

        return string.Join("\n", cleaned);
    }

    public static string DeriveTitle(string? markdown, int maxLength = 52)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return DefaultTitle;
        }

        var rawLines = markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        foreach (var raw in rawLines)
        {
            var cleaned = StripMarkdownLine(raw);
            if (!string.IsNullOrWhiteSpace(cleaned))
            {
                return TruncateWithEllipsis(cleaned, maxLength);
            }
        }

        return DefaultTitle;
    }

    public static bool IsAutoDerivedTitle(string? title, string? markdown)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return true;
        }

        var trimmed = title.Trim();
        if (string.Equals(trimmed, DefaultTitle, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, LegacySpanishDefaultTitle, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(trimmed, DeriveTitle(markdown), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // Legacy StickyNoteWindow derivation (42-char TrimStart with two historical char sets)
        if (MatchesLegacyStickyNoteTitle(trimmed, markdown))
        {
            return true;
        }

        // Legacy HubWindow derivation (60-char regex)
        var legacyHub = DeriveLegacyHubTitle(markdown);
        if (string.Equals(trimmed, legacyHub, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    public static string ExtractPreview(string? markdown, string? title = null, int maxLength = 120)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return "Empty note";
        }

        var rawLines = markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var cleanedLines = new List<string>(3);
        var checkedFirstLine = false;
        var rawTitle = title?.Trim() ?? string.Empty;
        var cleanedTitle = string.IsNullOrEmpty(rawTitle) ? string.Empty : StripMarkdownLine(rawTitle);

        foreach (var raw in rawLines)
        {
            var previewLine = StripMarkdownLineCore(raw, imagePlaceholder: "[Image]", preserveTaskMarker: true);
            if (string.IsNullOrWhiteSpace(previewLine))
            {
                continue;
            }

            if (!checkedFirstLine)
            {
                checkedFirstLine = true;
                var plainLine = StripMarkdownLine(raw);
                if (!string.IsNullOrEmpty(plainLine) &&
                    (MatchesTitleLine(plainLine, rawTitle) ||
                     (!string.Equals(cleanedTitle, rawTitle, StringComparison.Ordinal) &&
                      MatchesTitleLine(plainLine, cleanedTitle))))
                {
                    continue;
                }
            }

            // Avoid double separator artifacts ("· •" / "· ·") when joining preview lines with " · "
            previewLine = previewLine.TrimStart('•', '·', ' ');
            if (previewLine.Length == 0)
            {
                continue;
            }

            cleanedLines.Add(previewLine);
            if (cleanedLines.Count >= 3)
            {
                break;
            }
        }

        if (cleanedLines.Count == 0)
        {
            return "No additional content";
        }

        var joined = string.Join(" · ", cleanedLines);
        return TruncateWithEllipsis(joined, maxLength);
    }

    private static string StripMarkdownLineCore(string? line, string? imagePlaceholder, bool preserveTaskMarker)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return string.Empty;
        }

        var s = line.Trim();

        // Skip standalone delimiter lines of code blocks (e.g. ``` or ```csharp) and LaTeX blocks ($$)
        if (CodeFenceLineRegex().IsMatch(s) || s == "$$")
        {
            return string.Empty;
        }

        // Protect backslash-escaped markdown punctuation so formatting/HTML/list rules ignore them
        s = ProtectEscapes(s, out var escapeState);

        // 1. HTML <img> tags and Markdown images ![alt](url)
        if (imagePlaceholder is not null)
        {
            s = HtmlImgTagRegex().Replace(s, imagePlaceholder);
            s = ImageRegex().Replace(s, imagePlaceholder);
        }
        else
        {
            s = ImageRegex().Replace(s, "$1");
        }

        // 2. HTML <br> tags -> space, then strip all remaining HTML tags
        s = HtmlBrTagRegex().Replace(s, " ");
        s = HtmlTagRegex().Replace(s, string.Empty);

        s = s.Trim();
        if (s.Length == 0)
        {
            return string.Empty;
        }

        // 3. Strip leading block markers (blockquotes, headings, checklists, bullet/ordered lists)
        string? taskPrefix = null;
        while (true)
        {
            var before = s;

            var taskMatch = TaskPrefixRegex().Match(s);
            if (taskMatch.Success)
            {
                var isChecked = taskMatch.Groups[1].Value is "x" or "X";
                taskPrefix ??= isChecked ? "☑ " : "☐ ";
                s = s[taskMatch.Length..].TrimStart();
            }
            else if (LeadingBlockMarkersRegex().IsMatch(s))
            {
                s = LeadingBlockMarkersRegex().Replace(s, string.Empty).TrimStart();
            }

            if (string.Equals(s, before, StringComparison.Ordinal))
            {
                break;
            }
        }

        if (s.Length == 0)
        {
            return string.Empty;
        }

        // 4. Markdown links [label](url) -> label
        s = LinkRegex().Replace(s, "$1");

        // 5. Strip inline code, bold, strikethrough, italic (preserving intraword underscores like snake_case)
        s = DoubleCodeSpanRegex().Replace(s, "$1");
        s = SingleCodeSpanRegex().Replace(s, "$1");

        for (var pass = 0; pass < 2; pass++)
        {
            var before = s;
            s = BoldAsteriskRegex().Replace(s, "$1");
            s = BoldUnderscoreRegex().Replace(s, "$1");
            s = StrikeRegex().Replace(s, "$1");
            s = ItalicAsteriskRegex().Replace(s, "$1");
            s = ItalicUnderscoreRegex().Replace(s, "$1");
            if (string.Equals(s, before, StringComparison.Ordinal))
            {
                break;
            }
        }

        // 6. Clean up stray unmatched **, ~~, ` markers safely
        s = StrayMarkersRegex().Replace(s, string.Empty);

        // 7. Decode HTML entities (&amp;, &lt;, &gt;, &quot;, &#39;, &nbsp;, etc.) after Markdown/HTML stripping
        //    so literal entities like &lt;u&gt; or &gt; are never mistaken for tags or blockquotes
        if (s.Contains('&', StringComparison.Ordinal))
        {
            s = WebUtility.HtmlDecode(s);
        }

        // 8. Restore unescaped markdown punctuation
        if (escapeState is not null)
        {
            s = RestoreEscapes(s, escapeState.Value);
        }

        // 9. Normalize NBSP, collapse whitespace, and trim
        s = s.Replace('\u00A0', ' ');
        s = MultiSpaceRegex().Replace(s, " ").Trim();
        if (s.Length == 0)
        {
            return string.Empty;
        }

        return preserveTaskMarker && taskPrefix is not null ? taskPrefix + s : s;
    }

    private static bool MatchesTitleLine(string plainLine, string normalizedTitle)
    {
        if (string.IsNullOrEmpty(normalizedTitle))
        {
            return false;
        }

        if (string.Equals(plainLine, normalizedTitle, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        string? prefix = null;
        if (normalizedTitle.EndsWith('…'))
        {
            prefix = normalizedTitle[..^1].TrimEnd();
        }
        else if (normalizedTitle.EndsWith("...", StringComparison.Ordinal))
        {
            prefix = normalizedTitle[..^3].TrimEnd();
        }

        return !string.IsNullOrEmpty(prefix) &&
               plainLine.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    private static bool MatchesLegacyStickyNoteTitle(string trimmedTitle, string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return false;
        }

        char[][] legacyTrimSets =
        [
            ['#', '-', '*', '>', ' '],
            ['#', '*', '-', '>', ' ', '`', '~']
        ];

        var lines = markdown.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        foreach (var trimChars in legacyTrimSets)
        {
            var firstLine = lines
                .Select(l => l.Trim().TrimStart(trimChars))
                .FirstOrDefault(l => !string.IsNullOrWhiteSpace(l));

            if (string.IsNullOrWhiteSpace(firstLine))
            {
                continue;
            }

            var candidateExact = firstLine.Length > 42 ? firstLine[..42] + "…" : firstLine;
            if (string.Equals(trimmedTitle, candidateExact, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (firstLine.Length > 42)
            {
                var candidateTrimmed = firstLine[..42].TrimEnd() + "…";
                if (string.Equals(trimmedTitle, candidateTrimmed, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static string DeriveLegacyHubTitle(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return DefaultTitle;
        }

        foreach (var raw in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            var cleaned = LegacyHubLeadingRegex().Replace(raw.Trim(), string.Empty);
            cleaned = LegacyHubInlineRegex().Replace(cleaned, string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(cleaned))
            {
                return cleaned.Length > 60 ? cleaned[..60].TrimEnd() + "…" : cleaned;
            }
        }

        return DefaultTitle;
    }

    private static string TruncateWithEllipsis(string text, int maxLength)
    {
        if (maxLength <= 0)
        {
            return string.Empty;
        }

        if (text.Length <= maxLength)
        {
            return text;
        }

        if (maxLength == 1)
        {
            return "…";
        }

        return text[..(maxLength - 1)].TrimEnd() + "…";
    }

    private readonly record struct EscapeState(char Open, char Close, List<char> Chars);

    private static string ProtectEscapes(string input, out EscapeState? state)
    {
        state = null;
        if (!input.Contains('\\', StringComparison.Ordinal))
        {
            return input;
        }

        var open = '\uE000';
        var close = '\uE001';
        while (input.Contains(open) || input.Contains(close))
        {
            open = (char)(open + 2);
            close = (char)(close + 2);
        }

        var chars = new List<char>();
        var sb = new StringBuilder(input.Length);

        for (var i = 0; i < input.Length; i++)
        {
            if (input[i] == '\\' && i + 1 < input.Length && IsMarkdownEscapable(input[i + 1]))
            {
                var idx = chars.Count;
                chars.Add(input[i + 1]);
                sb.Append(open).Append(idx).Append(close);
                i++;
            }
            else
            {
                sb.Append(input[i]);
            }
        }

        if (chars.Count == 0)
        {
            return input;
        }

        state = new EscapeState(open, close, chars);
        return sb.ToString();
    }

    private static string RestoreEscapes(string input, EscapeState state)
    {
        if (!input.Contains(state.Open))
        {
            return input;
        }

        var sb = new StringBuilder(input.Length);
        for (var i = 0; i < input.Length; i++)
        {
            if (input[i] == state.Open)
            {
                var closeIdx = input.IndexOf(state.Close, i + 1);
                if (closeIdx > i + 1 &&
                    int.TryParse(input.AsSpan(i + 1, closeIdx - i - 1), out var tokenIdx) &&
                    tokenIdx >= 0 && tokenIdx < state.Chars.Count)
                {
                    sb.Append(state.Chars[tokenIdx]);
                    i = closeIdx;
                    continue;
                }
            }

            sb.Append(input[i]);
        }

        return sb.ToString();
    }

    private static bool IsMarkdownEscapable(char c) =>
        c is '\\' or '*' or '_' or '#' or '[' or ']' or '(' or ')' or '`' or '~'
            or '>' or '<' or '+' or '-' or '.' or '!' or '{' or '}' or '|' or '&';

    [GeneratedRegex(@"^`{3,}[^`]*$", RegexOptions.Compiled)]
    private static partial Regex CodeFenceLineRegex();

    [GeneratedRegex(@"<img\b[^>]*>", RegexOptions.Compiled | RegexOptions.IgnoreCase)]
    private static partial Regex HtmlImgTagRegex();

    [GeneratedRegex(@"<br\s*/?>", RegexOptions.Compiled | RegexOptions.IgnoreCase)]
    private static partial Regex HtmlBrTagRegex();

    [GeneratedRegex(@"</?[a-zA-Z][a-zA-Z0-9-]*(?:\s+[^<>]*)?\s*/?>", RegexOptions.Compiled)]
    private static partial Regex HtmlTagRegex();

    [GeneratedRegex(@"!\[([^\]]*)\]\([^)]*\)", RegexOptions.Compiled)]
    private static partial Regex ImageRegex();

    [GeneratedRegex(@"\[([^\]]*)\]\([^)]*\)", RegexOptions.Compiled)]
    private static partial Regex LinkRegex();

    [GeneratedRegex(@"^[-*+]\s+\[([ xX])\](?:\s+|$)", RegexOptions.Compiled)]
    private static partial Regex TaskPrefixRegex();

    [GeneratedRegex(@"^(?:#{1,6}(?:\s+|$)|>\s*|[-*+]\s+|\d+\.\s+)", RegexOptions.Compiled)]
    private static partial Regex LeadingBlockMarkersRegex();

    [GeneratedRegex(@"``([^`]+)``", RegexOptions.Compiled)]
    private static partial Regex DoubleCodeSpanRegex();

    [GeneratedRegex(@"`([^`]+)`", RegexOptions.Compiled)]
    private static partial Regex SingleCodeSpanRegex();

    [GeneratedRegex(@"\*\*(?=\S)(.+?)(?<=\S)\*\*", RegexOptions.Compiled)]
    private static partial Regex BoldAsteriskRegex();

    [GeneratedRegex(@"(?<!\w)__(?=\S)(.+?)(?<=\S)__(?!\w)", RegexOptions.Compiled)]
    private static partial Regex BoldUnderscoreRegex();

    [GeneratedRegex(@"~~(?=\S)(.+?)(?<=\S)~~", RegexOptions.Compiled)]
    private static partial Regex StrikeRegex();

    [GeneratedRegex(@"\*(?=\S)(.+?)(?<=\S)\*", RegexOptions.Compiled)]
    private static partial Regex ItalicAsteriskRegex();

    [GeneratedRegex(@"(?<!\w)_(?=\S)(.+?)(?<=\S)_(?!\w)", RegexOptions.Compiled)]
    private static partial Regex ItalicUnderscoreRegex();

    [GeneratedRegex(@"(?:\*{2,}|~{2,}|`+)", RegexOptions.Compiled)]
    private static partial Regex StrayMarkersRegex();

    [GeneratedRegex(@"\s{2,}", RegexOptions.Compiled)]
    private static partial Regex MultiSpaceRegex();

    [GeneratedRegex(@"^(?:#{1,6}\s+|>\s*|[-*+]\s+\[[ xX]\]\s*|[-*+]\s+|\d+\.\s+)", RegexOptions.Compiled)]
    private static partial Regex LegacyHubLeadingRegex();

    [GeneratedRegex(@"[*_~`]+", RegexOptions.Compiled)]
    private static partial Regex LegacyHubInlineRegex();
}
