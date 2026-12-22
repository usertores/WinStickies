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
    public void UpdateContentIfChanged_KeepsGeometryAndWindowStateSavedByTheNoteWindow()
    {
        var note = new StickyNote { Title = "Uno", ContentMarkdown = "Uno", X = 100, Y = 100, Height = 400, ExpandedHeight = 400 };
        _notes.Upsert(note);
        var staleHubCopy = _notes.GetById(note.Id)!;

        note.X = 800;
        note.Height = 32;
        note.ExpandedHeight = 510;
        note.IsCollapsed = true;
        note.IsOpen = false;
        _notes.UpdateGeometryAndWindowState(note);

        staleHubCopy.Title = "Dos";
        staleHubCopy.ContentMarkdown = "Dos";
        staleHubCopy.FontSize = 18;
        Assert.True(_notes.UpdateContentIfChanged(staleHubCopy));

        var loaded = _notes.GetById(note.Id)!;
        Assert.Equal("Dos", loaded.Title);
        Assert.Equal("Dos", loaded.ContentMarkdown);
        Assert.Equal(18, loaded.FontSize);
        Assert.Equal(800, loaded.X);
        Assert.Equal(32, loaded.Height);
        Assert.Equal(510, loaded.ExpandedHeight);
        Assert.True(loaded.IsCollapsed);
        Assert.False(loaded.IsOpen);
    }

    [Fact]
    public void UpdateContentIfChanged_WithoutChanges_DoesNotTouchUpdatedAt()
    {
        var note = new StickyNote { Title = "Uno", ContentMarkdown = "Uno" };
        _notes.Upsert(note);
        var before = _notes.GetById(note.Id)!;

        Assert.False(_notes.UpdateContentIfChanged(before));
        Assert.Equal(before.UpdatedAtUtc, _notes.GetById(note.Id)!.UpdatedAtUtc);
        Assert.False(_notes.UpdateContentIfChanged(new StickyNote { Title = "No existe" }));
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

    [Fact]
    public void NoteRepository_PersistsIconBase64AndReplacesContextLinksAtomically()
    {
        var noteA = new StickyNote { Title = "Nota A" };
        var noteB = new StickyNote { Title = "Nota B" };
        _notes.Upsert(noteA);
        _notes.Upsert(noteB);

        const string sampleIconA = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==";
        const string sampleIconB = "AAAA";

        _notes.AddContextLink(new NoteContextLink
        {
            NoteId = noteA.Id,
            LinkType = ContextLinkType.App,
            MatchValue = "code",
            DisplayLabel = "VS Code",
            IconBase64 = sampleIconA
        });
        _notes.AddContextLink(new NoteContextLink
        {
            NoteId = noteA.Id,
            LinkType = ContextLinkType.Domain,
            MatchValue = "github.com",
            DisplayLabel = "github.com",
            IconBase64 = null
        });
        _notes.AddContextLink(new NoteContextLink
        {
            NoteId = noteB.Id,
            LinkType = ContextLinkType.App,
            MatchValue = "notepad",
            DisplayLabel = "Notepad",
            IconBase64 = sampleIconB
        });

        var loadedById = _notes.GetById(noteA.Id);
        Assert.NotNull(loadedById);
        Assert.Equal(2, loadedById.ContextLinks.Count);
        Assert.Contains(loadedById.ContextLinks, l => l.MatchValue == "code" && l.IconBase64 == sampleIconA);
        Assert.Contains(loadedById.ContextLinks, l => l.MatchValue == "github.com" && l.IconBase64 is null);

        var loadedAll = _notes.GetAll();
        var loadedAFromAll = Assert.Single(loadedAll, n => n.Id == noteA.Id);
        Assert.Contains(loadedAFromAll.ContextLinks, l => l.MatchValue == "code" && l.IconBase64 == sampleIconA);

        // Replace multiple links on noteA with a single new Source link
        var replacement = new NoteContextLink
        {
            NoteId = noteA.Id,
            LinkType = ContextLinkType.Url,
            MatchValue = "https://github.com/org/repo/pull/42",
            DisplayLabel = "PR #42",
            IconBase64 = sampleIconA
        };
        _notes.ReplaceContextLinks(noteA.Id, replacement);

        var afterReplace = _notes.GetById(noteA.Id);
        Assert.NotNull(afterReplace);
        var single = Assert.Single(afterReplace.ContextLinks);
        Assert.Equal(ContextLinkType.Url, single.LinkType);
        Assert.Equal("https://github.com/org/repo/pull/42", single.MatchValue);
        Assert.Equal("PR #42", single.DisplayLabel);
        Assert.Equal(sampleIconA, single.IconBase64);

        // Passing null clears all context links for noteA without affecting noteB
        _notes.ReplaceContextLinks(noteA.Id, null);

        var afterClear = _notes.GetById(noteA.Id);
        Assert.NotNull(afterClear);
        Assert.Empty(afterClear.ContextLinks);

        var noteBAfter = _notes.GetById(noteB.Id);
        Assert.NotNull(noteBAfter);
        var linkB = Assert.Single(noteBAfter.ContextLinks);
        Assert.Equal(sampleIconB, linkB.IconBase64);
    }

    [Fact]
    public void DatabaseInitializer_MigratesLegacyContextLinksTableToIncludeIconBase64()
    {
        var legacyDir = Path.Combine(Path.GetTempPath(), "WinStickies_LegacyMigration_" + Guid.NewGuid().ToString("N"));
        try
        {
            var legacyDb = new DatabaseInitializer(legacyDir);
            using (var conn = legacyDb.CreateConnection())
            {
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    CREATE TABLE notes (
                        id TEXT PRIMARY KEY,
                        title TEXT NOT NULL DEFAULT 'Nueva nota',
                        content_markdown TEXT NOT NULL DEFAULT '',
                        color_theme TEXT NOT NULL DEFAULT 'yellow',
                        x REAL NOT NULL DEFAULT 120,
                        y REAL NOT NULL DEFAULT 120,
                        width REAL NOT NULL DEFAULT 300,
                        height REAL NOT NULL DEFAULT 320,
                        is_collapsed INTEGER NOT NULL DEFAULT 0,
                        expanded_height REAL NOT NULL DEFAULT 320,
                        always_on_top INTEGER NOT NULL DEFAULT 0,
                        opacity REAL NOT NULL DEFAULT 1.0,
                        font_family TEXT NOT NULL DEFAULT 'Segoe UI',
                        font_size REAL NOT NULL DEFAULT 14,
                        is_open INTEGER NOT NULL DEFAULT 1,
                        is_archived INTEGER NOT NULL DEFAULT 0,
                        z_order INTEGER NOT NULL DEFAULT 0,
                        created_at_utc TEXT NOT NULL,
                        updated_at_utc TEXT NOT NULL
                    );
                    CREATE TABLE context_links (
                        id TEXT PRIMARY KEY,
                        note_id TEXT NOT NULL,
                        link_type INTEGER NOT NULL,
                        match_value TEXT NOT NULL,
                        display_label TEXT NOT NULL DEFAULT '',
                        created_at_utc TEXT NOT NULL,
                        FOREIGN KEY (note_id) REFERENCES notes(id) ON DELETE CASCADE
                    );
                    INSERT INTO notes (id, title, created_at_utc, updated_at_utc)
                    VALUES ('n1', 'Legacy', '2026-01-01T00:00:00.0000000Z', '2026-01-01T00:00:00.0000000Z');
                    INSERT INTO context_links (id, note_id, link_type, match_value, display_label, created_at_utc)
                    VALUES ('l1', 'n1', 0, 'notepad', 'Notepad', '2026-01-01T00:00:00.0000000Z');
                    """;
                cmd.ExecuteNonQuery();
            }

            legacyDb.Initialize();

            var repo = new NoteRepository(legacyDb);
            var existing = repo.GetById("n1");
            Assert.NotNull(existing);
            var legacyLink = Assert.Single(existing.ContextLinks);
            Assert.Null(legacyLink.IconBase64);

            repo.ReplaceContextLinks("n1", new NoteContextLink
            {
                NoteId = "n1",
                LinkType = ContextLinkType.App,
                MatchValue = "notepad",
                DisplayLabel = "Notepad",
                IconBase64 = "migrated-icon"
            });

            var migrated = repo.GetById("n1");
            Assert.NotNull(migrated);
            Assert.Equal("migrated-icon", Assert.Single(migrated.ContextLinks).IconBase64);
        }
        finally
        {
            DatabaseInitializer.ClearAllPools();
            if (Directory.Exists(legacyDir))
            {
                Directory.Delete(legacyDir, recursive: true);
            }
        }
    }

    [Fact]
    public void NoteRepository_UpdateIfExists_DoesNotResurrectDeletedNote()
    {
        var note = new StickyNote
        {
            Title = "Temporal",
            ContentMarkdown = "Contenido inicial"
        };
        _notes.Upsert(note);
        _notes.Delete(note.Id);

        note.ContentMarkdown = "Edición tardía tras borrado";
        var updated = _notes.UpdateIfExists(note);

        Assert.False(updated);
        Assert.Null(_notes.GetById(note.Id));
    }

    [Fact]
    public void NoteRepository_UpdateIfExists_RespectsTouchUpdatedAtFlag()
    {
        var note = new StickyNote
        {
            Title = "Original",
            ContentMarkdown = "Texto"
        };
        _notes.Upsert(note);

        var initialTimestamp = _notes.GetById(note.Id)!.UpdatedAtUtc;
        // Simulate an older in-memory timestamp to prove SQL column isn't overwritten when touchUpdatedAt == false
        var preservedNote = _notes.GetById(note.Id)!;
        preservedNote.X = 420;
        preservedNote.Y = 240;

        Thread.Sleep(15);
        var updatedWithoutTouch = _notes.UpdateIfExists(preservedNote, touchUpdatedAt: false);
        Assert.True(updatedWithoutTouch);

        var loadedAfterNoTouch = _notes.GetById(note.Id)!;
        Assert.Equal(420, loadedAfterNoTouch.X);
        Assert.Equal(240, loadedAfterNoTouch.Y);
        Assert.Equal(initialTimestamp, loadedAfterNoTouch.UpdatedAtUtc);
        Assert.Equal(initialTimestamp, preservedNote.UpdatedAtUtc);

        Thread.Sleep(15);
        preservedNote.ContentMarkdown = "Texto editado";
        var updatedWithTouch = _notes.UpdateIfExists(preservedNote, touchUpdatedAt: true);
        Assert.True(updatedWithTouch);

        var loadedAfterTouch = _notes.GetById(note.Id)!;
        Assert.Equal("Texto editado", loadedAfterTouch.ContentMarkdown);
        Assert.True(loadedAfterTouch.UpdatedAtUtc > initialTimestamp);
        Assert.Equal(loadedAfterTouch.UpdatedAtUtc, preservedNote.UpdatedAtUtc);
    }

    [Fact]
    public void NoteRepository_TargetedUpdates_DoNotClobberContentOrTimestampAndReturnFalseIfMissing()
    {
        var note = new StickyNote
        {
            Title = "Título actual",
            ContentMarkdown = "Contenido más reciente",
            ColorTheme = "yellow",
            X = 100,
            Y = 120,
            Width = 300,
            Height = 320,
            ExpandedHeight = 320,
            IsCollapsed = false,
            AlwaysOnTop = false,
            Opacity = 1.0,
            IsOpen = true,
            IsArchived = false,
            VirtualDesktopId = null
        };
        _notes.Upsert(note);

        var originalTimestamp = _notes.GetById(note.Id)!.UpdatedAtUtc;

        Thread.Sleep(15);

        // 1. UpdateColor touches only color_theme
        Assert.True(_notes.UpdateColor(note.Id, "purple"));
        var afterColor = _notes.GetById(note.Id)!;
        Assert.Equal("purple", afterColor.ColorTheme);
        Assert.Equal("Título actual", afterColor.Title);
        Assert.Equal("Contenido más reciente", afterColor.ContentMarkdown);
        Assert.Equal(originalTimestamp, afterColor.UpdatedAtUtc);

        // 2. UpdateArchived touches only is_archived and is_open
        Assert.True(_notes.UpdateArchived(note.Id, isArchived: true, isOpen: false));
        var afterArchive = _notes.GetById(note.Id)!;
        Assert.True(afterArchive.IsArchived);
        Assert.False(afterArchive.IsOpen);
        Assert.Equal("purple", afterArchive.ColorTheme);
        Assert.Equal("Contenido más reciente", afterArchive.ContentMarkdown);
        Assert.Equal(originalTimestamp, afterArchive.UpdatedAtUtc);

        // 3. UpdateGeometryAndWindowState uses a stale copy with old title/content/color,
        //    and must NEVER overwrite title, content_markdown, color_theme, or updated_at_utc.
        var staleCopy = new StickyNote
        {
            Id = note.Id,
            Title = "Título viejo",
            ContentMarkdown = "Contenido obsoleto",
            ColorTheme = "green",
            X = 500,
            Y = 600,
            Width = 420,
            Height = 40,
            ExpandedHeight = 480,
            IsCollapsed = true,
            AlwaysOnTop = true,
            Opacity = 0.75,
            IsOpen = true,
            VirtualDesktopId = "desktop-guid-1"
        };

        Assert.True(_notes.UpdateGeometryAndWindowState(staleCopy));
        var afterGeometry = _notes.GetById(note.Id)!;
        Assert.Equal(500, afterGeometry.X);
        Assert.Equal(600, afterGeometry.Y);
        Assert.Equal(420, afterGeometry.Width);
        Assert.Equal(40, afterGeometry.Height);
        Assert.Equal(480, afterGeometry.ExpandedHeight);
        Assert.True(afterGeometry.IsCollapsed);
        Assert.True(afterGeometry.AlwaysOnTop);
        Assert.Equal(0.75, afterGeometry.Opacity);
        Assert.True(afterGeometry.IsOpen);
        Assert.Equal("desktop-guid-1", afterGeometry.VirtualDesktopId);

        // Unchanged columns
        Assert.Equal("Título actual", afterGeometry.Title);
        Assert.Equal("Contenido más reciente", afterGeometry.ContentMarkdown);
        Assert.Equal("purple", afterGeometry.ColorTheme);
        Assert.True(afterGeometry.IsArchived);
        Assert.Equal(originalTimestamp, afterGeometry.UpdatedAtUtc);

        // 4. Targeted updates return false for deleted/missing notes without resurrecting them
        _notes.Delete(note.Id);
        Assert.False(_notes.UpdateColor(note.Id, "blue"));
        Assert.False(_notes.UpdateArchived(note.Id, isArchived: false, isOpen: true));
        Assert.False(_notes.UpdateGeometryAndWindowState(staleCopy));
        Assert.Null(_notes.GetById(note.Id));
    }

    [Fact]
    public void NewNoteDefaults_UseEnglishTitleInModelAndDatabaseSchema()
    {
        var model = new StickyNote();
        Assert.Equal("New note", model.Title);

        using var conn = _db.CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO notes (id, created_at_utc, updated_at_utc)
            VALUES ('default-title-check', '2026-01-01T00:00:00.0000000Z', '2026-01-01T00:00:00.0000000Z');
            """;
        cmd.ExecuteNonQuery();

        var loaded = _notes.GetById("default-title-check");
        Assert.NotNull(loaded);
        Assert.Equal("New note", loaded.Title);
    }
}
