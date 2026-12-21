using System.Globalization;
using Microsoft.Data.Sqlite;
using WinStickies.Core.Models;

namespace WinStickies.Core.Persistence;

public sealed class AttachmentRepository
{
    private readonly DatabaseInitializer _db;

    public AttachmentRepository(DatabaseInitializer db)
    {
        _db = db;
    }

    public void Add(NoteAttachment attachment)
    {
        ArgumentNullException.ThrowIfNull(attachment);

        using var conn = _db.CreateConnection();
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT OR REPLACE INTO attachments (id, note_id, relative_path, mime_type, size_bytes, created_at_utc)
            VALUES ($id, $noteId, $relativePath, $mimeType, $sizeBytes, $created);
            """;
        cmd.Parameters.AddWithValue("$id", attachment.Id);
        cmd.Parameters.AddWithValue("$noteId", attachment.NoteId);
        cmd.Parameters.AddWithValue("$relativePath", attachment.RelativePath);
        cmd.Parameters.AddWithValue("$mimeType", attachment.MimeType);
        cmd.Parameters.AddWithValue("$sizeBytes", attachment.SizeBytes);
        cmd.Parameters.AddWithValue("$created", attachment.CreatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        cmd.ExecuteNonQuery();
    }

    public IReadOnlyList<NoteAttachment> GetByNoteId(string noteId)
    {
        using var conn = _db.CreateConnection();
        conn.Open();

        var list = new List<NoteAttachment>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, note_id, relative_path, mime_type, size_bytes, created_at_utc
            FROM attachments
            WHERE note_id = $noteId
            ORDER BY created_at_utc ASC;
            """;
        cmd.Parameters.AddWithValue("$noteId", noteId);

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(MapAttachment(reader));
        }

        return list;
    }

    public IReadOnlyList<NoteAttachment> GetAll()
    {
        using var conn = _db.CreateConnection();
        conn.Open();

        var list = new List<NoteAttachment>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, note_id, relative_path, mime_type, size_bytes, created_at_utc
            FROM attachments
            ORDER BY created_at_utc ASC;
            """;

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(MapAttachment(reader));
        }

        return list;
    }

    public void Delete(string attachmentId)
    {
        using var conn = _db.CreateConnection();
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM attachments WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", attachmentId);
        cmd.ExecuteNonQuery();
    }

    public IReadOnlyList<string> DeleteByNoteId(string noteId)
    {
        using var conn = _db.CreateConnection();
        conn.Open();
        using var tx = conn.BeginTransaction();

        var paths = new List<string>();
        using (var selectCmd = conn.CreateCommand())
        {
            selectCmd.Transaction = tx;
            selectCmd.CommandText = "SELECT relative_path FROM attachments WHERE note_id = $noteId;";
            selectCmd.Parameters.AddWithValue("$noteId", noteId);

            using var reader = selectCmd.ExecuteReader();
            while (reader.Read())
            {
                paths.Add(reader.GetString(0));
            }
        }

        using (var deleteCmd = conn.CreateCommand())
        {
            deleteCmd.Transaction = tx;
            deleteCmd.CommandText = "DELETE FROM attachments WHERE note_id = $noteId;";
            deleteCmd.Parameters.AddWithValue("$noteId", noteId);
            deleteCmd.ExecuteNonQuery();
        }

        tx.Commit();
        return paths;
    }

    public int DeleteOrphanFiles(string attachmentsDirectory)
    {
        if (string.IsNullOrWhiteSpace(attachmentsDirectory) || !Directory.Exists(attachmentsDirectory))
        {
            return 0;
        }

        var rootFullPath = Path.GetFullPath(attachmentsDirectory);
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var referencedPaths = new HashSet<string>(comparer);

        foreach (var attachment in GetAll())
        {
            if (string.IsNullOrWhiteSpace(attachment.RelativePath))
            {
                continue;
            }

            try
            {
                var fullPath = Path.GetFullPath(Path.Combine(rootFullPath, attachment.RelativePath));
                referencedPaths.Add(fullPath);
            }
            catch (ArgumentException)
            {
            }
        }

        var deletedCount = 0;
        foreach (var file in Directory.EnumerateFiles(rootFullPath, "*", SearchOption.AllDirectories))
        {
            var normalizedFile = Path.GetFullPath(file);
            if (referencedPaths.Contains(normalizedFile))
            {
                continue;
            }

            try
            {
                File.Delete(normalizedFile);
                deletedCount++;
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        return deletedCount;
    }

    private static NoteAttachment MapAttachment(SqliteDataReader r) => new()
    {
        Id = r.GetString(0),
        NoteId = r.GetString(1),
        RelativePath = r.GetString(2),
        MimeType = r.GetString(3),
        SizeBytes = r.GetInt64(4),
        CreatedAtUtc = DateTime.Parse(r.GetString(5), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
    };
}
