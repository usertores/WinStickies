namespace WinStickies.Core.Models;

public enum ContextLinkType
{
    App = 0,
    Domain = 1,
    Url = 2,
    FilePath = 3,
    WindowTitle = 4
}

public sealed class NoteContextLink
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string NoteId { get; set; } = string.Empty;
    public ContextLinkType LinkType { get; set; }
    public string MatchValue { get; set; } = string.Empty;
    public string DisplayLabel { get; set; } = string.Empty;
    public string? IconBase64 { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
