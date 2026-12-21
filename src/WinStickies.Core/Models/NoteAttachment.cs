namespace WinStickies.Core.Models;

public sealed class NoteAttachment
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string NoteId { get; set; } = string.Empty;
    public string RelativePath { get; set; } = string.Empty;
    public string MimeType { get; set; } = "image/png";
    public long SizeBytes { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
