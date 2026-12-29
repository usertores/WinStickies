namespace WinStickies.Core.Models;

/// <summary>One connected display: its monitor model, bounds in physical pixels, and DPI.</summary>
public sealed record DisplayArea(string Model, int Left, int Top, int Right, int Bottom, int Dpi);

/// <summary>
/// Where a note was left while a given set of displays was connected. The position is in physical pixels,
/// because device-independent ones are ambiguous when displays use different scaling.
/// </summary>
public sealed record NotePlacement(string Arrangement, int X, int Y, double Width, double ExpandedHeight);
