using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using WinStickies.Core.Models;

namespace WinStickies.App.Services;

public static partial class NoteExportHelper
{
    private const int MaxFileNameLength = 80;

    private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    public static string BuildExportContent(StickyNote note, bool asPlainText)
    {
        ArgumentNullException.ThrowIfNull(note);

        var raw = (note.ContentMarkdown ?? string.Empty)
            .Replace("\r\n", "\n")
            .Replace('\r', '\n');

        if (!asPlainText)
        {
            return raw.Replace("\n", Environment.NewLine);
        }

        return ConvertMarkdownToPlainText(raw);
    }

    public static string SanitizeFileName(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return "nota";
        }

        var invalidChars = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder(title.Length);

        foreach (var ch in title.Trim())
        {
            if (char.IsControl(ch) || Array.IndexOf(invalidChars, ch) >= 0)
            {
                builder.Append('-');
            }
            else
            {
                builder.Append(ch);
            }
        }

        var sanitized = MultiWhitespaceRegex().Replace(builder.ToString(), " ");
        sanitized = MultiDashRegex().Replace(sanitized, "-");
        sanitized = sanitized.Trim(' ', '.', '-');

        if (sanitized.Length > MaxFileNameLength)
        {
            sanitized = sanitized[..MaxFileNameLength].TrimEnd(' ', '.', '-');
        }

        if (sanitized.Length == 0)
        {
            return "nota";
        }

        if (ReservedDeviceNames.Contains(sanitized))
        {
            sanitized = "_" + sanitized;
        }

        return sanitized;
    }

    public static bool ExportWithDialog(StickyNote note, Window? owner = null)
    {
        ArgumentNullException.ThrowIfNull(note);

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Exportar nota",
            Filter = "Markdown (*.md)|*.md|Texto plano (*.txt)|*.txt",
            DefaultExt = ".md",
            AddExtension = true,
            OverwritePrompt = true,
            FileName = SanitizeFileName(note.Title)
        };

        var result = owner is not null ? dialog.ShowDialog(owner) : dialog.ShowDialog();
        if (result != true || string.IsNullOrWhiteSpace(dialog.FileName))
        {
            return false;
        }

        var asPlainText = dialog.FilterIndex == 2 ||
            string.Equals(Path.GetExtension(dialog.FileName), ".txt", StringComparison.OrdinalIgnoreCase);

        var content = BuildExportContent(note, asPlainText);

        try
        {
            File.WriteAllText(dialog.FileName, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            var message = $"No se pudo exportar la nota:\n{ex.Message}";
            if (owner is not null)
            {
                System.Windows.MessageBox.Show(owner, message, "Exportar nota", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            else
            {
                System.Windows.MessageBox.Show(message, "Exportar nota", MessageBoxButton.OK, MessageBoxImage.Error);
            }

            return false;
        }
    }

    private static string ConvertMarkdownToPlainText(string markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return string.Empty;
        }

        var lines = markdown.Split('\n');
        var output = new List<string>(lines.Length);
        var inCodeFence = false;
        var consecutiveBlankLines = 0;

        foreach (var rawLine in lines)
        {
            var trimmed = rawLine.Trim();
            if (trimmed.StartsWith("```", StringComparison.Ordinal) ||
                trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                inCodeFence = !inCodeFence;
                continue;
            }

            var line = inCodeFence ? rawLine : CleanMarkdownLinePreservingStructure(rawLine);

            if (string.IsNullOrWhiteSpace(line))
            {
                consecutiveBlankLines++;
                if (consecutiveBlankLines <= 1 && output.Count > 0)
                {
                    output.Add(string.Empty);
                }
                continue;
            }

            consecutiveBlankLines = 0;
            output.Add(line);
        }

        while (output.Count > 0 && output[^1].Length == 0)
        {
            output.RemoveAt(output.Count - 1);
        }

        return string.Join(Environment.NewLine, output);
    }

    private static string CleanMarkdownLinePreservingStructure(string line)
    {
        var leadingWhitespaceLen = 0;
        while (leadingWhitespaceLen < line.Length && char.IsWhiteSpace(line[leadingWhitespaceLen]))
        {
            leadingWhitespaceLen++;
        }

        var indent = line[..leadingWhitespaceLen];
        var s = line[leadingWhitespaceLen..].TrimEnd();
        if (s.Length == 0)
        {
            return string.Empty;
        }

        // HTML images <img ... alt="..." ...>
        s = HtmlImageRegex().Replace(s, m =>
        {
            var altMatch = AltAttrRegex().Match(m.Value);
            var alt = altMatch.Success
                ? (altMatch.Groups[1].Success ? altMatch.Groups[1].Value : altMatch.Groups[2].Value).Trim()
                : string.Empty;
            return alt.Length > 0 ? $"[Imagen: {alt}]" : "[Imagen]";
        });

        // Markdown images ![alt](url)
        s = MarkdownImageRegex().Replace(s, m =>
        {
            var alt = m.Groups[1].Value.Trim();
            return alt.Length > 0 ? $"[Imagen: {alt}]" : "[Imagen]";
        });

        // Markdown links [text](url) -> text (url) when text differs from url
        s = MarkdownLinkRegex().Replace(s, m =>
        {
            var label = m.Groups[1].Value.Trim();
            var url = m.Groups[2].Value.Trim();
            if (label.Length == 0) return url;
            return string.Equals(label, url, StringComparison.OrdinalIgnoreCase)
                ? label
                : $"{label} ({url})";
        });

        // Checklists
        s = TaskUncheckedRegex().Replace(s, "[ ] ");
        s = TaskCheckedRegex().Replace(s, "[x] ");

        // Headings, blockquotes, unordered list bullets
        s = HeadingOrQuoteRegex().Replace(s, string.Empty);
        s = BulletMarkerRegex().Replace(s, "• ");

        // Strip inline HTML tags (like <mark>, <u>, <span>, <a>)
        s = HtmlTagRegex().Replace(s, string.Empty);

        // Strip inline markdown markers (** __ ~~ `)
        s = InlineStrongOrCodeRegex().Replace(s, string.Empty);
        // Strip emphasis delimiters around words without harming snake_case
        s = EmphasisRegex().Replace(s, "$2");

        return (indent + s).TrimEnd();
    }

    [GeneratedRegex(@"<img\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex HtmlImageRegex();

    [GeneratedRegex(@"\balt\s*=\s*(?:""([^""]*)""|'([^']*)')", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex AltAttrRegex();

    [GeneratedRegex(@"!\[([^\]]*)\]\([^)]+\)", RegexOptions.Compiled)]
    private static partial Regex MarkdownImageRegex();

    [GeneratedRegex(@"\[([^\]]*)\]\(([^)]+)\)", RegexOptions.Compiled)]
    private static partial Regex MarkdownLinkRegex();

    [GeneratedRegex(@"^[-*+]\s+\[\s\]\s*", RegexOptions.Compiled)]
    private static partial Regex TaskUncheckedRegex();

    [GeneratedRegex(@"^[-*+]\s+\[[xX]\]\s*", RegexOptions.Compiled)]
    private static partial Regex TaskCheckedRegex();

    [GeneratedRegex(@"^(?:#{1,6}\s+|>\s*)", RegexOptions.Compiled)]
    private static partial Regex HeadingOrQuoteRegex();

    [GeneratedRegex(@"^[-*+]\s+", RegexOptions.Compiled)]
    private static partial Regex BulletMarkerRegex();

    [GeneratedRegex(@"</?[a-zA-Z][^>]*>", RegexOptions.Compiled)]
    private static partial Regex HtmlTagRegex();

    [GeneratedRegex(@"(\*\*|__|~~|`)", RegexOptions.Compiled)]
    private static partial Regex InlineStrongOrCodeRegex();

    [GeneratedRegex(@"(?<!\w)(\*|_)(.+?)\1(?!\w)", RegexOptions.Compiled)]
    private static partial Regex EmphasisRegex();

    [GeneratedRegex(@"\s{2,}", RegexOptions.Compiled)]
    private static partial Regex MultiWhitespaceRegex();

    [GeneratedRegex(@"-{2,}", RegexOptions.Compiled)]
    private static partial Regex MultiDashRegex();
}
