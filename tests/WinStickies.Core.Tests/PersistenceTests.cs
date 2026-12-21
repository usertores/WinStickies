using WinStickies.Core.Models;
using WinStickies.Core.Persistence;

namespace WinStickies.Core.Tests;

public sealed class PersistenceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly DatabaseInitializer _db;
    private readonly NoteRepository _notes;
    private readonly AttachmentRepository _attachments;
    private readonly SettingsRepository _settings;

    public PersistenceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "WinStickies_PersistenceTests_" + Guid.NewGuid().ToString("N"));
        _db = new DatabaseInitializer(_tempDir);
        _db.Initialize();
        _notes = new NoteRepository(_db);
        _attachments = new AttachmentRepository(_db);
        _settings = new SettingsRepository(_db);
    }

    public void Dispose()
    {
        DatabaseInitializer.ClearAllPools();
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public void NoteRepository_PersistsNoteContextLinksArchiveAndVirtualDesktopId()
    {
        var desktopGuid = Guid.NewGuid().ToString();
        var activeNote = new StickyNote
        {
            Title = "Arquitectura",
            ContentMarkdown = "# Hola\n- [ ] Probar snapping",
            ColorTheme = "blue",
            IsCollapsed = true,
            ExpandedHeight = 360,
            VirtualDesktopId = desktopGuid
        };
        var archivedNote = new StickyNote
        {
            Title = "Histórico",
            ColorTheme = "gray",
            IsArchived = true,
            IsOpen = false
        };

        _notes.Upsert(activeNote);
        _notes.Upsert(archivedNote);
        _notes.AddContextLink(new NoteContextLink
        {
            NoteId = activeNote.Id,
            LinkType = ContextLinkType.App,
            MatchValue = "Code.exe",
            DisplayLabel = "VS Code"
        });

        var loaded = _notes.GetById(activeNote.Id);
        Assert.NotNull(loaded);
        Assert.Equal("Arquitectura", loaded.Title);
        Assert.True(loaded.IsCollapsed);
        Assert.Equal(360, loaded.ExpandedHeight);
        Assert.Equal(desktopGuid, loaded.VirtualDesktopId);
        Assert.Single(loaded.ContextLinks);
        Assert.Equal("Code.exe", loaded.ContextLinks[0].MatchValue);

        var nonArchived = _notes.GetAll(includeArchived: false);
        Assert.Single(nonArchived);
        Assert.Equal(activeNote.Id, nonArchived[0].Id);

        var allNotes = _notes.GetAll(includeArchived: true);
        Assert.Equal(2, allNotes.Count);

        // Clearing VirtualDesktopId and archiving updates existing row
        activeNote.VirtualDesktopId = null;
        activeNote.IsArchived = true;
        _notes.Upsert(activeNote);

        var updated = _notes.GetById(activeNote.Id);
        Assert.NotNull(updated);
        Assert.Null(updated.VirtualDesktopId);
        Assert.True(updated.IsArchived);
        Assert.Empty(_notes.GetAll(includeArchived: false));
    }

    [Fact]
    public void NoteRepository_DeleteCascadesContextLinksAndAttachments()
    {
        var note = new StickyNote { Title = "Con adjuntos y vínculos" };
        _notes.Upsert(note);

        _notes.AddContextLink(new NoteContextLink
        {
            NoteId = note.Id,
            LinkType = ContextLinkType.Domain,
            MatchValue = "github.com",
            DisplayLabel = "github.com"
        });

        _attachments.Add(new NoteAttachment
        {
            NoteId = note.Id,
            RelativePath = "img1.png",
            MimeType = "image/png",
            SizeBytes = 1024
        });

        Assert.Single(_attachments.GetByNoteId(note.Id));

        _notes.Delete(note.Id);

        Assert.Null(_notes.GetById(note.Id));
        Assert.Empty(_attachments.GetByNoteId(note.Id));
        Assert.Empty(_attachments.GetAll());

        using var conn = _db.CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM context_links WHERE note_id = $noteId;";
        cmd.Parameters.AddWithValue("$noteId", note.Id);
        var remainingLinks = Convert.ToInt64(cmd.ExecuteScalar());
        Assert.Equal(0, remainingLinks);
    }

    [Fact]
    public void AttachmentRepository_CrudAndDeleteByNoteId()
    {
        var noteA = new StickyNote { Title = "Nota A" };
        var noteB = new StickyNote { Title = "Nota B" };
        _notes.Upsert(noteA);
        _notes.Upsert(noteB);

        var attA1 = new NoteAttachment
        {
            NoteId = noteA.Id,
            RelativePath = "a1.png",
            MimeType = "image/png",
            SizeBytes = 500
        };
        var attA2 = new NoteAttachment
        {
            NoteId = noteA.Id,
            RelativePath = "a2.webp",
            MimeType = "image/webp",
            SizeBytes = 900
        };
        var attB1 = new NoteAttachment
        {
            NoteId = noteB.Id,
            RelativePath = "b1.jpg",
            MimeType = "image/jpeg",
            SizeBytes = 1200
        };

        _attachments.Add(attA1);
        _attachments.Add(attA2);
        _attachments.Add(attB1);

        Assert.Equal(2, _attachments.GetByNoteId(noteA.Id).Count);
        Assert.Equal(3, _attachments.GetAll().Count);

        _attachments.Delete(attA1.Id);
        Assert.Single(_attachments.GetByNoteId(noteA.Id));

        var deletedPaths = _attachments.DeleteByNoteId(noteA.Id);
        Assert.Equal(["a2.webp"], deletedPaths);
        Assert.Empty(_attachments.GetByNoteId(noteA.Id));

        var remaining = _attachments.GetAll();
        Assert.Single(remaining);
        Assert.Equal(attB1.Id, remaining[0].Id);
        Assert.Equal(1200, remaining[0].SizeBytes);
    }

    [Fact]
    public void AttachmentRepository_DeleteOrphanFilesRemovesOnlyUnreferencedFiles()
    {
        var note = new StickyNote { Title = "Con imagen" };
        _notes.Upsert(note);

        var referencedFile = Path.Combine(_db.AttachmentsDirectory, "keep.png");
        var orphanRootFile = Path.Combine(_db.AttachmentsDirectory, "orphan1.png");
        var subDir = Path.Combine(_db.AttachmentsDirectory, "nested");
        Directory.CreateDirectory(subDir);
        var orphanNestedFile = Path.Combine(subDir, "orphan2.jpg");

        File.WriteAllBytes(referencedFile, [1, 2, 3]);
        File.WriteAllBytes(orphanRootFile, [4, 5, 6]);
        File.WriteAllBytes(orphanNestedFile, [7, 8, 9]);

        _attachments.Add(new NoteAttachment
        {
            NoteId = note.Id,
            RelativePath = "keep.png",
            MimeType = "image/png",
            SizeBytes = 3
        });

        var deleted = _attachments.DeleteOrphanFiles(_db.AttachmentsDirectory);

        Assert.Equal(2, deleted);
        Assert.True(File.Exists(referencedFile));
        Assert.False(File.Exists(orphanRootFile));
        Assert.False(File.Exists(orphanNestedFile));
        Assert.Equal(0, _attachments.DeleteOrphanFiles(Path.Combine(_tempDir, "does-not-exist")));
    }

    [Fact]
    public void SettingsRepository_SupportsGetSetRemoveAndGetAll()
    {
        Assert.Null(_settings.Get("theme"));
        Assert.Equal("yellow", _settings.GetOrDefault("theme", "yellow"));
        Assert.False(_settings.Remove("theme"));

        _settings.Set("theme", "blue");
        _settings.Set("snap_threshold", "12");

        Assert.Equal("blue", _settings.Get("theme"));
        Assert.Equal("blue", _settings.GetOrDefault("theme", "yellow"));

        // Overwrite existing key
        _settings.Set("theme", "green");
        Assert.Equal("green", _settings.Get("theme"));

        var all = _settings.GetAll();
        Assert.Equal(2, all.Count);
        Assert.Equal("green", all["theme"]);
        Assert.Equal("12", all["snap_threshold"]);

        Assert.True(_settings.Remove("theme"));
        Assert.Null(_settings.Get("theme"));
        Assert.False(_settings.Remove("theme"));
        Assert.Single(_settings.GetAll());
    }
}
