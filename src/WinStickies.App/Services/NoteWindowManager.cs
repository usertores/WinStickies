using System.Windows;
using WinStickies.App.Views;
using WinStickies.Core.Models;
using WinStickies.Core.Persistence;
using WinStickies.Interop.Context;

namespace WinStickies.App.Services;

public sealed class NoteWindowManager
{
    private readonly NoteRepository _repository;
    private readonly SharedWebViewEnvironment _webViewEnv;
    private readonly AttachmentRepository? _attachmentRepository;
    private readonly Dictionary<string, StickyNoteWindow> _openWindows = new(StringComparer.Ordinal);
    private string? _lastActiveNoteId;

    public event EventHandler? NotesCatalogChanged;
    public event EventHandler? ShowHubRequested;

    public ActiveContext LastExternalContext { get; set; } = ActiveContext.Empty;
    public Func<IReadOnlyList<OpenAppInfo>>? OpenAppsProvider { get; set; }
    public Func<ActiveContext>? ForegroundContextProvider { get; set; }
    public int SnapThresholdDip { get; private set; } = 12;

    public IReadOnlyList<OpenAppInfo> GetOpenApplications() =>
        OpenAppsProvider?.Invoke() ?? [];

    public void RefreshLastExternalContextIfEmpty()
    {
        if (ForegroundContextProvider is null)
        {
            return;
        }

        var current = ForegroundContextProvider();
        if (!current.IsEmpty)
        {
            LastExternalContext = current;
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
        AttachmentRepository? attachmentRepository = null)
    {
        _repository = repository;
        _webViewEnv = webViewEnv;
        _attachmentRepository = attachmentRepository;
    }

    public IReadOnlyList<StickyNote> GetAllNotes(bool includeArchived = false) => _repository.GetAll(includeArchived);

    public IEnumerable<Window> GetOpenNoteWindows() => _openWindows.Values;

    public void RestoreOpenNotes()
    {
        var notes = _repository.GetAll();
        var openNotes = notes.Where(n => n.IsOpen).ToList();

        if (openNotes.Count == 0 && notes.Count == 0)
        {
            var welcome = new StickyNote
            {
                Title = "Bienvenido a WinStickies",
                ColorTheme = "yellow",
                ContentMarkdown = """
                    # Bienvenido a WinStickies

                    - **Doble clic** en la barra superior para colapsar como en macOS
                    - **Arrastra** cerca de bordes, esquinas u otras notas para activar el imán
                    - Soporta **Markdown**, listas, checklists (`- [ ]`) e **imágenes pegadas** (`Ctrl+V`)
                    - Usa el **Hub** abajo a la derecha para gestionar notas y vínculos por app/web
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

    public StickyNote CreateNewNote(string colorTheme = "yellow", NoteContextLink? initialLink = null)
    {
        var offset = (_openWindows.Count % 6) * 28;
        var note = new StickyNote
        {
            Title = "Nueva nota",
            ColorTheme = colorTheme,
            X = 140 + offset,
            Y = 120 + offset,
            Width = 310,
            Height = 320,
            ExpandedHeight = 320,
            IsOpen = true
        };

        _repository.Upsert(note);
        if (initialLink is not null)
        {
            initialLink.NoteId = note.Id;
            _repository.AddContextLink(initialLink);
            note.ContextLinks.Add(initialLink);
        }

        OpenOrFocusNote(note);
        NotesCatalogChanged?.Invoke(this, EventArgs.Empty);
        return note;
    }

    public void OpenOrFocusNote(StickyNote note, bool restoreVirtualDesktop = false)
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

        if (!note.IsOpen)
        {
            note.IsOpen = true;
            _repository.Upsert(note);
        }

        var window = new StickyNoteWindow(note, this, _webViewEnv, restoreVirtualDesktop);
        window.Closed += (_, _) =>
        {
            _openWindows.Remove(note.Id);
            NotesCatalogChanged?.Invoke(this, EventArgs.Empty);
        };

        _openWindows[note.Id] = window;
        window.Show();
        NotesCatalogChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SaveNote(StickyNote note)
    {
        _repository.Upsert(note);
        NotesCatalogChanged?.Invoke(this, EventArgs.Empty);
    }

    public StickyNote CreateNoteLinkedToCurrentContext(string colorTheme = "yellow")
    {
        var link = BuildDefaultLinkFromContext(LastExternalContext);
        return CreateNewNote(colorTheme, initialLink: link);
    }

    public StickyNote DuplicateNote(StickyNote source)
    {
        var copy = new StickyNote
        {
            Title = string.IsNullOrWhiteSpace(source.Title) ? "Copia de nota" : $"{source.Title} (copia)",
            ContentMarkdown = source.ContentMarkdown,
            ColorTheme = source.ColorTheme,
            X = source.X + 26,
            Y = source.Y + 26,
            Width = source.Width,
            Height = source.IsCollapsed ? source.ExpandedHeight : source.Height,
            ExpandedHeight = source.ExpandedHeight,
            IsCollapsed = false,
            AlwaysOnTop = source.AlwaysOnTop,
            Opacity = source.Opacity,
            FontFamily = source.FontFamily,
            FontSize = source.FontSize,
            IsOpen = true,
            IsArchived = false
        };

        _repository.Upsert(copy);
        OpenOrFocusNote(copy);
        NotesCatalogChanged?.Invoke(this, EventArgs.Empty);
        return copy;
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

    public void AddContextLink(StickyNote note, NoteContextLink link)
    {
        link.NoteId = note.Id;
        var alreadyExists = note.ContextLinks.Any(existing =>
            existing.LinkType == link.LinkType &&
            string.Equals(existing.MatchValue, link.MatchValue, StringComparison.OrdinalIgnoreCase));
        if (alreadyExists)
        {
            return;
        }

        _repository.AddContextLink(link);
        note.ContextLinks.Add(link);
        NotesCatalogChanged?.Invoke(this, EventArgs.Empty);
    }

    public void RemoveContextLink(StickyNote note, string linkId)
    {
        _repository.RemoveContextLink(linkId);
        note.ContextLinks.RemoveAll(l => string.Equals(l.Id, linkId, StringComparison.Ordinal));
        NotesCatalogChanged?.Invoke(this, EventArgs.Empty);
    }

    public void LinkNoteToCurrentContext(StickyNote note)
    {
        var link = BuildDefaultLinkFromContext(LastExternalContext);
        if (link is null)
        {
            return;
        }

        AddContextLink(note, link);
    }

    private static NoteContextLink? BuildDefaultLinkFromContext(ActiveContext ctx)
    {
        if (ctx.IsEmpty)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(ctx.Url))
        {
            return new NoteContextLink
            {
                LinkType = ContextLinkType.Domain,
                MatchValue = ctx.Domain ?? ctx.Url,
                DisplayLabel = ctx.Domain ?? ctx.Url
            };
        }

        if (!string.IsNullOrWhiteSpace(ctx.FilePath))
        {
            return new NoteContextLink
            {
                LinkType = ContextLinkType.FilePath,
                MatchValue = ctx.FilePath,
                DisplayLabel = System.IO.Path.GetFileName(ctx.FilePath)
            };
        }

        if (!string.IsNullOrWhiteSpace(ctx.ProcessName))
        {
            return new NoteContextLink
            {
                LinkType = ContextLinkType.App,
                MatchValue = ctx.ProcessName,
                DisplayLabel = ctx.ProcessName
            };
        }

        return null;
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

        _repository.Upsert(note);
        NotesCatalogChanged?.Invoke(this, EventArgs.Empty);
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
    }
}
