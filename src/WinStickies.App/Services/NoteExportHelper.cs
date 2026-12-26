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
            return "note";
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
            return "note";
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
            Title = "Export note",
            Filter = "Markdown (*.md)|*.md|Plain text (*.txt)|*.txt",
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
            if (!asPlainText)
            {
                content = ExportAttachmentsAndRewriteMarkdown(content, dialog.FileName);
            }

            File.WriteAllText(dialog.FileName, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            var message = $"Could not export note:\n{ex.Message}";
            Views.FluentConfirmDialog.Show(
                owner,
                "Export note",
                message,
                confirmText: "OK",
                cancelText: string.Empty,
                isDanger: false,
                isDark: WinStickies.Interop.Windowing.DwmHelper.IsWindowsDarkTheme());

            return false;
        }
    }

    private static string ExportAttachmentsAndRewriteMarkdown(
        string markdown,
        string exportFilePath,
        string? attachmentsDirectory = null)
    {
        if (string.IsNullOrWhiteSpace(markdown) ||
            !markdown.Contains(SharedWebViewEnvironment.AttachmentsHostName, StringComparison.OrdinalIgnoreCase))
        {
            return markdown;
        }

        var sourceRoot = !string.IsNullOrWhiteSpace(attachmentsDirectory)
            ? attachmentsDirectory
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "WinStickies",
                "attachments");

        if (!Directory.Exists(sourceRoot))
        {
            return markdown;
        }

        var sourceRootFull = Path.GetFullPath(sourceRoot);
        var sourceRootWithSep = sourceRootFull.EndsWith(Path.DirectorySeparatorChar)
            ? sourceRootFull
            : sourceRootFull + Path.DirectorySeparatorChar;

        var exportDir = Path.GetDirectoryName(exportFilePath);
        if (string.IsNullOrWhiteSpace(exportDir))
        {
            return markdown;
        }

        var exportBaseName = Path.GetFileNameWithoutExtension(exportFilePath);
        if (string.IsNullOrWhiteSpace(exportBaseName))
        {
            exportBaseName = "note";
        }

        var folderName = $"{exportBaseName}_attachments";
        var destFolder = Path.Combine(exportDir, folderName);
        var encodedFolderName = Uri.EscapeDataString(folderName);
        var copiedBySource = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var usedDestNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        return LocalAttachmentUrlRegex().Replace(markdown, match =>
        {
            var rawRel = match.Groups[1].Value;
            string unescapedRel;
            try
            {
                unescapedRel = Uri.UnescapeDataString(rawRel).Replace('/', Path.DirectorySeparatorChar);
            }
            catch (UriFormatException)
            {
                return match.Value;
            }

            if (string.IsNullOrWhiteSpace(unescapedRel) || Path.IsPathRooted(unescapedRel))
            {
                return match.Value;
            }

            string sourceFullPath;
            try
            {
                sourceFullPath = Path.GetFullPath(Path.Combine(sourceRootFull, unescapedRel));
            }
            catch (ArgumentException)
            {
                return match.Value;
            }

            if (!sourceFullPath.StartsWith(sourceRootWithSep, StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(sourceFullPath))
            {
                return match.Value;
            }

            if (!copiedBySource.TryGetValue(sourceFullPath, out var destFileName))
            {
                var candidateName = Path.GetFileName(sourceFullPath);
                if (string.IsNullOrWhiteSpace(candidateName))
                {
                    return match.Value;
                }

                destFileName = candidateName;
                if (!usedDestNames.Add(destFileName))
                {
                    var stem = Path.GetFileNameWithoutExtension(candidateName);
                    var ext = Path.GetExtension(candidateName);
                    var index = 2;
                    do
                    {
                        destFileName = $"{stem}_{index}{ext}";
                        index++;
                    }
                    while (!usedDestNames.Add(destFileName));
                }

                Directory.CreateDirectory(destFolder);
                var destFilePath = Path.Combine(destFolder, destFileName);
                File.Copy(sourceFullPath, destFilePath, overwrite: true);
                copiedBySource[sourceFullPath] = destFileName;
            }

            return $"{encodedFolderName}/{Uri.EscapeDataString(destFileName)}";
        });
    }

    private static string ConvertMarkdownToPlainText(string markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return string.Empty;
        }

        var lines = markdown.Split('\n');
        var output = new List<string>(lines.Length);
        var inVerbatimBlock = false;
        var consecutiveBlankLines = 0;

        foreach (var rawLine in lines)
        {
            var trimmed = rawLine.Trim();
            if (trimmed.StartsWith("```", StringComparison.Ordinal) ||
                trimmed.StartsWith("~~~", StringComparison.Ordinal) ||
                trimmed == "$$")
            {
                inVerbatimBlock = !inVerbatimBlock;
                continue;
            }

            var line = inVerbatimBlock ? rawLine : CleanMarkdownLinePreservingStructure(rawLine);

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
            return alt.Length > 0 ? $"[Image: {alt}]" : "[Image]";
        });

        // Markdown images ![alt](url)
        s = MarkdownImageRegex().Replace(s, m =>
        {
            var alt = m.Groups[1].Value.Trim();
            return alt.Length > 0 ? $"[Image: {alt}]" : "[Image]";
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

    [GeneratedRegex(@"https://attachments\.local/([^\s)""'<>]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex LocalAttachmentUrlRegex();

    [GeneratedRegex(@"\s{2,}", RegexOptions.Compiled)]
    private static partial Regex MultiWhitespaceRegex();

    [GeneratedRegex(@"-{2,}", RegexOptions.Compiled)]
    private static partial Regex MultiDashRegex();
}
