using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace WinStickies.App.Services;

public sealed record SavedAttachmentInfo(
    string VirtualUrl,
    string RelativePath,
    string MimeType,
    long SizeBytes);

/// <summary>
/// Owns a SINGLE CoreWebView2Environment shared across all StickyNoteWindow instances
/// so multiple open sticky notes share the same browser process and stay lightweight.
/// </summary>
public sealed class SharedWebViewEnvironment
{
    public const string EditorHostName = "appassets.local";
    public const string AttachmentsHostName = "attachments.local";

    // Both hosts are folder mappings, but Chromium still looks ".local" names up on the network first,
    // which delays every note by about two seconds. The names are kept because notes store
    // attachments.local URLs, so skip that lookup instead.
    private const string BrowserArguments =
        $"--host-resolver-rules=\"MAP {EditorHostName} ~NOTFOUND, MAP {AttachmentsHostName} ~NOTFOUND\"";

    private static readonly object HookSentinel = new();

    private readonly string _userDataFolder;
    private readonly string _editorAssetsPath;
    private readonly string _attachmentsPath;
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private readonly ConditionalWeakTable<CoreWebView2, object> _hookedWebViews = new();
    private CoreWebView2Environment? _environment;

    public SharedWebViewEnvironment(string attachmentsPath)
    {
        _attachmentsPath = attachmentsPath;
        _userDataFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WinStickies",
            "WebView2Data");
        _editorAssetsPath = Path.Combine(AppContext.BaseDirectory, "Assets", "editor");
        Directory.CreateDirectory(_userDataFolder);
        Directory.CreateDirectory(_attachmentsPath);
    }

    public async Task<CoreWebView2Environment> GetOrCreateAsync()
    {
        if (_environment is not null)
        {
            return _environment;
        }

        await _initLock.WaitAsync();
        try
        {
            _environment ??= await CoreWebView2Environment.CreateAsync(
                browserExecutableFolder: null,
                userDataFolder: _userDataFolder,
                options: new CoreWebView2EnvironmentOptions(BrowserArguments)
                {
                    ScrollBarStyle = CoreWebView2ScrollbarStyle.FluentOverlay
                });
            return _environment;
        }
        finally
        {
            _initLock.Release();
        }
    }

    public async Task InitializeWebViewAsync(WebView2 webView, string initialTheme = "yellow", bool compact = false)
    {
        var palette = NoteThemePalette.Get(initialTheme);
        webView.DefaultBackgroundColor = palette.BodyDrawingColor;

        var env = await GetOrCreateAsync();
        await webView.EnsureCoreWebView2Async(env);

        var core = webView.CoreWebView2;
        core.Settings.AreDefaultContextMenusEnabled = true;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
#if DEBUG
        core.Settings.AreDevToolsEnabled = true;
#else
        core.Settings.AreDevToolsEnabled = false;
#endif
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsZoomControlEnabled = false;

        if (_hookedWebViews.TryAdd(core, HookSentinel))
        {
            core.NavigationStarting += OnNavigationStarting;
            core.NewWindowRequested += OnNewWindowRequested;
        }

        if (Directory.Exists(_editorAssetsPath))
        {
            core.SetVirtualHostNameToFolderMapping(
                EditorHostName,
                _editorAssetsPath,
                CoreWebView2HostResourceAccessKind.Allow);
        }

        core.SetVirtualHostNameToFolderMapping(
            AttachmentsHostName,
            _attachmentsPath,
            CoreWebView2HostResourceAccessKind.Allow);

        var normalizedTheme = palette.Key;
        core.Navigate($"https://{EditorHostName}/index.html?theme={Uri.EscapeDataString(normalizedTheme)}&compact={(compact ? "1" : "0")}");
    }

    private static void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (IsAllowedEditorNavigation(e.Uri))
        {
            return;
        }

        e.Cancel = true;

        if (e.IsUserInitiated)
        {
            TryOpenExternalHttpUrl(e.Uri);
        }
    }

    private static void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        TryOpenExternalHttpUrl(e.Uri);
    }

    private static bool IsAllowedEditorNavigation(string? rawUri)
    {
        if (string.IsNullOrWhiteSpace(rawUri))
        {
            return false;
        }

        if (string.Equals(rawUri, "about:blank", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return Uri.TryCreate(rawUri, UriKind.Absolute, out var uri) &&
               uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
               uri.Host.Equals(EditorHostName, StringComparison.OrdinalIgnoreCase);
    }

    private static void TryOpenExternalHttpUrl(string? rawUri)
    {
        if (string.IsNullOrWhiteSpace(rawUri) || !Uri.TryCreate(rawUri, UriKind.Absolute, out var uri))
        {
            return;
        }

        if (!uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
            !uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (uri.Host.Equals(EditorHostName, StringComparison.OrdinalIgnoreCase) ||
            uri.Host.Equals(AttachmentsHostName, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri)
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[SharedWebViewEnvironment] Failed to open external URL '{uri.AbsoluteUri}': {ex.Message}");
        }
    }

    public void ApplyWebViewBackground(WebView2 webView, string? themeKey)
    {
        webView.DefaultBackgroundColor = NoteThemePalette.Get(themeKey).BodyDrawingColor;
    }

    public SavedAttachmentInfo SaveDataUrlImageWithMetadata(string dataUrl, string mimeType)
    {
        var commaIndex = dataUrl.IndexOf(',');
        if (commaIndex < 0)
        {
            throw new InvalidOperationException("Invalid image data URL.");
        }

        var base64 = dataUrl[(commaIndex + 1)..];
        var bytes = Convert.FromBase64String(base64);

        var rawMime = string.IsNullOrWhiteSpace(mimeType)
            ? ExtractMimeTypeFromDataUrl(dataUrl, commaIndex)
            : mimeType;

        var semicolonIndex = rawMime.IndexOf(';');
        if (semicolonIndex >= 0)
        {
            rawMime = rawMime[..semicolonIndex];
        }

        var normalizedMime = string.IsNullOrWhiteSpace(rawMime)
            ? "image/png"
            : rawMime.Trim().ToLowerInvariant();

        var ext = normalizedMime switch
        {
            "image/png" => ".png",
            "image/jpeg" or "image/jpg" => ".jpg",
            "image/webp" => ".webp",
            "image/gif" => ".gif",
            "image/svg+xml" => ".svg",
            "image/bmp" => ".bmp",
            _ => ".png"
        };

        var fileName = $"{Guid.NewGuid():N}{ext}";
        var fullPath = Path.Combine(_attachmentsPath, fileName);
        File.WriteAllBytes(fullPath, bytes);

        var virtualUrl = $"https://{AttachmentsHostName}/{fileName}";
        return new SavedAttachmentInfo(virtualUrl, fileName, normalizedMime, bytes.LongLength);
    }

    private static string ExtractMimeTypeFromDataUrl(string dataUrl, int commaIndex)
    {
        const string prefix = "data:";
        if (!dataUrl.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || commaIndex <= prefix.Length)
        {
            return "image/png";
        }

        var header = dataUrl[prefix.Length..commaIndex];
        var semicolonIndex = header.IndexOf(';');
        return semicolonIndex >= 0 ? header[..semicolonIndex] : header;
    }

    public string SaveDataUrlImage(string dataUrl, string mimeType) =>
        SaveDataUrlImageWithMetadata(dataUrl, mimeType).VirtualUrl;

    public void DeleteAttachmentFile(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath))
        {
            return;
        }

        var rootFullPath = Path.GetFullPath(_attachmentsPath);
        var rootWithSep = rootFullPath.EndsWith(Path.DirectorySeparatorChar)
            ? rootFullPath
            : rootFullPath + Path.DirectorySeparatorChar;

        string candidateFullPath;
        try
        {
            candidateFullPath = Path.GetFullPath(Path.Combine(rootFullPath, relativePath));
        }
        catch (ArgumentException)
        {
            return;
        }

        if (!candidateFullPath.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (!File.Exists(candidateFullPath))
        {
            return;
        }

        try
        {
            File.Delete(candidateFullPath);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
