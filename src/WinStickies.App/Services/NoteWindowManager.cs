using System.Diagnostics;
using System.IO;
using System.Windows;
using WinStickies.App.Views;
using WinStickies.Core.Models;
using WinStickies.Core.Persistence;
using WinStickies.Core.Services;
using WinStickies.Interop.Context;

namespace WinStickies.App.Services;

public sealed class NoteWindowManager
{
    private readonly NoteRepository _repository;
    private readonly SharedWebViewEnvironment _webViewEnv;
    private readonly AttachmentRepository? _attachmentRepository;
    private readonly string _attachmentsDirectory;
    private readonly Dictionary<string, StickyNoteWindow> _openWindows = new(StringComparer.Ordinal);
    private readonly DisplayChangeTracker _displays;
    private string? _lastActiveNoteId;

    public event EventHandler? NotesCatalogChanged;
    public event EventHandler? ShowHubRequested;
    public event EventHandler<ActiveContext>? LastExternalContextChanged;

    public SharedWebViewEnvironment WebViewEnvironment => _webViewEnv;
    public ActiveContext LastExternalContext { get; set; } = ActiveContext.Empty;
    public bool AutoCaptureSource { get; set; } = true;
    public Func<IReadOnlyList<OpenAppInfo>>? OpenAppsProvider { get; set; }
    public Func<ActiveContext>? ForegroundContextProvider { get; set; }
    public int SnapThresholdDip { get; private set; } = 12;

    public IReadOnlyList<OpenAppInfo> GetOpenApplications() =>
        OpenAppsProvider?.Invoke() ?? [];

    public void SetLastExternalContext(ActiveContext context)
    {
        LastExternalContext = context ?? ActiveContext.Empty;
        LastExternalContextChanged?.Invoke(this, LastExternalContext);
    }

    public void RefreshLastExternalContextIfEmpty()
    {
        if (!LastExternalContext.IsEmpty || ForegroundContextProvider is null)
        {
            return;
        }

        var current = ForegroundContextProvider();
        if (!current.IsEmpty)
        {
            SetLastExternalContext(current);
        }
    }

    public void RequestShowHub() => ShowHubRequested?.Invoke(this, EventArgs.Empty);

    public void UpdateSnapThreshold(int thresholdDip)
    {
        SnapThresholdDip = Math.Clamp(thresholdDip, 4, 32);
        foreach (var win in _openWindows.Values)
        {
            win.UpdateSnapThreshold(SnapThresholdDip);
        }
    }

    public void NotifyNoteActivated(string noteId) => _lastActiveNoteId = noteId;

    public NoteWindowManager(
        NoteRepository repository,
        SharedWebViewEnvironment webViewEnv,
        AttachmentRepository? attachmentRepository = null,
        string? attachmentsDirectory = null,
        DisplayChangeTracker? displays = null)
    {
        _repository = repository;
        _webViewEnv = webViewEnv;
        _attachmentRepository = attachmentRepository;
        _attachmentsDirectory = !string.IsNullOrWhiteSpace(attachmentsDirectory)
            ? attachmentsDirectory
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "WinStickies",
                "attachments");
        _displays = displays ?? new DisplayChangeTracker();
        _displays.Settled += (_, _) =>
        {
            foreach (var win in _openWindows.Values.ToList())
            {
                win.RestorePlacementAfterDisplayChange();
            }
        };
    }

    public IReadOnlyList<StickyNote> GetAllNotes(bool includeArchived = false) => _repository.GetAll(includeArchived);

    public StickyNote? GetNoteById(string noteId) => _repository.GetById(noteId);

    public bool IsNoteOpenInWindow(string noteId) => _openWindows.ContainsKey(noteId);

    public IEnumerable<Window> GetOpenNoteWindows() => _openWindows.Values;

    public void RestoreOpenNotes()
    {
        var notes = _repository.GetAll();
        var openNotes = notes.Where(n => n.IsOpen).ToList();

        if (openNotes.Count == 0 && notes.Count == 0)
        {
            var welcome = new StickyNote
            {
                Title = "Welcome to WinStickies",
                ColorTheme = "yellow",
                ContentMarkdown = """
                    # Welcome to WinStickies

                    - **Double-click** the title bar to collapse a note (Window Shade)
                    - **Drag** near screen edges, corners, or other notes for magnetic snapping
                    - Supports **Markdown**, lists, checklists (`- [ ]`), and **pasted images** (`Ctrl+V`)
                    - Use the **Hub** to edit notes inline, link context sources, and dock to the desktop
                    """,
                X = 140,
                Y = 120,
                Width = 340,
                Height = 320,
                ExpandedHeight = 320
            };
            _repository.Upsert(welcome);
            OpenOrFocusNote(welcome);
            return;
        }

        foreach (var note in openNotes)
        {
            OpenOrFocusNote(note, restoreVirtualDesktop: true);
        }
    }

    public void BringAllOpenNotesToFront()
    {
        foreach (var win in _openWindows.Values.ToList())
        {
            if (win.WindowState == WindowState.Minimized)
            {
                win.WindowState = WindowState.Normal;
            }

            win.Show();
            win.Activate();
        }
    }

    public StickyNote CreateInlineNote(string colorTheme = "yellow", bool? captureSourceOverride = null)
    {
        var offset = (_openWindows.Count % 6) * 28;
        var note = new StickyNote
        {
            Title = MarkdownPreviewHelper.DefaultTitle,
            ColorTheme = colorTheme,
            X = 140 + offset,
            Y = 120 + offset,
            Width = 310,
            Height = 320,
            ExpandedHeight = 320,
            IsOpen = false
        };

        _repository.Upsert(note);

        var shouldCapture = captureSourceOverride ?? AutoCaptureSource;
        if (shouldCapture && !LastExternalContext.IsEmpty)
        {
            var sourceLink = ContextMatcher.BuildSourceLink(note.Id, LastExternalContext);
            if (sourceLink is not null)
            {
                _repository.ReplaceContextLinks(note.Id, sourceLink);
                note.ContextLinks.Add(sourceLink);
            }
        }

        NotesCatalogChanged?.Invoke(this, EventArgs.Empty);
        return note;
    }

    public StickyNote CreateNewNote(string colorTheme = "yellow", NoteContextLink? initialLink = null) =>
        CreateNewNoteCore(colorTheme, initialLink, forceCaptureSource: false);

    public StickyNote CreateNoteLinkedToCurrentContext(string colorTheme = "yellow")
    {
        RefreshLastExternalContextIfEmpty();
        return CreateNewNoteCore(colorTheme, initialLink: null, forceCaptureSource: true);
    }

    private StickyNote CreateNewNoteCore(string colorTheme, NoteContextLink? initialLink, bool forceCaptureSource)
    {
        var offset = (_openWindows.Count % 6) * 28;
        var note = new StickyNote
        {
            Title = MarkdownPreviewHelper.DefaultTitle,
            ColorTheme = colorTheme,
            X = 140 + offset,
            Y = 120 + offset,
            Width = 310,
            Height = 320,
            ExpandedHeight = 320,
            IsOpen = true
        };

        _repository.Upsert(note);

        var effectiveLink = initialLink;
        if (effectiveLink is null && (forceCaptureSource || AutoCaptureSource) && !LastExternalContext.IsEmpty)
        {
            effectiveLink = ContextMatcher.BuildSourceLink(note.Id, LastExternalContext);
        }

        if (effectiveLink is not null)
        {
            effectiveLink.NoteId = note.Id;
            _repository.ReplaceContextLinks(note.Id, effectiveLink);
            note.ContextLinks.Add(effectiveLink);
        }

        OpenOrFocusNote(note, focusEditor: true);
        return note;
    }

    public void OpenOrFocusNote(StickyNote note, bool restoreVirtualDesktop = false, bool focusEditor = false)
    {
        if (_openWindows.TryGetValue(note.Id, out var existing))
        {
            if (existing.WindowState == WindowState.Minimized)
            {
                existing.WindowState = WindowState.Normal;
            }
            existing.Show();
            existing.Activate();
            return;
        }

        var latest = _repository.GetById(note.Id);
        if (latest is null)
        {
            return;
        }

        if (latest.IsArchived)
        {
            latest.IsArchived = false;
            latest.IsOpen = true;
            _repository.UpdateArchived(latest.Id, isArchived: false, isOpen: true);
        }
        else if (!latest.IsOpen)
        {
            latest.IsOpen = true;
            _repository.UpdateGeometryAndWindowState(latest);
        }

        var window = new StickyNoteWindow(latest, this, _webViewEnv, restoreVirtualDesktop, focusEditor);
        window.Closed += (_, _) =>
        {
            _openWindows.Remove(latest.Id);
            NotesCatalogChanged?.Invoke(this, EventArgs.Empty);
        };

        _openWindows[latest.Id] = window;
        window.Show();
        NotesCatalogChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SaveNoteContent(StickyNote note)
    {
        if (_repository.UpdateIfExists(note, touchUpdatedAt: true))
        {
            NotesCatalogChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void SaveNote(StickyNote note) => SaveNoteContent(note);

    public void SaveNoteWindowState(StickyNote note, bool notifyCatalog = false)
    {
        if (_repository.UpdateGeometryAndWindowState(note) && notifyCatalog)
        {
            NotesCatalogChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The place the note should have with the displays connected now, if there is one.</summary>
    public NotePlacement? FindPlacement(string noteId) =>
        _displays.TryGetArrangement(out var arrangement)
            ? DisplayArrangement.Resolve(_repository.GetPlacements(noteId), arrangement)
            : null;

    /// <summary>Remembers the place of a note for the connected displays, unless they are changing.</summary>
    public void SavePlacement(string noteId, int x, int y, double width, double expandedHeight)
    {
        if (_displays.TryGetArrangement(out var arrangement))
        {
            _repository.SavePlacement(noteId, new NotePlacement(arrangement, x, y, width, expandedHeight));
        }
    }

    public void SyncFromInlineEditor(StickyNote note)
    {
        // The inline editor only owns text and typography. Position, size and open/collapsed state belong
        // to the note window, and the Hub copy of them may be stale.
        if (!_repository.UpdateContentIfChanged(note))
        {
            return;
        }

        if (_openWindows.TryGetValue(note.Id, out var win))
        {
            win.SyncExternalContent(note.Title, note.ContentMarkdown);
            win.SyncExternalTypography(note.FontFamily, note.FontSize);
        }
        NotesCatalogChanged?.Invoke(this, EventArgs.Empty);
    }

    public void UpdateNoteColor(StickyNote note, string colorTheme)
    {
        note.ColorTheme = colorTheme;
        if (!_repository.UpdateColor(note.Id, colorTheme))
        {
            return;
        }

        if (_openWindows.TryGetValue(note.Id, out var win))
        {
            win.ApplyExternalColorChange(colorTheme);
        }
        NotesCatalogChanged?.Invoke(this, EventArgs.Empty);
    }

    public StickyNote DuplicateNote(StickyNote source)
    {
        var latestSource = _repository.GetById(source.Id) ?? source;
        var updatedMarkdown = latestSource.ContentMarkdown ?? string.Empty;

        var copy = new StickyNote
        {
            Title = string.IsNullOrWhiteSpace(latestSource.Title) ? "Note copy" : $"{latestSource.Title} (copy)",
            ContentMarkdown = updatedMarkdown,
            ColorTheme = latestSource.ColorTheme,
            X = latestSource.X + 26,
            Y = latestSource.Y + 26,
            Width = latestSource.Width,
            Height = latestSource.IsCollapsed ? latestSource.ExpandedHeight : latestSource.Height,
            ExpandedHeight = latestSource.ExpandedHeight,
            IsCollapsed = false,
            AlwaysOnTop = latestSource.AlwaysOnTop,
            Opacity = latestSource.Opacity,
            FontFamily = latestSource.FontFamily,
            FontSize = latestSource.FontSize,
            IsOpen = true,
            IsArchived = false
        };

        var clonedAttachments = CloneAttachmentsForCopy(latestSource.Id, copy.Id, ref updatedMarkdown);
        copy.ContentMarkdown = updatedMarkdown;

        _repository.Upsert(copy);

        if (_attachmentRepository is not null)
        {
            foreach (var cloned in clonedAttachments)
            {
                _attachmentRepository.Add(cloned);
            }
        }

        OpenOrFocusNote(copy);
        return copy;
    }

    private List<NoteAttachment> CloneAttachmentsForCopy(string sourceNoteId, string copyNoteId, ref string markdown)
    {
        var cloned = new List<NoteAttachment>();
        if (_attachmentRepository is null)
        {
            return cloned;
        }

        var sourceAttachments = _attachmentRepository.GetByNoteId(sourceNoteId);
        if (sourceAttachments.Count == 0)
        {
            return cloned;
        }

        var rootFullPath = Path.GetFullPath(_attachmentsDirectory);
        var rootWithSep = rootFullPath.EndsWith(Path.DirectorySeparatorChar)
            ? rootFullPath
            : rootFullPath + Path.DirectorySeparatorChar;

        foreach (var attachment in sourceAttachments)
        {
            if (string.IsNullOrWhiteSpace(attachment.RelativePath) || Path.IsPathRooted(attachment.RelativePath))
            {
                continue;
            }

            string sourceFullPath;
            try
            {
                sourceFullPath = Path.GetFullPath(Path.Combine(rootFullPath, attachment.RelativePath));
            }
            catch (ArgumentException)
            {
                continue;
            }

            if (!sourceFullPath.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(sourceFullPath))
            {
                continue;
            }

            var ext = Path.GetExtension(attachment.RelativePath);
            var newFileName = $"{Guid.NewGuid():N}{ext}";
            var destFullPath = Path.Combine(rootFullPath, newFileName);

            try
            {
                Directory.CreateDirectory(rootFullPath);
                File.Copy(sourceFullPath, destFullPath, overwrite: false);

                var oldRelUrl = attachment.RelativePath.Replace('\\', '/').TrimStart('/');
                var oldUrl = $"https://{SharedWebViewEnvironment.AttachmentsHostName}/{oldRelUrl}";
                var newUrl = $"https://{SharedWebViewEnvironment.AttachmentsHostName}/{newFileName}";
                markdown = markdown.Replace(oldUrl, newUrl, StringComparison.OrdinalIgnoreCase);

                cloned.Add(new NoteAttachment
                {
                    NoteId = copyNoteId,
                    RelativePath = newFileName,
                    MimeType = attachment.MimeType,
                    SizeBytes = new FileInfo(destFullPath).Length
                });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Debug.WriteLine($"[NoteWindowManager] Failed to clone attachment '{attachment.RelativePath}': {ex.Message}");
            }
        }

        return cloned;
    }

    public void ToggleCollapseActiveNote()
    {
        var active = _openWindows.Values.FirstOrDefault(w => w.IsActive);
        if (active is null &&
            !string.IsNullOrEmpty(_lastActiveNoteId) &&
            _openWindows.TryGetValue(_lastActiveNoteId, out var lastWin))
        {
            active = lastWin;
        }

        active ??= _openWindows.Values.FirstOrDefault();
        active?.ToggleCollapse();
    }

    public void SetSingleSource(StickyNote note, NoteContextLink? link)
    {
        if (link is not null)
        {
            link.NoteId = note.Id;
        }

        _repository.ReplaceContextLinks(note.Id, link);
        note.ContextLinks.Clear();
        if (link is not null)
        {
            note.ContextLinks.Add(link);
        }

        if (_openWindows.TryGetValue(note.Id, out var win))
        {
            win.SyncExternalSource(note.ContextLinks);
        }

        NotesCatalogChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ClearNoteSource(StickyNote note) => SetSingleSource(note, null);

    public NoteContextLink? LinkNoteToCurrentContext(StickyNote note)
    {
        RefreshLastExternalContextIfEmpty();
        if (LastExternalContext.IsEmpty)
        {
            return null;
        }

        var link = ContextMatcher.BuildSourceLink(note.Id, LastExternalContext);
        if (link is null)
        {
            return null;
        }

        SetSingleSource(note, link);
        return link;
    }

    public void AddContextLink(StickyNote note, NoteContextLink link) => SetSingleSource(note, link);

    public void RemoveContextLink(StickyNote note, string linkId)
    {
        _repository.RemoveContextLink(linkId);
        note.ContextLinks.RemoveAll(l => string.Equals(l.Id, linkId, StringComparison.Ordinal));
        if (_openWindows.TryGetValue(note.Id, out var win))
        {
            win.SyncExternalSource(note.ContextLinks);
        }
        NotesCatalogChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SetArchived(StickyNote note, bool isArchived)
    {
        note.IsArchived = isArchived;
        if (isArchived)
        {
            note.IsOpen = false;
            if (_openWindows.TryGetValue(note.Id, out var win))
            {
                win.CloseWithoutSavingOpenFlag();
            }
        }

        if (_repository.UpdateArchived(note.Id, isArchived, isOpen: false))
        {
            NotesCatalogChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void RegisterAttachment(NoteAttachment attachment)
    {
        _attachmentRepository?.Add(attachment);
    }

    public void DeleteNote(string noteId)
    {
        if (_openWindows.TryGetValue(noteId, out var win))
        {
            win.CloseWithoutSavingOpenFlag();
        }

        if (_attachmentRepository is not null)
        {
            var removedFiles = _attachmentRepository.DeleteByNoteId(noteId);
            foreach (var relativePath in removedFiles)
            {
                _webViewEnv.DeleteAttachmentFile(relativePath);
            }
        }

        _repository.Delete(noteId);
        NotesCatalogChanged?.Invoke(this, EventArgs.Empty);
    }

    public void CloseAllWindows()
    {
        foreach (var win in _openWindows.Values.ToList())
        {
            win.CloseForShutdown();
        }
        _openWindows.Clear();
        _displays.Dispose();
    }
}
