using System.IO;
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

    private readonly string _userDataFolder;
    private readonly string _editorAssetsPath;
    private readonly string _attachmentsPath;
    private readonly SemaphoreSlim _initLock = new(1, 1);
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
                userDataFolder: _userDataFolder);
            return _environment;
        }
        finally
        {
            _initLock.Release();
        }
    }

    public async Task InitializeWebViewAsync(WebView2 webView)
    {
        var env = await GetOrCreateAsync();
        await webView.EnsureCoreWebView2Async(env);

        var core = webView.CoreWebView2;
        core.Settings.AreDefaultContextMenusEnabled = true;
#if DEBUG
        core.Settings.AreDevToolsEnabled = true;
#else
        core.Settings.AreDevToolsEnabled = false;
#endif
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsZoomControlEnabled = false;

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

        core.Navigate($"https://{EditorHostName}/index.html");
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

        var normalizedMime = string.IsNullOrWhiteSpace(mimeType)
            ? "image/png"
            : mimeType.Trim().ToLowerInvariant();

        var ext = normalizedMime switch
        {
            "image/jpeg" => ".jpg",
            "image/webp" => ".webp",
            "image/gif" => ".gif",
            _ => ".png"
        };

        var fileName = $"{Guid.NewGuid():N}{ext}";
        var fullPath = Path.Combine(_attachmentsPath, fileName);
        File.WriteAllBytes(fullPath, bytes);

        var virtualUrl = $"https://{AttachmentsHostName}/{fileName}";
        return new SavedAttachmentInfo(virtualUrl, fileName, normalizedMime, bytes.LongLength);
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
