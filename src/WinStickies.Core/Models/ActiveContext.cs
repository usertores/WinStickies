namespace WinStickies.Core.Models;

public sealed record ActiveContext(
    string ProcessName,
    string? ExecutablePath,
    string WindowTitle,
    string? Url,
    string? Domain,
    string? FilePath,
    DateTime CapturedAtUtc
)
{
    public static ActiveContext Empty { get; } = new(
        string.Empty,
        null,
        string.Empty,
        null,
        null,
        null,
        DateTime.UtcNow);

    public bool IsEmpty =>
        string.IsNullOrWhiteSpace(ProcessName) &&
        string.IsNullOrWhiteSpace(WindowTitle) &&
        string.IsNullOrWhiteSpace(Url) &&
        string.IsNullOrWhiteSpace(FilePath);
}
