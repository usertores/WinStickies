using Microsoft.Data.Sqlite;

namespace WinStickies.Core.Persistence;

public sealed class DatabaseInitializer
{
    public string DatabasePath { get; }
    public string AttachmentsDirectory { get; }

    public DatabaseInitializer(string? baseDirectory = null)
    {
        var root = baseDirectory
            ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "WinStickies");

        Directory.CreateDirectory(root);
        DatabasePath = Path.Combine(root, "winstickies.db");
        AttachmentsDirectory = Path.Combine(root, "attachments");
        Directory.CreateDirectory(AttachmentsDirectory);
    }

    public SqliteConnection CreateConnection()
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared
        };
        return new SqliteConnection(builder.ToString());
    }

    public static void ClearAllPools() => SqliteConnection.ClearAllPools();

    public void Initialize()
    {
        using var conn = CreateConnection();
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            PRAGMA journal_mode = WAL;
            PRAGMA foreign_keys = ON;

            CREATE TABLE IF NOT EXISTS notes (
                id TEXT PRIMARY KEY,
                title TEXT NOT NULL DEFAULT 'New note',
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
                virtual_desktop_id TEXT,
                created_at_utc TEXT NOT NULL,
                updated_at_utc TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS context_links (
                id TEXT PRIMARY KEY,
                note_id TEXT NOT NULL,
                link_type INTEGER NOT NULL,
                match_value TEXT NOT NULL,
                display_label TEXT NOT NULL DEFAULT '',
                icon_base64 TEXT,
                created_at_utc TEXT NOT NULL,
                FOREIGN KEY (note_id) REFERENCES notes(id) ON DELETE CASCADE
            );

            CREATE INDEX IF NOT EXISTS idx_context_links_note_id ON context_links(note_id);
            CREATE INDEX IF NOT EXISTS idx_context_links_type_value ON context_links(link_type, match_value);

            CREATE TABLE IF NOT EXISTS attachments (
                id TEXT PRIMARY KEY,
                note_id TEXT NOT NULL,
                relative_path TEXT NOT NULL,
                mime_type TEXT NOT NULL,
                size_bytes INTEGER NOT NULL DEFAULT 0,
                created_at_utc TEXT NOT NULL,
                FOREIGN KEY (note_id) REFERENCES notes(id) ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS note_placements (
                note_id TEXT NOT NULL,
                arrangement TEXT NOT NULL,
                x INTEGER NOT NULL,
                y INTEGER NOT NULL,
                width REAL NOT NULL,
                expanded_height REAL NOT NULL,
                updated_at_utc TEXT NOT NULL,
                PRIMARY KEY (note_id, arrangement),
                FOREIGN KEY (note_id) REFERENCES notes(id) ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS app_settings (
                key TEXT PRIMARY KEY,
                value TEXT NOT NULL
            );
            """;
        cmd.ExecuteNonQuery();

        EnsureColumnExists(conn, "notes", "virtual_desktop_id", "TEXT");
        EnsureColumnExists(conn, "context_links", "icon_base64", "TEXT");
    }

    private static void EnsureColumnExists(SqliteConnection conn, string tableName, string columnName, string columnDefinition)
    {
        using var pragma = conn.CreateCommand();
        pragma.CommandText = $"PRAGMA table_info({tableName});";
        using var reader = pragma.ExecuteReader();
        while (reader.Read())
        {
            if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
        }

        using var alter = conn.CreateCommand();
        alter.CommandText = $"ALTER TABLE {tableName} ADD COLUMN {columnName} {columnDefinition};";
        alter.ExecuteNonQuery();
    }
}
