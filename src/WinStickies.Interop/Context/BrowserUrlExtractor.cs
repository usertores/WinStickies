using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Automation;

namespace WinStickies.Interop.Context;

public static partial class BrowserUrlExtractor
{
    private static readonly HashSet<string> SupportedBrowsers = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome",
        "msedge",
        "brave",
        "firefox",
        "opera",
        "vivaldi",
        "arc"
    };

    private static readonly HashSet<string> ChromiumBrowsers = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome",
        "msedge",
        "brave",
        "opera",
        "vivaldi",
        "arc"
    };

    public static bool IsBrowserProcess(string processName) =>
        SupportedBrowsers.Contains(processName);

    /// <summary>
    /// Best-effort read of the active browser URL via Windows UI Automation.
    /// For Chromium browsers, first applies Microsoft OneNote's locale-independent UIA strategy
    /// (Document with FrameworkId == "Chrome" + ValuePattern, and Edge TopContainerView),
    /// then falls back to localized address-bar Edit inspection.
    /// Never descends into web page DOM trees.
    /// </summary>
    public static string? TryExtractUrl(IntPtr hwnd, string processName)
    {
        if (hwnd == IntPtr.Zero || !IsBrowserProcess(processName))
        {
            return null;
        }

        try
        {
            var root = AutomationElement.FromHandle(hwnd);
            if (root is null)
            {
                return null;
            }

            if (ChromiumBrowsers.Contains(processName))
            {
                var chromiumUrl = TryExtractChromiumUrl(root, processName);
                if (!string.IsNullOrWhiteSpace(chromiumUrl))
                {
                    return chromiumUrl;
                }
            }

            return TryExtractAddressBarEditUrl(root);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[BrowserUrlExtractor] {ex.Message}");
        }

        return null;
    }

    /// <summary>
    /// Locale-independent Chromium UIA URL extraction inspired by OneNote Sticky Notes:
    /// inspects Document nodes with FrameworkId == "Chrome" via ValuePattern (without descending into DOM),
    /// and for Microsoft Edge also inspects Pane(ClassName == "TopContainerView") for an address Edit.
    /// </summary>
    private static string? TryExtractChromiumUrl(AutomationElement root, string processName)
    {
        var walker = TreeWalker.ControlViewWalker;
        var stack = new Stack<(AutomationElement Element, int Depth)>();
        stack.Push((root, 0));

        var isEdge = string.Equals(processName, "msedge", StringComparison.OrdinalIgnoreCase);
        AutomationElement? edgeTopContainer = null;

        var visited = 0;
        const int maxNodes = 220;
        const int maxDepth = 10;

        while (stack.Count > 0 && visited < maxNodes)
        {
            var (node, depth) = stack.Pop();
            visited++;

            ControlType controlType;
            try
            {
                controlType = node.Current.ControlType;
            }
            catch
            {
                continue;
            }

            if (controlType == ControlType.Document)
            {
                // Read ValuePattern directly on the Document element without walking into DOM children.
                try
                {
                    var frameworkId = node.Current.FrameworkId ?? string.Empty;
                    if (string.Equals(frameworkId, "Chrome", StringComparison.OrdinalIgnoreCase) &&
                        node.TryGetCurrentPattern(ValuePattern.Pattern, out var patternObj) &&
                        patternObj is ValuePattern valuePattern)
                    {
                        var normalized = TryNormalizeHttpUrl(valuePattern.Current.Value);
                        if (normalized is not null)
                        {
                            return normalized;
                        }
                    }
                }
                catch
                {
                    // Skip inaccessible Document node
                }

                continue;
            }

            if (isEdge && edgeTopContainer is null && controlType == ControlType.Pane)
            {
                try
                {
                    if (string.Equals(node.Current.ClassName, "TopContainerView", StringComparison.Ordinal))
                    {
                        edgeTopContainer = node;
                    }
                }
                catch
                {
                }
            }

            if (depth >= maxDepth)
            {
                continue;
            }

            PushChildren(walker, node, depth, stack);
        }

        if (edgeTopContainer is not null)
        {
            return TryExtractUrlFromEdgeTopContainer(edgeTopContainer);
        }

        return null;
    }

    private static string? TryExtractUrlFromEdgeTopContainer(AutomationElement topContainer)
    {
        var walker = TreeWalker.ControlViewWalker;
        var stack = new Stack<(AutomationElement Element, int Depth)>();
        stack.Push((topContainer, 0));

        var visited = 0;
        const int maxNodes = 80;
        const int maxDepth = 8;

        while (stack.Count > 0 && visited < maxNodes)
        {
            var (node, depth) = stack.Pop();
            visited++;

            ControlType controlType;
            try
            {
                controlType = node.Current.ControlType;
            }
            catch
            {
                continue;
            }

            if (controlType == ControlType.Document)
            {
                continue;
            }

            if (controlType == ControlType.Edit)
            {
                try
                {
                    if (node.TryGetCurrentPattern(ValuePattern.Pattern, out var patternObj) &&
                        patternObj is ValuePattern valuePattern)
                    {
                        var normalized = TryNormalizeAddressBarValue(valuePattern.Current.Value);
                        if (normalized is not null)
                        {
                            return normalized;
                        }
                    }
                }
                catch
                {
                }
            }

            if (depth >= maxDepth)
            {
                continue;
            }

            PushChildren(walker, node, depth, stack);
        }

        return null;
    }

    private static string? TryExtractAddressBarEditUrl(AutomationElement root)
    {
        var walker = TreeWalker.ControlViewWalker;
        var stack = new Stack<(AutomationElement Element, int Depth)>();
        stack.Push((root, 0));

        var visited = 0;
        const int maxNodes = 280;
        const int maxDepth = 10;

        while (stack.Count > 0 && visited < maxNodes)
        {
            var (node, depth) = stack.Pop();
            visited++;

            ControlType controlType;
            try
            {
                controlType = node.Current.ControlType;
            }
            catch
            {
                continue;
            }

            // Never walk into web page DOM trees — address bars always live in browser chrome.
            if (controlType == ControlType.Document)
            {
                continue;
            }

            if (controlType == ControlType.Edit)
            {
                string name;
                string automationId;
                try
                {
                    name = node.Current.Name ?? string.Empty;
                    automationId = node.Current.AutomationId ?? string.Empty;
                }
                catch
                {
                    continue;
                }

                var looksLikeAddressBar =
                    name.Contains("address", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("dirección", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("barra de direcciones", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("search or enter", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("buscar o escribir", StringComparison.OrdinalIgnoreCase) ||
                    automationId.Contains("urlbar", StringComparison.OrdinalIgnoreCase) ||
                    automationId.Contains("view_1012", StringComparison.OrdinalIgnoreCase);

                if (looksLikeAddressBar &&
                    node.TryGetCurrentPattern(ValuePattern.Pattern, out var patternObj) &&
                    patternObj is ValuePattern valuePattern)
                {
                    var normalized = TryNormalizeAddressBarValue(valuePattern.Current.Value);
                    if (normalized is not null)
                    {
                        return normalized;
                    }
                }
            }

            if (depth >= maxDepth)
            {
                continue;
            }

            PushChildren(walker, node, depth, stack);
        }

        return null;
    }

    private static void PushChildren(
        TreeWalker walker,
        AutomationElement node,
        int depth,
        Stack<(AutomationElement Element, int Depth)> stack)
    {
        try
        {
            var child = walker.GetFirstChild(node);
            var children = new List<AutomationElement>();
            while (child is not null && children.Count < 48)
            {
                children.Add(child);
                child = walker.GetNextSibling(child);
            }

            for (var i = children.Count - 1; i >= 0; i--)
            {
                stack.Push((children[i], depth + 1));
            }
        }
        catch
        {
            // Skip inaccessible UIA subtrees safely
        }
    }

    private static string? TryNormalizeHttpUrl(string? rawValue)
    {
        if (string.IsNullOrWhiteSpace(rawValue))
        {
            return null;
        }

        var trimmed = rawValue.Trim();
        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) &&
            (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)))
        {
            return trimmed;
        }

        return null;
    }

    private static string? TryNormalizeAddressBarValue(string? rawValue)
    {
        var raw = rawValue?.Trim();
        if (string.IsNullOrWhiteSpace(raw) ||
            raw.Contains(' ', StringComparison.Ordinal) ||
            raw.StartsWith("about:", StringComparison.OrdinalIgnoreCase) ||
            raw.StartsWith("chrome://", StringComparison.OrdinalIgnoreCase) ||
            raw.StartsWith("edge://", StringComparison.OrdinalIgnoreCase) ||
            raw.StartsWith("brave://", StringComparison.OrdinalIgnoreCase) ||
            raw.StartsWith("opera://", StringComparison.OrdinalIgnoreCase) ||
            raw.StartsWith("vivaldi://", StringComparison.OrdinalIgnoreCase) ||
            raw.StartsWith("arc://", StringComparison.OrdinalIgnoreCase) ||
            raw.StartsWith("devtools://", StringComparison.OrdinalIgnoreCase) ||
            raw.StartsWith("file://", StringComparison.OrdinalIgnoreCase) ||
            !raw.Contains('.', StringComparison.Ordinal))
        {
            return null;
        }

        var candidate = raw.Contains("://", StringComparison.Ordinal) ? raw : "https://" + raw;
        return TryNormalizeHttpUrl(candidate);
    }

    private static readonly string[] TitleSeparators = [" - ", " — ", " – ", " | "];

    private static readonly string[] KnownAppSuffixes =
    [
        "Visual Studio Code",
        "Microsoft Visual Studio",
        "Visual Studio",
        "Cursor",
        "Notepad++",
        "Bloc de notas",
        "Notepad",
        "Microsoft Word",
        "Word",
        "Microsoft Excel",
        "Excel",
        "Microsoft PowerPoint",
        "PowerPoint",
        "Adobe Acrobat Reader",
        "Adobe Acrobat Pro",
        "Adobe Acrobat",
        "SumatraPDF",
        "Foxit PDF Reader",
        "Foxit Reader",
        "Google Chrome",
        "Microsoft Edge",
        "Mozilla Firefox",
        "Brave"
    ];

    private static readonly string[] OfficeSuffixes =
    [
        " - Microsoft Word",
        " - Word",
        " - Microsoft Excel",
        " - Excel",
        " - Microsoft PowerPoint",
        " - PowerPoint"
    ];

    private static readonly string[] OfficeStatusSuffixes =
    [
        " - Guardado",
        " - Saved",
        " - Solo lectura",
        " - Read-Only",
        " [Solo lectura]",
        " [Read-Only]",
        " [Modo de compatibilidad]",
        " [Compatibility Mode]",
        " (Solo lectura)",
        " (Read-Only)"
    ];

    private static readonly string[] IdeSuffixes =
    [
        " - Visual Studio Code",
        " - Cursor",
        " - Microsoft Visual Studio",
        " - Visual Studio"
    ];

    private static readonly string[] NotepadSuffixes =
    [
        " - Bloc de notas",
        " - Notepad++",
        " - Notepad"
    ];

    private static readonly string[] PdfViewerSuffixes =
    [
        " - Adobe Acrobat Reader",
        " - Adobe Acrobat Pro",
        " - Adobe Acrobat",
        " - SumatraPDF",
        " - Foxit PDF Reader",
        " - Foxit Reader"
    ];

    private static readonly HashSet<string> OfficeProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "winword",
        "excel",
        "powerpnt"
    };

    private static readonly HashSet<string> IdeProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "code",
        "code - insiders",
        "cursor",
        "devenv"
    };

    private static readonly HashSet<string> NotepadProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "notepad",
        "notepad++"
    };

    private static readonly HashSet<string> PdfViewerProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "acrobat",
        "acrord32",
        "sumatrapdf",
        "foxitpdfreader",
        "foxitreader"
    };

    private static readonly HashSet<string> IgnoredDocumentTitles = new(StringComparer.OrdinalIgnoreCase)
    {
        "word",
        "excel",
        "powerpoint",
        "inicio",
        "home",
        "start",
        "welcome",
        "get started",
        "settings",
        "extensions",
        "keyboard shortcuts",
        "sin título",
        "untitled",
        "bloc de notas",
        "notepad",
        "notepad++",
        "adobe acrobat reader",
        "adobe acrobat",
        "sumatrapdf"
    };

    /// <summary>
    /// Extracts a probable file path or document filename from common window titles
    /// (Windows paths, VS Code / Cursor / Visual Studio, Word / Excel / PowerPoint,
    /// Notepad / Notepad++, PDF readers, and titles with recognizable file extensions).
    /// </summary>
    public static string? TryExtractFileHint(string windowTitle, string? processName = null)
    {
        if (string.IsNullOrWhiteSpace(windowTitle))
        {
            return null;
        }

        // Remove zero-width characters (e.g. Microsoft\u200B Edge) before parsing
        var title = windowTitle.Replace("\u200B", string.Empty, StringComparison.Ordinal)
                               .Replace("\uFEFF", string.Empty, StringComparison.Ordinal)
                               .Trim();
        if (title.Length == 0)
        {
            return null;
        }

        var normalizedProcess = NormalizeProcessName(processName);

        // 1. Absolute Windows path (e.g. "C:\ruta\file.txt - Notepad++")
        var pathMatch = WindowsPathRegex().Match(title);
        if (pathMatch.Success)
        {
            var cleanedPath = CleanMatchedWindowsPath(pathMatch.Value);
            if (!string.IsNullOrWhiteSpace(cleanedPath))
            {
                return cleanedPath;
            }
        }

        // 2. Office documents (Word / Excel / PowerPoint), with or without visible extension
        var officeDoc = TryExtractOfficeDocument(title, normalizedProcess);
        if (!string.IsNullOrWhiteSpace(officeDoc))
        {
            return officeDoc;
        }

        // 3. IDEs (VS Code / Cursor / Visual Studio)
        var ideDoc = TryExtractIdeDocument(title, normalizedProcess);
        if (!string.IsNullOrWhiteSpace(ideDoc))
        {
            return ideDoc;
        }

        // 4. Notepad / Notepad++
        var notepadDoc = TryExtractNotepadDocument(title, normalizedProcess);
        if (!string.IsNullOrWhiteSpace(notepadDoc))
        {
            return notepadDoc;
        }

        // 5. PDF viewers (Adobe Acrobat, SumatraPDF, Foxit)
        var pdfDoc = TryExtractPdfViewerDocument(title, normalizedProcess);
        if (!string.IsNullOrWhiteSpace(pdfDoc))
        {
            return pdfDoc;
        }

        // 6. Generic fallback: any segment containing a recognizable filename with common extension
        return TryExtractRecognizableFileName(title);
    }

    private static string NormalizeProcessName(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName))
        {
            return string.Empty;
        }

        var p = processName.Trim();
        return p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? p[..^4] : p;
    }

    private static string CleanMatchedWindowsPath(string rawMatch)
    {
        var candidate = rawMatch.Trim().Trim('"', '\'', '[', ']', '(', ')');

        while (true)
        {
            var sepIdx = FindLastTitleSeparator(candidate, out var sepLen);
            if (sepIdx <= 2)
            {
                break;
            }

            var left = candidate[..sepIdx].TrimEnd();
            var right = candidate[(sepIdx + sepLen)..].Trim();

            if (right.Contains('\\'))
            {
                break;
            }

            if (HasRecognizableExtension(left) || LooksLikeAppSuffix(right))
            {
                candidate = left.TrimEnd('"', '\'', ']', ')');
                continue;
            }

            break;
        }

        return candidate.Trim();
    }

    private static int FindLastTitleSeparator(string value, out int separatorLength)
    {
        var bestIdx = -1;
        separatorLength = 0;

        foreach (var sep in TitleSeparators)
        {
            var idx = value.LastIndexOf(sep, StringComparison.Ordinal);
            if (idx > bestIdx)
            {
                bestIdx = idx;
                separatorLength = sep.Length;
            }
        }

        return bestIdx;
    }

    private static bool LooksLikeAppSuffix(string segment)
    {
        foreach (var app in KnownAppSuffixes)
        {
            if (segment.StartsWith(app, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return segment.StartsWith("[Administrator", StringComparison.OrdinalIgnoreCase) ||
               segment.StartsWith("[Administrador", StringComparison.OrdinalIgnoreCase) ||
               segment.StartsWith("(Read-Only", StringComparison.OrdinalIgnoreCase) ||
               segment.StartsWith("(Solo lectura", StringComparison.OrdinalIgnoreCase);
    }

    private static string? TryExtractOfficeDocument(string title, string processName)
    {
        string? doc = null;

        foreach (var suffix in OfficeSuffixes)
        {
            if (title.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                doc = title[..^suffix.Length].Trim();
                break;
            }
        }

        if (doc is null && OfficeProcesses.Contains(processName))
        {
            var segments = title.Split(TitleSeparators, StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length >= 2)
            {
                doc = segments[0].Trim();
            }
        }

        if (string.IsNullOrWhiteSpace(doc))
        {
            return null;
        }

        doc = StripDirtyMarkers(doc);
        foreach (var statusSuffix in OfficeStatusSuffixes)
        {
            if (doc.EndsWith(statusSuffix, StringComparison.OrdinalIgnoreCase))
            {
                doc = doc[..^statusSuffix.Length].Trim();
            }
        }

        return IsValidDocumentCandidate(doc) ? doc : null;
    }

    private static string? TryExtractIdeDocument(string title, string processName)
    {
        var matchesIde = IdeProcesses.Contains(processName);
        if (!matchesIde)
        {
            foreach (var suffix in IdeSuffixes)
            {
                if (title.Contains(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    matchesIde = true;
                    break;
                }
            }
        }

        if (!matchesIde)
        {
            return null;
        }

        var segments = title.Split(TitleSeparators, StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 2)
        {
            return null;
        }

        var candidate = StripDirtyMarkers(segments[0]);
        candidate = StripTrailingParentheticalTag(candidate);

        if (!IsValidDocumentCandidate(candidate))
        {
            return null;
        }

        // In IDEs, avoid returning bare workspace/folder names when no file tab is active
        if (HasAnyFileExtension(candidate))
        {
            return candidate;
        }

        return null;
    }

    private static string? TryExtractNotepadDocument(string title, string processName)
    {
        string? doc = null;

        foreach (var suffix in NotepadSuffixes)
        {
            if (title.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                doc = title[..^suffix.Length].Trim();
                break;
            }
        }

        if (doc is null && NotepadProcesses.Contains(processName))
        {
            var segments = title.Split(TitleSeparators, StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length >= 2)
            {
                doc = segments[0].Trim();
            }
        }

        if (string.IsNullOrWhiteSpace(doc))
        {
            return null;
        }

        doc = StripDirtyMarkers(doc);
        doc = StripTrailingParentheticalTag(doc);

        if (doc.StartsWith("new ", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(doc[4..], out _))
        {
            return null;
        }

        return IsValidDocumentCandidate(doc) ? doc : null;
    }

    private static string? TryExtractPdfViewerDocument(string title, string processName)
    {
        string? doc = null;

        foreach (var suffix in PdfViewerSuffixes)
        {
            var idx = title.LastIndexOf(suffix, StringComparison.OrdinalIgnoreCase);
            if (idx > 0)
            {
                doc = title[..idx].Trim();
                break;
            }
        }

        if (doc is null && PdfViewerProcesses.Contains(processName))
        {
            var segments = title.Split(TitleSeparators, StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length >= 2)
            {
                doc = segments[0].Trim();
            }
        }

        if (string.IsNullOrWhiteSpace(doc))
        {
            return null;
        }

        doc = StripDirtyMarkers(doc);
        doc = StripTrailingParentheticalTag(doc);

        return IsValidDocumentCandidate(doc) ? doc : null;
    }

    private static string? TryExtractRecognizableFileName(string title)
    {
        var segments = title.Split(TitleSeparators, StringSplitOptions.RemoveEmptyEntries);
        foreach (var rawSegment in segments)
        {
            var cleaned = StripDirtyMarkers(rawSegment);
            var match = CommonFileNameRegex().Match(cleaned);
            if (match.Success)
            {
                var fileName = match.Groups[1].Value.Trim().Trim('"', '\'', '(', '[', '{');
                if (IsValidDocumentCandidate(fileName))
                {
                    return fileName;
                }
            }
        }

        return null;
    }

    private static string StripDirtyMarkers(string value)
    {
        var s = value.Trim();
        while (s.Length > 0 && s[0] is '●' or '•' or '○' or '*' or '·')
        {
            s = s[1..].TrimStart();
        }

        return s.Trim();
    }

    private static string StripTrailingParentheticalTag(string value)
    {
        var s = value.Trim();
        if (s.EndsWith(" (Working Tree)", StringComparison.OrdinalIgnoreCase))
        {
            return s[..^" (Working Tree)".Length].Trim();
        }

        if (s.EndsWith(" (Read-Only)", StringComparison.OrdinalIgnoreCase))
        {
            return s[..^" (Read-Only)".Length].Trim();
        }

        if (s.EndsWith(" (Solo lectura)", StringComparison.OrdinalIgnoreCase))
        {
            return s[..^" (Solo lectura)".Length].Trim();
        }

        if (s.EndsWith(" [Read-Only]", StringComparison.OrdinalIgnoreCase))
        {
            return s[..^" [Read-Only]".Length].Trim();
        }

        if (s.EndsWith(" [Solo lectura]", StringComparison.OrdinalIgnoreCase))
        {
            return s[..^" [Solo lectura]".Length].Trim();
        }

        return s;
    }

    private static bool IsValidDocumentCandidate(string value) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Length <= 260 &&
        !IgnoredDocumentTitles.Contains(value);

    private static bool HasRecognizableExtension(string value) =>
        CommonExtensionEndRegex().IsMatch(value);

    private static bool HasAnyFileExtension(string value) =>
        AnyFileExtensionEndRegex().IsMatch(value);

    [GeneratedRegex(@"[A-Za-z]:\\[^<>:""/|?*\r\n]+", RegexOptions.Compiled)]
    private static partial Regex WindowsPathRegex();

    [GeneratedRegex(@"([^<>:""/\\|?*\r\n]+?\.(?:pdf|docx|doc|xlsx|xls|pptx|ppt|txt|md|cs|ts|tsx|js|jsx|json|xaml|xml|py|sql|csv|png|jpg|jpeg|gif|webp|svg|html|css|yml|yaml|ps1|sln|csproj|log|rtf))(?=$|[\s\)\]\},;])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CommonFileNameRegex();

    [GeneratedRegex(@"\.(?:pdf|docx|doc|xlsx|xls|pptx|ppt|txt|md|cs|ts|tsx|js|jsx|json|xaml|xml|py|sql|csv|png|jpg|jpeg|gif|webp|svg|html|css|yml|yaml|ps1|sln|csproj|log|rtf)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CommonExtensionEndRegex();

    [GeneratedRegex(@"^[^<>:""/\\|?*\r\n]+\.[A-Za-z0-9]{1,8}$", RegexOptions.CultureInvariant)]
    private static partial Regex AnyFileExtensionEndRegex();
}
