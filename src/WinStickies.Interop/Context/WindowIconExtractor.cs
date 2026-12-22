using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml.Linq;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace WinStickies.Interop.Context;

/// <summary>
/// Thread-safe cached extractor for window and application icons encoded as PNG base64 (up to 48x48, never upscaled).
/// Prioritizes high-DPI icons via Win32 WM_GETICON (ICON_BIG), MSIX/UWP AppxManifest.xml logos,
/// Shell SHGetImageList (SHIL_EXTRALARGE) / SHGetFileInfo (SHGFI_LARGEICON), and falls back to ICON_SMALL2/ICON_SMALL.
/// </summary>
public static class WindowIconExtractor
{
    private const int MaxIconSize = 48;
    private const int PreferredMinIconSize = 32;
    private const int MaxCacheEntries = 128;
    private const uint SendMessageTimeoutMs = 150;

    private static readonly ConcurrentDictionary<string, string> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static string? TryExtractIconBase64(IntPtr hwnd, string? executablePath, string? processName)
    {
        var cacheKey = BuildCacheKey(executablePath, processName);
        if (!string.IsNullOrEmpty(cacheKey) && Cache.TryGetValue(cacheKey, out var cached))
        {
            return cached;
        }

        string? result = null;
        var isPackagedApp = IsPackagedExecutablePath(executablePath);

        try
        {
            BitmapSource? bestBitmap = null;

            // 1. Request ICON_BIG first via SendMessageTimeout (WM_GETICON) at native pixel size.
            // Never call DestroyIcon on icons returned by WM_GETICON — they belong to the target window.
            if (hwnd != IntPtr.Zero)
            {
                bestBitmap = PickHigherResolution(bestBitmap, TryLoadFromWindowIcon(new HWND(hwnd), PInvoke.ICON_BIG));
            }

            // 2. If ICON_BIG is missing or smaller than 32x32, try UWP/MSIX AppxManifest.xml logo asset.
            if (!IsPreferredSize(bestBitmap) && isPackagedApp && !string.IsNullOrWhiteSpace(executablePath))
            {
                bestBitmap = PickHigherResolution(bestBitmap, TryLoadFromAppxManifest(executablePath));
            }

            // 3. If still missing or smaller than 32x32, try Shell 48px (SHIL_EXTRALARGE) then 32px+ (SHGFI_LARGEICON).
            // Owned HICONs returned by IImageList.GetIcon and SHGetFileInfo are destroyed via DestroyIcon.
            if (!IsPreferredSize(bestBitmap) && !string.IsNullOrWhiteSpace(executablePath) && File.Exists(executablePath))
            {
                bestBitmap = PickHigherResolution(bestBitmap, TryLoadFromShellExtraLargeIcon(executablePath));

                if (!IsPreferredSize(bestBitmap))
                {
                    bestBitmap = PickHigherResolution(bestBitmap, TryLoadFromShellLargeIcon(executablePath));
                }
            }

            // 4. Fall back to ICON_SMALL2 / ICON_SMALL ONLY when nothing >= 32x32 was available.
            if (!IsPreferredSize(bestBitmap) && hwnd != IntPtr.Zero)
            {
                var targetHwnd = new HWND(hwnd);
                bestBitmap = PickHigherResolution(bestBitmap, TryLoadFromWindowIcon(targetHwnd, PInvoke.ICON_SMALL2));

                if (!IsPreferredSize(bestBitmap))
                {
                    bestBitmap = PickHigherResolution(bestBitmap, TryLoadFromWindowIcon(targetHwnd, PInvoke.ICON_SMALL));
                }
            }

            if (bestBitmap is not null)
            {
                result = EncodeBitmapSourceToPngBase64(bestBitmap);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[WindowIconExtractor] {ex.Message}");
        }

        if (!string.IsNullOrEmpty(cacheKey) && !string.IsNullOrEmpty(result))
        {
            StoreInCache(cacheKey, result);
        }

        return result;
    }

    public static void ClearCache() => Cache.Clear();

    private static bool IsPreferredSize(BitmapSource? bitmap) =>
        bitmap is not null &&
        bitmap.PixelWidth >= PreferredMinIconSize &&
        bitmap.PixelHeight >= PreferredMinIconSize;

    private static BitmapSource? PickHigherResolution(BitmapSource? current, BitmapSource? candidate)
    {
        if (candidate is null)
        {
            return current;
        }

        if (current is null)
        {
            return candidate;
        }

        var currentMin = Math.Min(current.PixelWidth, current.PixelHeight);
        var candidateMin = Math.Min(candidate.PixelWidth, candidate.PixelHeight);
        if (candidateMin != currentMin)
        {
            return candidateMin > currentMin ? candidate : current;
        }

        var currentArea = current.PixelWidth * current.PixelHeight;
        var candidateArea = candidate.PixelWidth * candidate.PixelHeight;
        return candidateArea > currentArea ? candidate : current;
    }

    private static string BuildCacheKey(string? executablePath, string? processName)
    {
        if (!string.IsNullOrWhiteSpace(executablePath))
        {
            return executablePath.Trim();
        }

        return processName?.Trim() ?? string.Empty;
    }

    private static void StoreInCache(string key, string value)
    {
        if (Cache.Count >= MaxCacheEntries)
        {
            foreach (var existingKey in Cache.Keys)
            {
                if (Cache.TryRemove(existingKey, out _))
                {
                    break;
                }
            }
        }

        Cache[key] = value;
    }

    private static unsafe BitmapSource? TryLoadFromWindowIcon(HWND hwnd, uint iconKind)
    {
        nuint rawResult = 0;
        var ok = PInvoke.SendMessageTimeout(
            hwnd,
            PInvoke.WM_GETICON,
            new WPARAM(iconKind),
            default,
            SEND_MESSAGE_TIMEOUT_FLAGS.SMTO_ABORTIFHUNG,
            SendMessageTimeoutMs,
            &rawResult);

        if (ok == 0 || rawResult == 0)
        {
            return null;
        }

        // Borrowed HICON owned by the target window — never call DestroyIcon.
        var hIcon = unchecked((IntPtr)(long)rawResult);
        return TryLoadBitmapFromHIcon(hIcon);
    }

    private static unsafe BitmapSource? TryLoadFromShellExtraLargeIcon(string executablePath)
    {
        try
        {
            var shfi = new SHFILEINFOW();
            var cbSize = (uint)Marshal.SizeOf<SHFILEINFOW>();

            fixed (char* pathPtr = executablePath)
            {
                var res = PInvoke.SHGetFileInfo(
                    new PCWSTR(pathPtr),
                    default,
                    &shfi,
                    cbSize,
                    SHGFI_FLAGS.SHGFI_SYSICONINDEX);

                if (res == 0)
                {
                    return null;
                }
            }

            var hr = PInvoke.SHGetImageList<IImageList>((int)PInvoke.SHIL_EXTRALARGE, out var imageList);
            if (hr.Failed || imageList is null)
            {
                return null;
            }

            HICON hIcon = default;
            imageList.GetIcon(shfi.iIcon, (uint)IMAGE_LIST_DRAW_STYLE.ILD_TRANSPARENT, &hIcon);
            if (hIcon.IsNull)
            {
                return null;
            }

            try
            {
                return TryLoadBitmapFromHIcon((IntPtr)hIcon.Value);
            }
            finally
            {
                PInvoke.DestroyIcon(hIcon);
            }
        }
        catch
        {
            return null;
        }
    }

    private static unsafe BitmapSource? TryLoadFromShellLargeIcon(string executablePath)
    {
        var shfi = new SHFILEINFOW();
        var cbSize = (uint)Marshal.SizeOf<SHFILEINFOW>();

        fixed (char* pathPtr = executablePath)
        {
            var res = PInvoke.SHGetFileInfo(
                new PCWSTR(pathPtr),
                default,
                &shfi,
                cbSize,
                SHGFI_FLAGS.SHGFI_ICON | SHGFI_FLAGS.SHGFI_LARGEICON);

            if (res == 0 || shfi.hIcon.IsNull)
            {
                return null;
            }
        }

        try
        {
            return TryLoadBitmapFromHIcon((IntPtr)shfi.hIcon.Value);
        }
        finally
        {
            PInvoke.DestroyIcon(shfi.hIcon);
        }
    }

    private static BitmapSource? TryLoadBitmapFromHIcon(IntPtr hIcon)
    {
        if (hIcon == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            // Keep exact native pixel dimensions without upscaling.
            var source = Imaging.CreateBitmapSourceFromHIcon(
                hIcon,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());

            if (source is null || source.PixelWidth <= 0 || source.PixelHeight <= 0)
            {
                return null;
            }

            if (source.CanFreeze)
            {
                source.Freeze();
            }

            return IsTransparentBlank(source) ? null : source;
        }
        catch
        {
            return null;
        }
    }

    private static bool IsPackagedExecutablePath(string? executablePath) =>
        !string.IsNullOrWhiteSpace(executablePath) &&
        executablePath.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase);

    private static BitmapSource? TryLoadFromAppxManifest(string executablePath)
    {
        try
        {
            var dir = Path.GetDirectoryName(executablePath);
            string? manifestDir = null;

            for (var depth = 0; depth < 4 && !string.IsNullOrWhiteSpace(dir); depth++)
            {
                var candidate = Path.Combine(dir, "AppxManifest.xml");
                if (File.Exists(candidate))
                {
                    manifestDir = dir;
                    break;
                }

                var parent = Path.GetDirectoryName(dir);
                if (string.IsNullOrWhiteSpace(parent) ||
                    string.Equals(Path.GetFileName(parent), "WindowsApps", StringComparison.OrdinalIgnoreCase))
                {
                    break;
                }

                dir = parent;
            }

            if (manifestDir is null)
            {
                return null;
            }

            var doc = XDocument.Load(Path.Combine(manifestDir, "AppxManifest.xml"));
            var logoRelativePaths = new List<string>();

            foreach (var elem in doc.Descendants())
            {
                if (string.Equals(elem.Name.LocalName, "VisualElements", StringComparison.OrdinalIgnoreCase))
                {
                    var sq44 = elem.Attribute("Square44x44Logo")?.Value;
                    if (!string.IsNullOrWhiteSpace(sq44))
                    {
                        logoRelativePaths.Add(sq44);
                    }

                    var sq150 = elem.Attribute("Square150x150Logo")?.Value;
                    if (!string.IsNullOrWhiteSpace(sq150))
                    {
                        logoRelativePaths.Add(sq150);
                    }
                }
                else if (string.Equals(elem.Name.LocalName, "Logo", StringComparison.OrdinalIgnoreCase) &&
                         !string.IsNullOrWhiteSpace(elem.Value))
                {
                    logoRelativePaths.Add(elem.Value.Trim());
                }
            }

            foreach (var relative in logoRelativePaths)
            {
                var resolvedPath = ResolveAppxAssetPath(manifestDir, relative);
                if (resolvedPath is not null)
                {
                    var loaded = TryLoadImageFile(resolvedPath);
                    if (loaded is not null)
                    {
                        return loaded;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[WindowIconExtractor] AppxManifest lookup failed: {ex.Message}");
        }

        return null;
    }

    private static string? ResolveAppxAssetPath(string manifestDir, string relativeLogoPath)
    {
        var normalized = relativeLogoPath.Replace('/', '\\').TrimStart('\\');
        var exactPath = Path.Combine(manifestDir, normalized);
        if (File.Exists(exactPath))
        {
            return exactPath;
        }

        var assetDir = Path.GetDirectoryName(exactPath);
        if (string.IsNullOrWhiteSpace(assetDir) || !Directory.Exists(assetDir))
        {
            return null;
        }

        var stem = Path.GetFileNameWithoutExtension(exactPath);
        var ext = Path.GetExtension(exactPath);
        if (string.IsNullOrWhiteSpace(ext))
        {
            ext = ".png";
        }

        var matches = Directory.GetFiles(assetDir, $"{stem}.*{ext}", SearchOption.TopDirectoryOnly);
        if (matches.Length == 0)
        {
            return null;
        }

        // Prefer crisp 48/32 unplated targetsize or high-DPI scale assets, avoiding high-contrast variants.
        return matches
            .OrderByDescending(ScoreAppxAssetFileName)
            .FirstOrDefault();
    }

    private static int ScoreAppxAssetFileName(string fullPath)
    {
        var name = Path.GetFileName(fullPath);
        var score = 0;

        if (name.Contains("contrast-", StringComparison.OrdinalIgnoreCase))
        {
            score -= 100;
        }

        if (name.Contains("altform-unplated", StringComparison.OrdinalIgnoreCase))
        {
            score += 40;
        }

        if (name.Contains("targetsize-48", StringComparison.OrdinalIgnoreCase))
        {
            score += 65;
        }
        else if (name.Contains("targetsize-32", StringComparison.OrdinalIgnoreCase))
        {
            score += 60;
        }
        else if (name.Contains("scale-200", StringComparison.OrdinalIgnoreCase))
        {
            score += 55;
        }
        else if (name.Contains("scale-150", StringComparison.OrdinalIgnoreCase))
        {
            score += 50;
        }
        else if (name.Contains("scale-125", StringComparison.OrdinalIgnoreCase))
        {
            score += 45;
        }
        else if (name.Contains("scale-100", StringComparison.OrdinalIgnoreCase))
        {
            score += 40;
        }
        else if (name.Contains("targetsize-24", StringComparison.OrdinalIgnoreCase))
        {
            score += 35;
        }

        return score;
    }

    private static BitmapSource? TryLoadImageFile(string imagePath)
    {
        try
        {
            using var stream = File.OpenRead(imagePath);
            var decoder = BitmapDecoder.Create(
                stream,
                BitmapCreateOptions.DelayCreation,
                BitmapCacheOption.None);

            if (decoder.Frames.Count == 0)
            {
                return null;
            }

            var firstFrame = decoder.Frames[0];
            var nativeWidth = firstFrame.PixelWidth;
            var nativeHeight = firstFrame.PixelHeight;
            if (nativeWidth <= 0 || nativeHeight <= 0)
            {
                return null;
            }

            stream.Position = 0;
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;

            // Only downsample when larger than MaxIconSize; never upscale smaller assets.
            if (nativeWidth > MaxIconSize || nativeHeight > MaxIconSize)
            {
                if (nativeWidth >= nativeHeight)
                {
                    bitmap.DecodePixelWidth = MaxIconSize;
                }
                else
                {
                    bitmap.DecodePixelHeight = MaxIconSize;
                }
            }

            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();

            return IsTransparentBlank(bitmap) ? null : bitmap;
        }
        catch
        {
            return null;
        }
    }

    private static bool IsTransparentBlank(BitmapSource source)
    {
        try
        {
            BitmapSource bgra = source.Format == PixelFormats.Bgra32
                ? source
                : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);

            var width = bgra.PixelWidth;
            var height = bgra.PixelHeight;
            if (width <= 0 || height <= 0)
            {
                return true;
            }

            var stride = width * 4;
            var pixels = new byte[stride * height];
            bgra.CopyPixels(pixels, stride, 0);

            for (var i = 3; i < pixels.Length; i += 4)
            {
                if (pixels[i] != 0)
                {
                    return false;
                }
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string EncodeBitmapSourceToPngBase64(BitmapSource source)
    {
        BitmapSource toEncode = source;
        if (source.PixelWidth > MaxIconSize || source.PixelHeight > MaxIconSize)
        {
            var scale = Math.Min(
                (double)MaxIconSize / Math.Max(1, source.PixelWidth),
                (double)MaxIconSize / Math.Max(1, source.PixelHeight));
            var targetWidth = Math.Max(1, (int)Math.Round(source.PixelWidth * scale));
            var targetHeight = Math.Max(1, (int)Math.Round(source.PixelHeight * scale));
            toEncode = DownsampleHighQuality(source, targetWidth, targetHeight);
        }

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(toEncode));

        using var ms = new MemoryStream();
        encoder.Save(ms);
        return Convert.ToBase64String(ms.ToArray());
    }

    private static BitmapSource DownsampleHighQuality(BitmapSource source, int targetWidth, int targetHeight)
    {
        if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA &&
            Dispatcher.FromThread(Thread.CurrentThread) is not null)
        {
            var visual = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
            using (var dc = visual.RenderOpen())
            {
                dc.DrawImage(source, new Rect(0, 0, targetWidth, targetHeight));
            }

            var rtb = new RenderTargetBitmap(targetWidth, targetHeight, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(visual);
            rtb.Freeze();
            return rtb;
        }

        var scaleX = (double)targetWidth / Math.Max(1, source.PixelWidth);
        var scaleY = (double)targetHeight / Math.Max(1, source.PixelHeight);
        var transformed = new TransformedBitmap(source, new ScaleTransform(scaleX, scaleY));
        transformed.Freeze();
        return transformed;
    }
}
