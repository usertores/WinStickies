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

    public void AddContextLink(NoteContextLink link)
    {
        using var conn = _db.CreateConnection();
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT OR REPLACE INTO context_links (id, note_id, link_type, match_value, display_label, created_at_utc)
            VALUES ($id, $noteId, $type, $value, $label, $created);
            """;
        cmd.Parameters.AddWithValue("$id", link.Id);
        cmd.Parameters.AddWithValue("$noteId", link.NoteId);
        cmd.Parameters.AddWithValue("$type", (int)link.LinkType);
        cmd.Parameters.AddWithValue("$value", link.MatchValue);
        cmd.Parameters.AddWithValue("$label", link.DisplayLabel);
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
        cmd.CommandText = "SELECT id, note_id, link_type, match_value, display_label, created_at_utc FROM context_links;";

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
        cmd.CommandText = "SELECT id, note_id, link_type, match_value, display_label, created_at_utc FROM context_links WHERE note_id = $noteId;";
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
        CreatedAtUtc = DateTime.Parse(r.GetString(5), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
    };
}
