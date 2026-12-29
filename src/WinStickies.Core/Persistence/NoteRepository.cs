using System.Globalization;
using Microsoft.Data.Sqlite;
using WinStickies.Core.Models;

namespace WinStickies.Core.Persistence;

public sealed class NoteRepository
{
    private readonly DatabaseInitializer _db;

    public NoteRepository(DatabaseInitializer db)
    {
        _db = db;
    }

    public List<StickyNote> GetAll(bool includeArchived = false)
    {
        using var conn = _db.CreateConnection();
        conn.Open();

        var notes = new List<StickyNote>();
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = includeArchived
                ? "SELECT * FROM notes ORDER BY updated_at_utc DESC;"
                : "SELECT * FROM notes WHERE is_archived = 0 ORDER BY updated_at_utc DESC;";

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                notes.Add(MapNote(reader));
            }
        }

        if (notes.Count == 0)
        {
            return notes;
        }

        var linksByNote = LoadAllContextLinks(conn);
        foreach (var note in notes)
        {
            if (linksByNote.TryGetValue(note.Id, out var links))
            {
                note.ContextLinks = links;
            }
        }

        return notes;
    }

    public StickyNote? GetById(string id)
    {
        using var conn = _db.CreateConnection();
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM notes WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);

        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        var note = MapNote(reader);
        note.ContextLinks = LoadContextLinksForNote(conn, id);
        return note;
    }

    public void Upsert(StickyNote note)
    {
        note.UpdatedAtUtc = DateTime.UtcNow;

        using var conn = _db.CreateConnection();
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO notes (
                id, title, content_markdown, color_theme,
                x, y, width, height,
                is_collapsed, expanded_height, always_on_top, opacity,
                font_family, font_size,
                is_open, is_archived, z_order, virtual_desktop_id,
                created_at_utc, updated_at_utc
            ) VALUES (
                $id, $title, $content, $color,
                $x, $y, $w, $h,
                $collapsed, $expandedHeight, $top, $opacity,
                $fontFamily, $fontSize,
                $open, $archived, $zOrder, $virtualDesktopId,
                $created, $updated
            )
            ON CONFLICT(id) DO UPDATE SET
                title = excluded.title,
                content_markdown = excluded.content_markdown,
                color_theme = excluded.color_theme,
                x = excluded.x,
                y = excluded.y,
                width = excluded.width,
                height = excluded.height,
                is_collapsed = excluded.is_collapsed,
                expanded_height = excluded.expanded_height,
                always_on_top = excluded.always_on_top,
                opacity = excluded.opacity,
                font_family = excluded.font_family,
                font_size = excluded.font_size,
                is_open = excluded.is_open,
                is_archived = excluded.is_archived,
                z_order = excluded.z_order,
                virtual_desktop_id = excluded.virtual_desktop_id,
                updated_at_utc = excluded.updated_at_utc;
            """;

        cmd.Parameters.AddWithValue("$id", note.Id);
        cmd.Parameters.AddWithValue("$title", note.Title);
        cmd.Parameters.AddWithValue("$content", note.ContentMarkdown);
        cmd.Parameters.AddWithValue("$color", note.ColorTheme);
        cmd.Parameters.AddWithValue("$x", note.X);
        cmd.Parameters.AddWithValue("$y", note.Y);
        cmd.Parameters.AddWithValue("$w", note.Width);
        cmd.Parameters.AddWithValue("$h", note.Height);
        cmd.Parameters.AddWithValue("$collapsed", note.IsCollapsed ? 1 : 0);
        cmd.Parameters.AddWithValue("$expandedHeight", note.ExpandedHeight);
        cmd.Parameters.AddWithValue("$top", note.AlwaysOnTop ? 1 : 0);
        cmd.Parameters.AddWithValue("$opacity", note.Opacity);
        cmd.Parameters.AddWithValue("$fontFamily", note.FontFamily);
        cmd.Parameters.AddWithValue("$fontSize", note.FontSize);
        cmd.Parameters.AddWithValue("$open", note.IsOpen ? 1 : 0);
        cmd.Parameters.AddWithValue("$archived", note.IsArchived ? 1 : 0);
        cmd.Parameters.AddWithValue("$zOrder", note.ZOrder);
        cmd.Parameters.AddWithValue("$virtualDesktopId", (object?)note.VirtualDesktopId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$created", note.CreatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$updated", note.UpdatedAtUtc.ToString("O", CultureInfo.InvariantCulture));

        cmd.ExecuteNonQuery();
    }

    public bool UpdateIfExists(StickyNote note, bool touchUpdatedAt = true)
    {
        ArgumentNullException.ThrowIfNull(note);

        var updatedAt = touchUpdatedAt ? DateTime.UtcNow : note.UpdatedAtUtc;

        using var conn = _db.CreateConnection();
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = touchUpdatedAt
            ? """
              UPDATE notes SET
                  title = $title,
                  content_markdown = $content,
                  color_theme = $color,
                  x = $x,
                  y = $y,
                  width = $w,
                  height = $h,
                  is_collapsed = $collapsed,
                  expanded_height = $expandedHeight,
                  always_on_top = $top,
                  opacity = $opacity,
                  font_family = $fontFamily,
                  font_size = $fontSize,
                  is_open = $open,
                  is_archived = $archived,
                  z_order = $zOrder,
                  virtual_desktop_id = $virtualDesktopId,
                  updated_at_utc = $updated
              WHERE id = $id;
              """
            : """
              UPDATE notes SET
                  title = $title,
                  content_markdown = $content,
                  color_theme = $color,
                  x = $x,
                  y = $y,
                  width = $w,
                  height = $h,
                  is_collapsed = $collapsed,
                  expanded_height = $expandedHeight,
                  always_on_top = $top,
                  opacity = $opacity,
                  font_family = $fontFamily,
                  font_size = $fontSize,
                  is_open = $open,
                  is_archived = $archived,
                  z_order = $zOrder,
                  virtual_desktop_id = $virtualDesktopId
              WHERE id = $id;
              """;

        cmd.Parameters.AddWithValue("$id", note.Id);
        cmd.Parameters.AddWithValue("$title", note.Title);
        cmd.Parameters.AddWithValue("$content", note.ContentMarkdown);
        cmd.Parameters.AddWithValue("$color", note.ColorTheme);
        cmd.Parameters.AddWithValue("$x", note.X);
        cmd.Parameters.AddWithValue("$y", note.Y);
        cmd.Parameters.AddWithValue("$w", note.Width);
        cmd.Parameters.AddWithValue("$h", note.Height);
        cmd.Parameters.AddWithValue("$collapsed", note.IsCollapsed ? 1 : 0);
        cmd.Parameters.AddWithValue("$expandedHeight", note.ExpandedHeight);
        cmd.Parameters.AddWithValue("$top", note.AlwaysOnTop ? 1 : 0);
        cmd.Parameters.AddWithValue("$opacity", note.Opacity);
        cmd.Parameters.AddWithValue("$fontFamily", note.FontFamily);
        cmd.Parameters.AddWithValue("$fontSize", note.FontSize);
        cmd.Parameters.AddWithValue("$open", note.IsOpen ? 1 : 0);
        cmd.Parameters.AddWithValue("$archived", note.IsArchived ? 1 : 0);
        cmd.Parameters.AddWithValue("$zOrder", note.ZOrder);
        cmd.Parameters.AddWithValue("$virtualDesktopId", (object?)note.VirtualDesktopId ?? DBNull.Value);

        if (touchUpdatedAt)
        {
            cmd.Parameters.AddWithValue("$updated", updatedAt.ToString("O", CultureInfo.InvariantCulture));
        }

        var affected = cmd.ExecuteNonQuery();
        if (affected > 0 && touchUpdatedAt)
        {
            note.UpdatedAtUtc = updatedAt;
        }

        return affected > 0;
    }

    /// <summary>
    /// Saves only title, text and typography, leaving geometry and window state untouched.
    /// Returns <c>false</c>, without touching <c>updated_at_utc</c>, when nothing changed.
    /// </summary>
    public bool UpdateContentIfChanged(StickyNote note)
    {
        ArgumentNullException.ThrowIfNull(note);

        var updatedAt = DateTime.UtcNow;

        using var conn = _db.CreateConnection();
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE notes SET
                title = $title,
                content_markdown = $content,
                font_family = $fontFamily,
                font_size = $fontSize,
                updated_at_utc = $updated
            WHERE id = $id
              AND (title <> $title
                   OR content_markdown <> $content
                   OR font_family <> $fontFamily
                   OR font_size <> $fontSize);
            """;
        cmd.Parameters.AddWithValue("$id", note.Id);
        cmd.Parameters.AddWithValue("$title", note.Title);
        cmd.Parameters.AddWithValue("$content", note.ContentMarkdown);
        cmd.Parameters.AddWithValue("$fontFamily", note.FontFamily);
        cmd.Parameters.AddWithValue("$fontSize", note.FontSize);
        cmd.Parameters.AddWithValue("$updated", updatedAt.ToString("O", CultureInfo.InvariantCulture));

        if (cmd.ExecuteNonQuery() == 0)
        {
            return false;
        }

        note.UpdatedAtUtc = updatedAt;
        return true;
    }

    public bool UpdateColor(string noteId, string colorTheme)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(noteId);
        ArgumentException.ThrowIfNullOrWhiteSpace(colorTheme);

        using var conn = _db.CreateConnection();
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE notes SET color_theme = $color WHERE id = $id;";
        cmd.Parameters.AddWithValue("$color", colorTheme);
        cmd.Parameters.AddWithValue("$id", noteId);

        return cmd.ExecuteNonQuery() > 0;
    }

    public bool UpdateArchived(string noteId, bool isArchived, bool isOpen)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(noteId);

        using var conn = _db.CreateConnection();
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE notes SET is_archived = $archived, is_open = $open WHERE id = $id;";
        cmd.Parameters.AddWithValue("$archived", isArchived ? 1 : 0);
        cmd.Parameters.AddWithValue("$open", isOpen ? 1 : 0);
        cmd.Parameters.AddWithValue("$id", noteId);

        return cmd.ExecuteNonQuery() > 0;
    }

    public bool UpdateGeometryAndWindowState(StickyNote note)
    {
        ArgumentNullException.ThrowIfNull(note);

        using var conn = _db.CreateConnection();
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE notes SET
                x = $x,
                y = $y,
                width = $w,
                height = $h,
                is_collapsed = $collapsed,
                expanded_height = $expandedHeight,
                always_on_top = $top,
                opacity = $opacity,
                is_open = $open,
                virtual_desktop_id = $virtualDesktopId
            WHERE id = $id;
            """;

        cmd.Parameters.AddWithValue("$id", note.Id);
        cmd.Parameters.AddWithValue("$x", note.X);
        cmd.Parameters.AddWithValue("$y", note.Y);
        cmd.Parameters.AddWithValue("$w", note.Width);
        cmd.Parameters.AddWithValue("$h", note.Height);
        cmd.Parameters.AddWithValue("$collapsed", note.IsCollapsed ? 1 : 0);
        cmd.Parameters.AddWithValue("$expandedHeight", note.ExpandedHeight);
        cmd.Parameters.AddWithValue("$top", note.AlwaysOnTop ? 1 : 0);
        cmd.Parameters.AddWithValue("$opacity", note.Opacity);
        cmd.Parameters.AddWithValue("$open", note.IsOpen ? 1 : 0);
        cmd.Parameters.AddWithValue("$virtualDesktopId", (object?)note.VirtualDesktopId ?? DBNull.Value);

        return cmd.ExecuteNonQuery() > 0;
    }

    /// <summary>Where the note was left with each set of displays, the most recent first.</summary>
    public List<NotePlacement> GetPlacements(string noteId)
    {
        using var conn = _db.CreateConnection();
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT arrangement, x, y, width, expanded_height
            FROM note_placements
            WHERE note_id = $noteId
            ORDER BY updated_at_utc DESC;
            """;
        cmd.Parameters.AddWithValue("$noteId", noteId);

        var placements = new List<NotePlacement>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            placements.Add(new NotePlacement(
                reader.GetString(0),
                reader.GetInt32(1),
                reader.GetInt32(2),
                reader.GetDouble(3),
                reader.GetDouble(4)));
        }

        return placements;
    }

    /// <summary>Does nothing when the note has already been deleted.</summary>
    public void SavePlacement(string noteId, NotePlacement placement)
    {
        ArgumentNullException.ThrowIfNull(placement);

        using var conn = _db.CreateConnection();
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT OR REPLACE INTO note_placements (note_id, arrangement, x, y, width, expanded_height, updated_at_utc)
            SELECT id, $arrangement, $x, $y, $w, $h, $updated FROM notes WHERE id = $noteId;
            """;
        cmd.Parameters.AddWithValue("$noteId", noteId);
        cmd.Parameters.AddWithValue("$arrangement", placement.Arrangement);
        cmd.Parameters.AddWithValue("$x", placement.X);
        cmd.Parameters.AddWithValue("$y", placement.Y);
        cmd.Parameters.AddWithValue("$w", placement.Width);
        cmd.Parameters.AddWithValue("$h", placement.ExpandedHeight);
        cmd.Parameters.AddWithValue("$updated", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        cmd.ExecuteNonQuery();
    }

    public void AddContextLink(NoteContextLink link)
    {
        using var conn = _db.CreateConnection();
        conn.Open();

        InsertContextLink(conn, transaction: null, link);
    }

    public void ReplaceContextLinks(string noteId, NoteContextLink? singleLink)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(noteId);

        using var conn = _db.CreateConnection();
        conn.Open();

        using var tx = conn.BeginTransaction();

        using (var deleteCmd = conn.CreateCommand())
        {
            deleteCmd.Transaction = tx;
            deleteCmd.CommandText = "DELETE FROM context_links WHERE note_id = $noteId;";
            deleteCmd.Parameters.AddWithValue("$noteId", noteId);
            deleteCmd.ExecuteNonQuery();
        }

        if (singleLink is not null)
        {
            singleLink.NoteId = noteId;
            InsertContextLink(conn, tx, singleLink);
        }

        tx.Commit();
    }

    private static void InsertContextLink(SqliteConnection conn, SqliteTransaction? transaction, NoteContextLink link)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = """
            INSERT OR REPLACE INTO context_links (id, note_id, link_type, match_value, display_label, icon_base64, created_at_utc)
            VALUES ($id, $noteId, $type, $value, $label, $icon, $created);
            """;
        cmd.Parameters.AddWithValue("$id", link.Id);
        cmd.Parameters.AddWithValue("$noteId", link.NoteId);
        cmd.Parameters.AddWithValue("$type", (int)link.LinkType);
        cmd.Parameters.AddWithValue("$value", link.MatchValue);
        cmd.Parameters.AddWithValue("$label", link.DisplayLabel);
        cmd.Parameters.AddWithValue("$icon", (object?)link.IconBase64 ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$created", link.CreatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        cmd.ExecuteNonQuery();
    }

    public void RemoveContextLink(string linkId)
    {
        using var conn = _db.CreateConnection();
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM context_links WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", linkId);
        cmd.ExecuteNonQuery();
    }

    public void Delete(string noteId)
    {
        using var conn = _db.CreateConnection();
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM notes WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", noteId);
        cmd.ExecuteNonQuery();
    }

    private static StickyNote MapNote(SqliteDataReader r) => new()
    {
        Id = r.GetString(r.GetOrdinal("id")),
        Title = r.GetString(r.GetOrdinal("title")),
        ContentMarkdown = r.GetString(r.GetOrdinal("content_markdown")),
        ColorTheme = r.GetString(r.GetOrdinal("color_theme")),
        X = r.GetDouble(r.GetOrdinal("x")),
        Y = r.GetDouble(r.GetOrdinal("y")),
        Width = r.GetDouble(r.GetOrdinal("width")),
        Height = r.GetDouble(r.GetOrdinal("height")),
        IsCollapsed = r.GetInt32(r.GetOrdinal("is_collapsed")) != 0,
        ExpandedHeight = r.GetDouble(r.GetOrdinal("expanded_height")),
        AlwaysOnTop = r.GetInt32(r.GetOrdinal("always_on_top")) != 0,
        Opacity = r.GetDouble(r.GetOrdinal("opacity")),
        FontFamily = r.GetString(r.GetOrdinal("font_family")),
        FontSize = r.GetDouble(r.GetOrdinal("font_size")),
        IsOpen = r.GetInt32(r.GetOrdinal("is_open")) != 0,
        IsArchived = r.GetInt32(r.GetOrdinal("is_archived")) != 0,
        ZOrder = r.GetInt32(r.GetOrdinal("z_order")),
        VirtualDesktopId = r.IsDBNull(r.GetOrdinal("virtual_desktop_id")) ? null : r.GetString(r.GetOrdinal("virtual_desktop_id")),
        CreatedAtUtc = DateTime.Parse(r.GetString(r.GetOrdinal("created_at_utc")), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
        UpdatedAtUtc = DateTime.Parse(r.GetString(r.GetOrdinal("updated_at_utc")), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
    };

    private static Dictionary<string, List<NoteContextLink>> LoadAllContextLinks(SqliteConnection conn)
    {
        var map = new Dictionary<string, List<NoteContextLink>>(StringComparer.Ordinal);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, note_id, link_type, match_value, display_label, icon_base64, created_at_utc FROM context_links;";

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var link = MapLink(reader);
            if (!map.TryGetValue(link.NoteId, out var list))
            {
                list = [];
                map[link.NoteId] = list;
            }
            list.Add(link);
        }

        return map;
    }

    private static List<NoteContextLink> LoadContextLinksForNote(SqliteConnection conn, string noteId)
    {
        var list = new List<NoteContextLink>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, note_id, link_type, match_value, display_label, icon_base64, created_at_utc FROM context_links WHERE note_id = $noteId;";
        cmd.Parameters.AddWithValue("$noteId", noteId);

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(MapLink(reader));
        }

        return list;
    }

    private static NoteContextLink MapLink(SqliteDataReader r) => new()
    {
        Id = r.GetString(0),
        NoteId = r.GetString(1),
        LinkType = (ContextLinkType)r.GetInt32(2),
        MatchValue = r.GetString(3),
        DisplayLabel = r.GetString(4),
        IconBase64 = r.IsDBNull(5) ? null : r.GetString(5),
        CreatedAtUtc = DateTime.Parse(r.GetString(6), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
    };
}
