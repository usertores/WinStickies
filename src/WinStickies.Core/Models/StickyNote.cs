namespace WinStickies.Core.Models;

public sealed class StickyNote
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "Nueva nota";
    public string ContentMarkdown { get; set; } = string.Empty;
    public string ColorTheme { get; set; } = "yellow";

    // Geometry in device-independent pixels (DIPs)
    public double X { get; set; } = 120;
    public double Y { get; set; } = 120;
    public double Width { get; set; } = 300;
    public double Height { get; set; } = 320;

    // macOS Stickies behaviors
    public bool IsCollapsed { get; set; }
    public double ExpandedHeight { get; set; } = 320;
    public bool AlwaysOnTop { get; set; }
    public double Opacity { get; set; } = 1.0;

    // Typography overrides
    public string FontFamily { get; set; } = "Segoe UI";
    public double FontSize { get; set; } = 14;

    // Lifecycle
    public bool IsOpen { get; set; } = true;
    public bool IsArchived { get; set; }
    public int ZOrder { get; set; }
    public string? VirtualDesktopId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public List<NoteContextLink> ContextLinks { get; set; } = [];
}
