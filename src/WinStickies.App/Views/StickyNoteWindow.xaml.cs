using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using WinStickies.App.Services;
using WinStickies.Core.Models;
using WinStickies.Core.Services;
using WinStickies.Interop.Windowing;
using MediaColor = System.Windows.Media.Color;
using Path = System.IO.Path;
using WpfButton = System.Windows.Controls.Button;
using WpfClipboard = System.Windows.Clipboard;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;
using WpfMenuItem = System.Windows.Controls.MenuItem;
using WpfOpenFileDialog = Microsoft.Win32.OpenFileDialog;
using WpfPath = System.Windows.Shapes.Path;

namespace WinStickies.App.Views;

public partial class StickyNoteWindow : Window
{
    private const double MinExpandedHeightDip = 136.0;
    private const double ResizeBorderDip = 6.0;

    private readonly StickyNote _note;
    private readonly NoteWindowManager _manager;
    private readonly SharedWebViewEnvironment _webViewEnv;
    private readonly bool _restoreVirtualDesktop;
    private readonly bool _focusEditor;
    private double? _collapsedAtTop;
    private readonly DispatcherTimer _geometrySaveTimer;
    private DispatcherTimer? _revealFallbackTimer;
    private MagneticSnapEngine? _snapEngine;
    private bool _suppressCloseSave;
    private bool _isShutdownClose;
    private bool _isClosing;
    private bool _isClosed;
    private bool _hasFlushedBeforeClose;
    private bool _editorReady;
    private bool _editorRevealed;
    private bool _formatToolbarVisible;
    private bool _geometryDirty;
    private bool _placementPending;
    private bool _customTitleLocked;
    private string? _lastEditorMarkdown;
    private SelectionFormatState? _lastSelectionState;
    private DateTime _morePopupClosedUtc = DateTime.MinValue;

    public StickyNoteWindow(
        StickyNote note,
        NoteWindowManager manager,
        SharedWebViewEnvironment webViewEnv,
        bool restoreVirtualDesktop = false,
        bool focusEditor = false)
    {
        InitializeComponent();
        _note = note;
        _manager = manager;
        _webViewEnv = webViewEnv;
        _restoreVirtualDesktop = restoreVirtualDesktop;
        _focusEditor = focusEditor;

        _geometrySaveTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(350)
        };
        _geometrySaveTimer.Tick += (_, _) => FlushGeometrySave();

        Left = _note.X;
        Top = _note.Y;
        Width = Math.Max(_note.Width, MinWidth);
        if (_note.IsCollapsed)
        {
            MinHeight = WindowShadeHelper.CollapsedHeightDip;
            MaxHeight = WindowShadeHelper.CollapsedHeightDip;
            Height = WindowShadeHelper.CollapsedHeightDip;
        }
        else
        {
            MaxHeight = double.PositiveInfinity;
            MinHeight = MinExpandedHeightDip;
            // Older versions could save the size of the minimized window; fall back to the last real height.
            Height = _note.Height >= MinExpandedHeightDip
                ? _note.Height
                : Math.Max(_note.ExpandedHeight, MinExpandedHeightDip);
        }

        Topmost = _note.AlwaysOnTop;
        // Notes from versions with an opacity slider can hold any value; below 1 they count as translucent.
        SetTranslucent(_note.Opacity < 1.0);

        _customTitleLocked = !MarkdownPreviewHelper.IsAutoDerivedTitle(_note.Title, _note.ContentMarkdown);
        SetDisplayTitle(FormatDisplayTitle(_note.Title, _customTitleLocked));
        PinButton.Opacity = _note.AlwaysOnTop ? 1.0 : 0.45;

        FormatToolbar.InitializeState(_note.FontFamily, _note.FontSize);
        FormatToolbar.FormatCommandRequested += (_, cmd) => PostToEditor(new { type = "format", command = cmd });
        FormatToolbar.TypographyChanged += (_, typo) =>
        {
            if (_isClosing || _isClosed)
            {
                return;
            }

            _note.FontFamily = typo.FontFamily;
            _note.FontSize = typo.FontSize;
            PostToEditor(new { type = "setTypography", fontFamily = _note.FontFamily, fontSize = _note.FontSize });
            _manager.SaveNote(_note);
        };
        FormatToolbar.TextColorRequested += (_, color) => PostToEditor(new { type = "setTextColor", color });
        FormatToolbar.HighlightColorRequested += (_, color) => PostToEditor(new { type = "setHighlightColor", color });
        ApplyTheme(_note.ColorTheme);
        _webViewEnv.ApplyWebViewBackground(EditorWebView, _note.ColorTheme);
        ApplyCollapsedVisibility();

        _manager.LastExternalContextChanged += OnLastExternalContextChanged;

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        LocationChanged += (_, _) => ScheduleGeometrySave();
        SizeChanged += (_, _) => ScheduleGeometrySave();
        StateChanged += OnStateChanged;
        Activated += (_, _) =>
        {
            _manager.NotifyNoteActivated(_note.Id);
            CaptureVirtualDesktop();
        };
        Closing += OnClosing;
        Closed += OnClosed;
    }

    public void UpdateSnapThreshold(int thresholdDip)
    {
        if (_snapEngine is not null)
        {
            _snapEngine.SnapThresholdDip = thresholdDip;
        }
    }

    public void ApplyExternalColorChange(string colorTheme)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(() => ApplyExternalColorChange(colorTheme));
            return;
        }

        _note.ColorTheme = colorTheme;
        ApplyTheme(colorTheme);
    }

    public void SyncExternalSource(IReadOnlyList<NoteContextLink> links)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(() => SyncExternalSource(links));
            return;
        }

        if (!ReferenceEquals(_note.ContextLinks, links))
        {
            _note.ContextLinks.Clear();
            _note.ContextLinks.AddRange(links);
        }

        UpdateSourceUi();
    }

    public void SyncExternalContent(string title, string markdown)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(() => SyncExternalContent(title, markdown));
            return;
        }

        _note.Title = title;
        _note.ContentMarkdown = markdown;
        _customTitleLocked = !MarkdownPreviewHelper.IsAutoDerivedTitle(title, markdown);
        SetDisplayTitle(FormatDisplayTitle(title, _customTitleLocked));

        if (_editorReady && !string.Equals(_lastEditorMarkdown, markdown, StringComparison.Ordinal))
        {
            _lastEditorMarkdown = markdown;
            PostToEditor(new
            {
                type = "load",
                noteId = _note.Id,
                markdown = _note.ContentMarkdown,
                theme = _note.ColorTheme,
                fontFamily = _note.FontFamily,
                fontSize = _note.FontSize
            });
        }
    }

    public void SyncExternalTypography(string fontFamily, double fontSize)
    {
        if (string.Equals(_note.FontFamily, fontFamily, StringComparison.Ordinal) &&
            Math.Abs(_note.FontSize - fontSize) < 0.01)
        {
            return;
        }

        _note.FontFamily = fontFamily;
        _note.FontSize = fontSize;
        FormatToolbar.InitializeState(_note.FontFamily, _note.FontSize);
        PostToEditor(new { type = "setTypography", fontFamily = _note.FontFamily, fontSize = _note.FontSize });
    }

    /// <summary>
    /// Keeps the title bar text and the native window title (taskbar, Alt+Tab) in sync.
    /// </summary>
    private void SetDisplayTitle(string title)
    {
        TitleText.Text = title;
        Title = title;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        NativeWindowFrame.Attach(this, new TitleBarActions
        {
            DoubleClick = ToggleCollapse,
            RightClick = _ => OpenNoteContextMenu()
        });
        DwmHelper.ApplyRoundedCorners(this, smallRadius: false);
        ApplyFrameTheme();
        WindowOpacityHelper.Apply(this, _note.Opacity);

        var hasPlacement = RestorePlacement(opening: true);
        _note.X = Left;
        _note.Y = Top;

        _snapEngine = new MagneticSnapEngine(this, _manager.GetOpenNoteWindows, snapThresholdPx: _manager.SnapThresholdDip);
        _snapEngine.Attach();

        if (_restoreVirtualDesktop && !string.IsNullOrWhiteSpace(_note.VirtualDesktopId))
        {
            VirtualDesktopHelper.TryMoveWindowToDesktop(this, _note.VirtualDesktopId);
        }
        else
        {
            CaptureVirtualDesktop();
        }

        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (_isClosing || _isClosed)
            {
                return;
            }

            if (hasPlacement)
            {
                // WPF positions the window again when showing it, in units that are not exact across display scalings.
                RestorePlacement();
            }

            RecordPlacement();
        });
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            _revealFallbackTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(1200)
            };
            _revealFallbackTimer.Tick += (_, _) => RevealEditor();
            _revealFallbackTimer.Start();

            await _webViewEnv.InitializeWebViewAsync(EditorWebView, _note.ColorTheme, compact: false);

            if (_isClosing || _isClosed)
            {
                try
                {
                    EditorWebView.Dispose();
                }
                catch
                {
                }

                return;
            }

            if (EditorWebView.CoreWebView2 is not null)
            {
                EditorWebView.CoreWebView2.WebMessageReceived += OnWebMessageReceived;
                EditorWebView.CoreWebView2.NavigationCompleted += OnNavigationCompleted;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[StickyNoteWindow] WebView2 init failed: {ex.Message}");
            RevealEditor();
        }
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (!e.IsSuccess)
        {
            RevealEditor();
        }
    }

    private void RevealEditor()
    {
        _revealFallbackTimer?.Stop();
        if (_editorRevealed)
        {
            return;
        }

        _editorRevealed = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() =>
        {
            EditorWebView.Visibility = _note.IsCollapsed ? Visibility.Collapsed : Visibility.Visible;

            // The editor is created while hidden, and WPF does not send its size to a hidden HwndHost. Showing it
            // does not trigger a layout pass, so WebView2 could keep its default size and the note looked empty.
            EditorWebView.UpdateWindowPos();

            if (_focusEditor && !_note.IsCollapsed && !_isClosing && !_isClosed)
            {
                EditorWebView.Focus();
                PostToEditor(new { type = "focus" });
            }
        }));
    }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (_isClosing || _isClosed)
        {
            return;
        }

        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            if (!doc.RootElement.TryGetProperty("type", out var typeProp))
            {
                return;
            }

            var type = typeProp.GetString();
            switch (type)
            {
                case "ready":
                    _editorReady = true;
                    SendLoadPayload();
                    RevealEditor();
                    break;

                case "contentChanged":
                    if (!MatchesNoteIdIfPresent(doc.RootElement))
                    {
                        break;
                    }

                    if (doc.RootElement.TryGetProperty("markdown", out var mdProp))
                    {
                        var md = mdProp.GetString() ?? string.Empty;
                        ApplyEditorContentChange(md);
                    }
                    break;

                case "selectionState":
                    var root = doc.RootElement;
                    var state = new SelectionFormatState(
                        Bold: GetBool(root, "bold"),
                        Italic: GetBool(root, "italic"),
                        Underline: GetBool(root, "underline"),
                        Strike: GetBool(root, "strike"),
                        Highlight: GetBool(root, "highlight"),
                        BulletList: GetBool(root, "bulletList"),
                        OrderedList: GetBool(root, "orderedList"),
                        TaskList: GetBool(root, "taskList"),
                        Heading1: GetBool(root, "heading1"),
                        Heading2: GetBool(root, "heading2"),
                        CodeBlock: GetBool(root, "codeBlock"),
                        TextColor: root.TryGetProperty("textColor", out var cProp) ? cProp.GetString() ?? string.Empty : string.Empty,
                        Heading3: GetBool(root, "heading3"),
                        Blockquote: GetBool(root, "blockquote"),
                        Link: GetBool(root, "link"),
                        TextAlign: root.TryGetProperty("textAlign", out var aProp) ? aProp.GetString() ?? "left" : "left",
                        LineSpacing: root.TryGetProperty("lineSpacing", out var sProp) ? sProp.GetString() ?? "1.5" : "1.5",
                        MathBlock: GetBool(root, "mathBlock"));
                    _lastSelectionState = state;
                    FormatToolbar.UpdateSelectionState(state);
                    UpdateBottomBarActiveStates(state);
                    break;

                case "saveImageDataUrl":
                    if (!MatchesNoteIdIfPresent(doc.RootElement))
                    {
                        break;
                    }

                    var dataUrl = doc.RootElement.TryGetProperty("dataUrl", out var dProp) ? dProp.GetString() : null;
                    var mime = doc.RootElement.TryGetProperty("mimeType", out var mProp)
                        ? mProp.GetString() ?? "image/png"
                        : "image/png";
                    if (!string.IsNullOrWhiteSpace(dataUrl))
                    {
                        SaveAndInsertDataUrlImage(dataUrl, mime);
                    }
                    break;

                case "openExternalUrl":
                    if (doc.RootElement.TryGetProperty("url", out var urlProp))
                    {
                        TryOpenExternalUrl(urlProp.GetString());
                    }
                    break;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[StickyNoteWindow] Bridge message error: {ex.Message}");
        }
    }

    private bool MatchesNoteIdIfPresent(JsonElement root)
    {
        if (!root.TryGetProperty("noteId", out var idProp) || idProp.ValueKind != JsonValueKind.String)
        {
            return true;
        }

        var messageNoteId = idProp.GetString();
        return string.IsNullOrWhiteSpace(messageNoteId) ||
               string.Equals(messageNoteId, _note.Id, StringComparison.Ordinal);
    }

    private void ApplyEditorContentChange(string md)
    {
        if (_suppressCloseSave || _isClosing || _isClosed)
        {
            return;
        }

        _lastEditorMarkdown = md;
        _note.ContentMarkdown = md;
        if (!_customTitleLocked)
        {
            _note.Title = MarkdownPreviewHelper.DeriveTitle(md);
            SetDisplayTitle(_note.Title);
        }

        _manager.SaveNoteContent(_note);
    }

    private static void TryOpenExternalUrl(string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            return;
        }

        if (!Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var uri))
        {
            return;
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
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
            System.Diagnostics.Debug.WriteLine($"[StickyNoteWindow] Open external URL failed: {ex.Message}");
        }
    }

    private async Task FlushEditorAsync(int timeoutMs = 200)
    {
        if (!_editorReady || _isClosing || _isClosed || _suppressCloseSave || EditorWebView.CoreWebView2 is null)
        {
            return;
        }

        try
        {
            var scriptTask = EditorWebView.CoreWebView2.ExecuteScriptAsync(
                $"window.flushEditor ? window.flushEditor({JsonSerializer.Serialize(_note.Id)}) : null");
            var completed = await Task.WhenAny(scriptTask, Task.Delay(timeoutMs));
            if (completed != scriptTask || _isClosing || _isClosed || _suppressCloseSave)
            {
                return;
            }

            var json = await scriptTask;
            if (string.IsNullOrWhiteSpace(json) || string.Equals(json, "null", StringComparison.Ordinal))
            {
                return;
            }

            var flushedMd = JsonSerializer.Deserialize<string>(json);
            if (flushedMd is not null && !string.Equals(_note.ContentMarkdown, flushedMd, StringComparison.Ordinal))
            {
                ApplyEditorContentChange(flushedMd);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[StickyNoteWindow] FlushEditorAsync failed: {ex.Message}");
        }
    }

    private void UpdateBottomBarActiveStates(SelectionFormatState state)
    {
        FormatButtonState.SetIsActive(BottomBoldButton, state.Bold);
        FormatButtonState.SetIsActive(BottomItalicButton, state.Italic);
        FormatButtonState.SetIsActive(BottomUnderlineButton, state.Underline);
        FormatButtonState.SetIsActive(BottomStrikeButton, state.Strike);
        FormatButtonState.SetIsActive(BottomBulletButton, state.BulletList);
        FormatButtonState.SetIsActive(BottomTaskButton, state.TaskList);
        FormatButtonState.SetIsActive(BottomLinkButton, state.Link);
    }

    private void SaveAndInsertDataUrlImage(string dataUrl, string mime)
    {
        var saved = _webViewEnv.SaveDataUrlImageWithMetadata(dataUrl, mime);
        _manager.RegisterAttachment(new NoteAttachment
        {
            NoteId = _note.Id,
            RelativePath = saved.RelativePath,
            MimeType = saved.MimeType,
            SizeBytes = saved.SizeBytes
        });
        PostToEditor(new { type = "insertImage", src = saved.VirtualUrl });
    }

    private static bool GetBool(JsonElement root, string name) =>
        root.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.True;

    private void SendLoadPayload()
    {
        _lastEditorMarkdown = _note.ContentMarkdown;
        PostToEditor(new
        {
            type = "load",
            noteId = _note.Id,
            markdown = _note.ContentMarkdown,
            theme = _note.ColorTheme,
            focus = _focusEditor
        });
        PostToEditor(new
        {
            type = "setTypography",
            fontFamily = _note.FontFamily,
            fontSize = _note.FontSize
        });
    }

    private void PostToEditor(object payload)
    {
        if (!_editorReady || _isClosing || _isClosed || EditorWebView.CoreWebView2 is null)
        {
            return;
        }

        var json = JsonSerializer.Serialize(payload);
        EditorWebView.CoreWebView2.PostWebMessageAsJson(json);
    }

    public void ToggleCollapse()
    {
        if (!_note.IsCollapsed && Height > WindowShadeHelper.CollapsedHeightDip + 8)
        {
            _note.ExpandedHeight = Height;
        }

        _note.IsCollapsed = !_note.IsCollapsed;

        // Set Height while both limits still allow it, and tighten the limit last. Raising MinHeight first
        // makes WPF grow the window to that minimum and raise SizeChanged synchronously, and the geometry
        // snapshot would then overwrite ExpandedHeight before it is restored.
        if (_note.IsCollapsed)
        {
            _collapsedAtTop = Top;
            MinHeight = WindowShadeHelper.CollapsedHeightDip;
            Height = WindowShadeHelper.CollapsedHeightDip;
            MaxHeight = WindowShadeHelper.CollapsedHeightDip;
        }
        else
        {
            MaxHeight = double.PositiveInfinity;
            Height = Math.Max(_note.ExpandedHeight, MinExpandedHeightDip);
            MinHeight = MinExpandedHeightDip;
            KeepExpandedNoteOnScreen();
        }

        _note.Height = Height;
        ApplyCollapsedVisibility();
        _manager.SaveNoteWindowState(_note, notifyCatalog: false);
    }

    /// <summary>
    /// A note dragged near the bottom edge while collapsed would unfold off-screen, so it is moved up
    /// just enough to fit. A note that has not moved since it was collapsed keeps its exact position.
    /// </summary>
    private void KeepExpandedNoteOnScreen()
    {
        if (_collapsedAtTop is { } collapsedTop && Math.Abs(collapsedTop - Top) < 0.5)
        {
            return;
        }

        var safeRect = MonitorBoundsHelper.EnsureVisibleOnMonitor(this, Left, Top, Width, Height);
        if (safeRect.Top < Top)
        {
            Top = safeRect.Top;
        }
    }

    private void ApplyCollapsedVisibility()
    {
        // A collapsed note has a fixed height, so its whole strip drags the note instead of trying to resize it.
        WindowChrome.GetWindowChrome(this).ResizeBorderThickness = _note.IsCollapsed
            ? new Thickness(ResizeBorderDip, 0, ResizeBorderDip, 0)
            : new Thickness(ResizeBorderDip);

        EditorContainer.Visibility = _note.IsCollapsed ? Visibility.Collapsed : Visibility.Visible;
        BottomFormatBar.Visibility = _note.IsCollapsed ? Visibility.Collapsed : Visibility.Visible;
        FormatToolbar.Visibility = (!_note.IsCollapsed && _formatToolbarVisible)
            ? Visibility.Visible
            : Visibility.Collapsed;
        SourceBar.Visibility = (!_note.IsCollapsed && _note.ContextLinks.Count > 0)
            ? Visibility.Visible
            : Visibility.Collapsed;

        if (_note.IsCollapsed)
        {
            EditorWebView.Visibility = Visibility.Collapsed;
        }
        else if (_editorRevealed)
        {
            EditorWebView.Visibility = Visibility.Visible;
        }
    }

    private void ApplyTheme(string themeKey)
    {
        var palette = NoteThemePalette.Get(themeKey);
        _note.ColorTheme = palette.Key;

        // The shared light or dark brushes go first; the ones tuned for this note replace them below.
        FluentThemeResources.Apply(this, palette.IsDark);
        FluentThemeResources.Apply(NoteContextMenu, palette.IsDark);

        TitleBar.Background = palette.HeaderBrush;
        SourceBar.Background = palette.BodyBrush;
        EditorContainer.Background = palette.BodyBrush;
        BottomFormatBar.Background = palette.BodyBrush;
        Background = palette.BodyBrush;
        RootBorder.Background = palette.BodyBrush;
        TitleText.Foreground = palette.MutedForegroundBrush;
        TitleEditBox.Foreground = palette.ForegroundBrush;
        TitleEditBox.CaretBrush = palette.ForegroundBrush;

        // Top bar icons
        Resources["CaptionForegroundBrush"] = palette.ForegroundBrush;
        NewNoteButton.Foreground = palette.ForegroundBrush;
        LinkContextButton.Foreground = palette.ForegroundBrush;
        PinButton.Foreground = palette.ForegroundBrush;
        MoreMenuButton.Foreground = palette.ForegroundBrush;

        // Bottom bar icons
        BottomBoldButton.Foreground = palette.ForegroundBrush;
        BottomItalicButton.Foreground = palette.ForegroundBrush;
        BottomUnderlineButton.Foreground = palette.ForegroundBrush;
        BottomStrikeButton.Foreground = palette.ForegroundBrush;
        BottomBulletButton.Foreground = palette.ForegroundBrush;
        BottomTaskButton.Foreground = palette.ForegroundBrush;
        BottomImageButton.Foreground = palette.ForegroundBrush;
        BottomLinkButton.Foreground = palette.ForegroundBrush;
        FormatToggleButton.Foreground = _formatToolbarVisible
            ? palette.ForegroundBrush
            : palette.MutedForegroundBrush;

        // Source pill theme brushes
        SourcePrefixText.Foreground = palette.MutedForegroundBrush;
        RemoveSourceButton.Foreground = palette.MutedForegroundBrush;
        Resources["SourcePillBgBrush"] = palette.SourcePillBrush;
        Resources["SourcePillHoverBgBrush"] = palette.SourcePillHoverBrush;

        FormatToolbar.ApplyThemeBrushes(palette.HeaderBrush, palette.BorderBrush, palette.ForegroundBrush, palette.IsDark);

        LinkActiveDot.Fill = FreezeBrush(palette.IsDark
            ? MediaColor.FromRgb(0x60, 0xCD, 0xFF)
            : MediaColor.FromRgb(0x00, 0x67, 0xC0));

        Resources["TitleBarHoverBrush"] = FreezeBrush(palette.IsDark
            ? MediaColor.FromArgb(0x26, 0xFF, 0xFF, 0xFF)
            : MediaColor.FromArgb(0x16, 0x00, 0x00, 0x00));
        Resources["TitleBarPressedBrush"] = FreezeBrush(palette.IsDark
            ? MediaColor.FromArgb(0x38, 0xFF, 0xFF, 0xFF)
            : MediaColor.FromArgb(0x26, 0x00, 0x00, 0x00));
        Resources["NoteActiveFmtBrush"] = FreezeBrush(palette.IsDark
            ? MediaColor.FromArgb(0x44, 0x60, 0xCD, 0xFF)
            : MediaColor.FromArgb(0x30, 0x00, 0x67, 0xC0));
        Resources["NoteActiveFmtHoverBrush"] = FreezeBrush(palette.IsDark
            ? MediaColor.FromArgb(0x58, 0x60, 0xCD, 0xFF)
            : MediaColor.FromArgb(0x42, 0x00, 0x67, 0xC0));
        Resources["NoteActiveFmtBorderBrush"] = FreezeBrush(palette.IsDark
            ? MediaColor.FromArgb(0xAA, 0x60, 0xCD, 0xFF)
            : MediaColor.FromArgb(0x99, 0x00, 0x67, 0xC0));
        Resources["NoteBarDividerBrush"] = FreezeBrush(palette.IsDark
            ? MediaColor.FromArgb(0x1F, 0xFF, 0xFF, 0xFF)
            : MediaColor.FromArgb(0x16, 0x00, 0x00, 0x00));

        if (_lastSelectionState is not null)
        {
            UpdateBottomBarActiveStates(_lastSelectionState);
        }

        _webViewEnv.ApplyWebViewBackground(EditorWebView, palette.Key);
        ApplyFrameTheme();

        UpdateSourceUi();
        RefreshMoreMenuTheme(palette);
        PostToEditor(new { type = "setTheme", theme = palette.Key });
    }

    /// <summary>Colours the frame Windows draws around the note with the border of its theme.</summary>
    private void ApplyFrameTheme()
    {
        var palette = NoteThemePalette.Get(_note.ColorTheme);
        DwmHelper.ApplyImmersiveDarkMode(this, palette.IsDark);
        DwmHelper.SetBorderColor(this, palette.BorderBrush.Color);
    }

    private void RefreshMoreMenuTheme(NoteThemeColors activePalette)
    {
        var isDarkFlyout = activePalette.IsDark;
        var textBrush = FreezeBrush(isDarkFlyout
            ? MediaColor.FromRgb(0xF3, 0xF4, 0xF6)
            : MediaColor.FromRgb(0x1B, 0x1B, 0x1B));
        var dividerBrush = FreezeBrush(isDarkFlyout
            ? MediaColor.FromRgb(0x3F, 0x42, 0x4C)
            : MediaColor.FromRgb(0xE5, 0xE7, 0xEB));

        MoreMenuHeaderDummy.Foreground = textBrush;
        PopupDivider1.Background = dividerBrush;
        PopupDivider2.Background = dividerBrush;
        PopupCollapseLabel.Text = _note.IsCollapsed ? "Expand note" : "Collapse note";

        MoreMenuSurface.SurfaceBrush = FreezeBrush(isDarkFlyout
            ? MediaColor.FromRgb(0x2C, 0x2E, 0x34)
            : MediaColor.FromRgb(0xFF, 0xFF, 0xFF));
        MoreMenuSurface.BorderBrush = FreezeBrush(isDarkFlyout
            ? MediaColor.FromRgb(0x43, 0x46, 0x50)
            : MediaColor.FromRgb(0xD8, 0xDC, 0xE3));

        Resources["PopupHoverBrush"] = FreezeBrush(isDarkFlyout
            ? MediaColor.FromArgb(0x1E, 0xFF, 0xFF, 0xFF)
            : MediaColor.FromArgb(0x0E, 0x00, 0x00, 0x00));
        Resources["PopupPressedBrush"] = FreezeBrush(isDarkFlyout
            ? MediaColor.FromArgb(0x30, 0xFF, 0xFF, 0xFF)
            : MediaColor.FromArgb(0x1A, 0x00, 0x00, 0x00));

        // Rebuild the signature Microsoft Sticky Notes color swatch strip across the top of the menu
        ColorSwatchesBar.Children.Clear();
        var swatchStyle = (Style)FindResource("ColorBlockSwatchButtonStyle");

        foreach (var theme in NoteThemePalette.All)
        {
            var isCurrent = string.Equals(theme.Key, activePalette.Key, StringComparison.OrdinalIgnoreCase);
            var btn = new WpfButton
            {
                Style = swatchStyle,
                Background = theme.SwatchBrush,
                Tag = theme.Key
            };
            AutomationProperties.SetName(btn, theme.DisplayName);

            if (isCurrent)
            {
                var check = new WpfPath
                {
                    Data = Geometry.Parse("M1,5.5 L4,8.5 L10,2"),
                    Stroke = theme.ForegroundBrush,
                    StrokeThickness = 1.75,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round,
                    Width = 12,
                    Height = 12,
                    Stretch = Stretch.Uniform
                };
                btn.Content = check;
            }

            btn.Click += ColorOption_Click;
            ColorSwatchesBar.Children.Add(btn);
        }
    }

    private void OnLastExternalContextChanged(object? sender, ActiveContext context)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(UpdateLinkContextButtonUi);
            return;
        }

        UpdateLinkContextButtonUi();
    }

    private void UpdateSourceUi()
    {
        var palette = NoteThemePalette.Get(_note.ColorTheme);
        var source = _note.ContextLinks.FirstOrDefault();

        UpdateLinkContextButtonUi();

        if (source is null)
        {
            SourceBar.Visibility = Visibility.Collapsed;
            SourceIconImage.Source = null;
            SourceIconImage.Visibility = Visibility.Collapsed;
            SourceTitleText.Text = string.Empty;
            SourceLinkButton.ToolTip = null;
            return;
        }

        SourceBar.Visibility = _note.IsCollapsed ? Visibility.Collapsed : Visibility.Visible;

        var icon = SourceIconHelper.DecodeIcon(source.IconBase64);
        SourceIconImage.Source = icon;
        SourceIconImage.Visibility = icon is not null ? Visibility.Visible : Visibility.Collapsed;

        var displayText = SourceIconHelper.GetSourceDisplayText(source);
        SourceTitleText.Text = displayText;

        if (SourceIconHelper.IsWebUrl(source))
        {
            SourceTitleText.TextDecorations = TextDecorations.Underline;
            SourceLinkButton.Cursor = System.Windows.Input.Cursors.Hand;
            Resources["SourceLinkActiveBrush"] = palette.SourceLinkBrush;
            Resources["SourceLinkActiveHoverBrush"] = palette.SourceLinkHoverBrush;
            SourceLinkButton.ToolTip = string.Equals(displayText, source.MatchValue, StringComparison.OrdinalIgnoreCase)
                ? source.MatchValue
                : $"{displayText}\n{source.MatchValue}";
        }
        else
        {
            SourceTitleText.TextDecorations = null;
            SourceLinkButton.Cursor = null;
            Resources["SourceLinkActiveBrush"] = palette.ForegroundBrush;
            Resources["SourceLinkActiveHoverBrush"] = palette.MutedForegroundBrush;
            SourceLinkButton.ToolTip = !string.IsNullOrWhiteSpace(source.MatchValue) &&
                                       !string.Equals(displayText, source.MatchValue, StringComparison.OrdinalIgnoreCase)
                ? $"{displayText}\n{source.MatchValue}"
                : displayText;
        }
    }

    private void UpdateLinkContextButtonUi()
    {
        var existing = _note.ContextLinks.FirstOrDefault();
        var hasLinks = existing is not null;
        LinkContextButton.Opacity = hasLinks ? 1.0 : 0.62;
        LinkActiveDot.Visibility = hasLinks ? Visibility.Visible : Visibility.Collapsed;

        var ctx = _manager.LastExternalContext;
        if (ctx.IsEmpty)
        {
            LinkContextButton.ToolTip = existing is not null
                ? $"Linked source: {SourceIconHelper.GetSourceDisplayText(existing)}"
                : "No active app detected";
            return;
        }

        var candidate = ContextMatcher.BuildSourceLink(_note.Id, ctx);
        var targetName = SourceIconHelper.GetSourceDisplayText(candidate);

        if (existing is not null && IsSameSource(existing, candidate))
        {
            LinkContextButton.ToolTip = $"Linked source: {targetName} (click to unlink)";
        }
        else
        {
            LinkContextButton.ToolTip = $"Link to {targetName}";
        }
    }

    private static bool IsSameSource(NoteContextLink existing, NoteContextLink candidate)
    {
        if (existing.LinkType != candidate.LinkType)
        {
            return false;
        }

        var a = existing.MatchValue.Trim();
        var b = candidate.MatchValue.Trim();

        if (existing.LinkType == ContextLinkType.Url)
        {
            a = a.TrimEnd('/');
            b = b.TrimEnd('/');
        }

        return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }

    private void SourceLinkButton_Click(object sender, RoutedEventArgs e)
    {
        var source = _note.ContextLinks.FirstOrDefault();
        if (source is not null)
        {
            SourceIconHelper.TryActivateSource(source);
        }
    }

    private void RemoveSourceButton_Click(object sender, RoutedEventArgs e)
    {
        _manager.ClearNoteSource(_note);
        UpdateSourceUi();
    }

    private void NewNoteButton_Click(object sender, RoutedEventArgs e) =>
        _manager.CreateNewNote(_note.ColorTheme);

    private void FormatToggleButton_Click(object sender, RoutedEventArgs e) =>
        ToggleAdvancedFormatToolbar();

    private void ToggleAdvancedFormatToolbar()
    {
        if (_note.IsCollapsed)
        {
            ToggleCollapse();
        }

        _formatToolbarVisible = !_formatToolbarVisible;
        FormatToolbar.Visibility = _formatToolbarVisible ? Visibility.Visible : Visibility.Collapsed;
        var palette = NoteThemePalette.Get(_note.ColorTheme);
        FormatToggleButton.Foreground = _formatToolbarVisible
            ? palette.ForegroundBrush
            : palette.MutedForegroundBrush;
        FormatButtonState.SetIsActive(FormatToggleButton, _formatToolbarVisible);
    }

    private void BottomFormatButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton { Tag: string cmd })
        {
            PostToEditor(new { type = "format", command = cmd });
        }
    }

    private void MoreMenuButton_Click(object sender, RoutedEventArgs e)
    {
        if (MoreMenuPopup.IsOpen)
        {
            MoreMenuPopup.IsOpen = false;
            return;
        }

        if ((DateTime.UtcNow - _morePopupClosedUtc).TotalMilliseconds < 180)
        {
            return;
        }

        RefreshMoreMenuTheme(NoteThemePalette.Get(_note.ColorTheme));
        MoreMenuPopup.IsOpen = true;
    }

    private void MoreMenuPopup_Closed(object? sender, EventArgs e)
    {
        _morePopupClosedUtc = DateTime.UtcNow;
    }

    private void ColorOption_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton { Tag: string themeKey })
        {
            _manager.UpdateNoteColor(_note, themeKey);
        }

        MoreMenuPopup.IsOpen = false;
    }

    private void LinkContextButton_Click(object sender, RoutedEventArgs e)
    {
        MoreMenuPopup.IsOpen = false;
        _manager.RefreshLastExternalContextIfEmpty();

        var ctx = _manager.LastExternalContext;
        if (ctx.IsEmpty)
        {
            UpdateSourceUi();
            return;
        }

        var existing = _note.ContextLinks.FirstOrDefault();
        var candidate = ContextMatcher.BuildSourceLink(_note.Id, ctx);

        if (existing is not null && _note.ContextLinks.Count == 1 && IsSameSource(existing, candidate))
        {
            _manager.ClearNoteSource(_note);
        }
        else
        {
            _manager.LinkNoteToCurrentContext(_note);
        }

        UpdateSourceUi();
    }

    private void Window_PreviewKeyDown(object sender, WpfKeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (MoreMenuPopup.IsOpen)
            {
                MoreMenuPopup.IsOpen = false;
                e.Handled = true;
            }
            else if (TitleEditBox.Visibility == Visibility.Visible)
            {
                CancelInlineTitleEdit();
                e.Handled = true;
            }
        }
    }

    private void PinButton_Click(object sender, RoutedEventArgs e) => ToggleAlwaysOnTop();

    private void ToggleAlwaysOnTop()
    {
        _note.AlwaysOnTop = !_note.AlwaysOnTop;
        Topmost = _note.AlwaysOnTop;
        PinButton.Opacity = _note.AlwaysOnTop ? 1.0 : 0.45;
        _manager.SaveNoteWindowState(_note, notifyCatalog: false);
    }

    private void SetTranslucent(bool translucent)
    {
        _note.Opacity = translucent ? WindowOpacityHelper.TranslucentOpacity : 1.0;
        WindowOpacityHelper.Apply(this, _note.Opacity);
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
    {
        MoreMenuPopup.IsOpen = false;
        WindowState = WindowState.Minimized;
    }

    private async void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isClosing || _isClosed || _hasFlushedBeforeClose)
        {
            return;
        }

        _hasFlushedBeforeClose = true;
        await FlushEditorAsync();
        if (!_isClosing && !_isClosed)
        {
            Close();
        }
    }

    // --- Popup Menu Actions ---

    private void OpenHubFromPopup_Click(object sender, RoutedEventArgs e)
    {
        MoreMenuPopup.IsOpen = false;
        _manager.RequestShowHub();
    }

    private void RenameFromPopup_Click(object sender, RoutedEventArgs e)
    {
        MoreMenuPopup.IsOpen = false;
        BeginInlineTitleEdit();
    }

    private void CollapseFromPopup_Click(object sender, RoutedEventArgs e)
    {
        MoreMenuPopup.IsOpen = false;
        ToggleCollapse();
    }

    private void ToggleAdvancedFormatFromPopup_Click(object sender, RoutedEventArgs e)
    {
        MoreMenuPopup.IsOpen = false;
        ToggleAdvancedFormatToolbar();
    }

    private async void DuplicateFromPopup_Click(object sender, RoutedEventArgs e)
    {
        MoreMenuPopup.IsOpen = false;
        await FlushEditorAsync();
        if (!_isClosing && !_isClosed)
        {
            _manager.DuplicateNote(_note);
        }
    }

    private async void ExportFromPopup_Click(object sender, RoutedEventArgs e)
    {
        MoreMenuPopup.IsOpen = false;
        await FlushEditorAsync();
        if (!_isClosing && !_isClosed)
        {
            NoteExportHelper.ExportWithDialog(_note, this);
        }
    }

    private async void ArchiveFromPopup_Click(object sender, RoutedEventArgs e)
    {
        MoreMenuPopup.IsOpen = false;
        await FlushEditorAsync();
        if (!_isClosing && !_isClosed)
        {
            _manager.SetArchived(_note, isArchived: true);
        }
    }

    private void DeleteFromPopup_Click(object sender, RoutedEventArgs e)
    {
        MoreMenuPopup.IsOpen = false;
        ConfirmAndDeleteNote();
    }

    // --- Context Menu Actions ---

    private void OpenNoteContextMenu()
    {
        NoteContextMenu.PlacementTarget = TitleBar;
        NoteContextMenu.Placement = PlacementMode.MousePoint;
        NoteContextMenu.IsOpen = true;
    }

    private void NoteContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        CollapseMenuItem.Header = _note.IsCollapsed ? "Expand note" : "Collapse note";
        AlwaysOnTopMenuItem.IsChecked = _note.AlwaysOnTop;
        TranslucentMenuItem.IsChecked = _note.Opacity < 1.0;
    }

    private void OpenHubMenu_Click(object sender, RoutedEventArgs e) => _manager.RequestShowHub();

    private void RenameTitleMenu_Click(object sender, RoutedEventArgs e) => BeginInlineTitleEdit();

    private void BeginInlineTitleEdit()
    {
        TitleEditBox.Text = _note.Title;
        TitleText.Visibility = Visibility.Collapsed;
        TitleEditBox.Visibility = Visibility.Visible;
        TitleEditBox.Focus();
        TitleEditBox.SelectAll();
    }

    private void CommitInlineTitleEdit()
    {
        if (TitleEditBox.Visibility != Visibility.Visible)
        {
            return;
        }

        var trimmed = TitleEditBox.Text.Trim();
        if (!string.IsNullOrWhiteSpace(trimmed))
        {
            _note.Title = trimmed.Length > 64 ? trimmed[..64] : trimmed;
            SetDisplayTitle(_note.Title);
            _customTitleLocked = true;
            _manager.SaveNoteContent(_note);
        }

        TitleEditBox.Visibility = Visibility.Collapsed;
        TitleText.Visibility = Visibility.Visible;
    }

    private void CancelInlineTitleEdit()
    {
        TitleEditBox.Visibility = Visibility.Collapsed;
        TitleText.Visibility = Visibility.Visible;
    }

    private void TitleEditBox_KeyDown(object sender, WpfKeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitInlineTitleEdit();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            CancelInlineTitleEdit();
            e.Handled = true;
        }
    }

    private void TitleEditBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        CommitInlineTitleEdit();
    }

    private void PastePlainTextMenu_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (WpfClipboard.ContainsText())
            {
                var plain = WpfClipboard.GetText();
                if (!string.IsNullOrEmpty(plain))
                {
                    PostToEditor(new { type = "pastePlainText", text = plain });
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[StickyNoteWindow] Clipboard read failed: {ex.Message}");
        }
    }

    private async void InsertLinkMenu_Click(object sender, RoutedEventArgs e) =>
        await OpenInsertLinkDialogAsync();

    private async Task OpenInsertLinkDialogAsync()
    {
        string? initialHref = null;
        string? initialText = null;

        if (_editorReady && !_isClosing && !_isClosed && EditorWebView.CoreWebView2 is not null)
        {
            try
            {
                var json = await EditorWebView.CoreWebView2.ExecuteScriptAsync(
                    "window.getLinkContext ? window.getLinkContext() : null");
                if (!string.IsNullOrWhiteSpace(json) && !string.Equals(json, "null", StringComparison.Ordinal))
                {
                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.ValueKind == JsonValueKind.Object)
                    {
                        if (doc.RootElement.TryGetProperty("href", out var hrefProp) &&
                            hrefProp.ValueKind == JsonValueKind.String)
                        {
                            initialHref = hrefProp.GetString();
                        }

                        if (doc.RootElement.TryGetProperty("text", out var textProp) &&
                            textProp.ValueKind == JsonValueKind.String)
                        {
                            initialText = textProp.GetString();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[StickyNoteWindow] getLinkContext failed: {ex.Message}");
            }
        }

        if (_isClosing || _isClosed)
        {
            return;
        }

        var palette = NoteThemePalette.Get(_note.ColorTheme);
        var dialog = new InsertLinkDialog(palette.IsDark, initialHref, initialText)
        {
            Owner = this
        };

        if (dialog.ShowDialog() == true)
        {
            PostToEditor(new
            {
                type = "insertLink",
                url = dialog.ResultUrl,
                text = dialog.ResultText
            });
        }
    }

    private void InsertImageMenu_Click(object sender, RoutedEventArgs e) => InsertImageFromFile();

    private void InsertImageFromFile()
    {
        var dlg = new WpfOpenFileDialog
        {
            Title = "Insert image into note",
            Filter = "Images|*.png;*.jpg;*.jpeg;*.webp;*.gif|All files|*.*"
        };

        if (dlg.ShowDialog(this) != true || !File.Exists(dlg.FileName))
        {
            return;
        }

        try
        {
            var bytes = File.ReadAllBytes(dlg.FileName);
            var ext = Path.GetExtension(dlg.FileName).ToLowerInvariant();
            var mime = ext switch
            {
                ".jpg" or ".jpeg" => "image/jpeg",
                ".webp" => "image/webp",
                ".gif" => "image/gif",
                _ => "image/png"
            };
            var dataUrl = $"data:{mime};base64,{Convert.ToBase64String(bytes)}";
            SaveAndInsertDataUrlImage(dataUrl, mime);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[StickyNoteWindow] InsertImageFromFile failed: {ex.Message}");
        }
    }

    private void CollapseMenu_Click(object sender, RoutedEventArgs e) => ToggleCollapse();

    private void AlwaysOnTopMenu_Click(object sender, RoutedEventArgs e) => ToggleAlwaysOnTop();

    private void TranslucentMenu_Click(object sender, RoutedEventArgs e)
    {
        SetTranslucent(_note.Opacity >= 1.0);
        _manager.SaveNoteWindowState(_note, notifyCatalog: false);
    }

    private async void DuplicateNoteMenu_Click(object sender, RoutedEventArgs e)
    {
        await FlushEditorAsync();
        if (!_isClosing && !_isClosed)
        {
            _manager.DuplicateNote(_note);
        }
    }

    private async void ExportNoteMenu_Click(object sender, RoutedEventArgs e)
    {
        await FlushEditorAsync();
        if (!_isClosing && !_isClosed)
        {
            NoteExportHelper.ExportWithDialog(_note, this);
        }
    }

    private async void ArchiveNoteMenu_Click(object sender, RoutedEventArgs e)
    {
        await FlushEditorAsync();
        if (!_isClosing && !_isClosed)
        {
            _manager.SetArchived(_note, isArchived: true);
        }
    }

    private void DeleteNoteMenu_Click(object sender, RoutedEventArgs e) => ConfirmAndDeleteNote();

    private void ConfirmAndDeleteNote()
    {
        var confirmed = FluentConfirmDialog.Show(
            this,
            "Delete note",
            "Are you sure you want to delete this note? This action cannot be undone.",
            confirmText: "Delete",
            cancelText: "Cancel",
            isDanger: true,
            isDark: NoteThemePalette.Get(_note.ColorTheme).IsDark);

        if (confirmed)
        {
            _manager.DeleteNote(_note.Id);
        }
    }

    public void CloseWithoutSavingOpenFlag()
    {
        _suppressCloseSave = true;
        _isClosing = true;
        Close();
    }

    public void CloseForShutdown()
    {
        if (_editorReady && !_isClosing && !_isClosed && EditorWebView.CoreWebView2 is not null)
        {
            try
            {
                _ = EditorWebView.CoreWebView2.ExecuteScriptAsync("window.flushEditor && window.flushEditor()");
            }
            catch
            {
            }
        }

        _isShutdownClose = true;
        _isClosing = true;
        Close();
    }

    private void CaptureVirtualDesktop(bool saveIfChanged = true)
    {
        var desktopId = VirtualDesktopHelper.TryGetWindowDesktopId(this);
        if (!string.IsNullOrWhiteSpace(desktopId) &&
            !string.Equals(desktopId, _note.VirtualDesktopId, StringComparison.OrdinalIgnoreCase))
        {
            _note.VirtualDesktopId = desktopId;
            if (saveIfChanged && IsLoaded && !_isClosing && !_isClosed && !_suppressCloseSave)
            {
                _manager.SaveNoteWindowState(_note, notifyCatalog: false);
            }
        }
    }

    private void ScheduleGeometrySave()
    {
        if (!IsLoaded || _isClosing || _isClosed || _suppressCloseSave)
        {
            return;
        }

        UpdateGeometrySnapshot();
        _geometryDirty = true;
        _geometrySaveTimer.Stop();
        _geometrySaveTimer.Start();
    }

    private void UpdateGeometrySnapshot()
    {
        // While a window is minimized or being restored, Windows reports the size of its iconic
        // placeholder (199x34). Keep the last real geometry instead of saving that.
        if (WindowState != WindowState.Normal)
        {
            return;
        }

        _note.X = Left;
        _note.Y = Top;
        _note.Width = Width;
        _note.Height = Height;
        if (!_note.IsCollapsed && Height > WindowShadeHelper.CollapsedHeightDip + 8)
        {
            _note.ExpandedHeight = Height;
        }
    }

    /// <summary>
    /// Puts the note back where it was with the displays connected now. Without a saved place, it only makes sure
    /// that the note is on screen and returns <c>false</c>.
    /// </summary>
    private bool RestorePlacement(bool opening = false)
    {
        if (_manager.FindPlacement(_note.Id) is { } placement)
        {
            // The first move takes the note to its display, whose scaling the size depends on. Changing the scaling
            // or the size can shift the window, so the position is set again at the end.
            DisplayLayoutHelper.MoveTo(this, placement.X, placement.Y);
            Width = Math.Max(placement.Width, MinWidth);
            _note.ExpandedHeight = Math.Max(placement.ExpandedHeight, MinExpandedHeightDip);
            if (!_note.IsCollapsed)
            {
                Height = _note.ExpandedHeight;
            }

            DisplayLayoutHelper.MoveTo(this, placement.X, placement.Y);
            if (opening)
            {
                // Showing the window for the first time applies these properties, not the native position.
                var dpi = VisualTreeHelper.GetDpi(this);
                Left = placement.X / dpi.DpiScaleX;
                Top = placement.Y / dpi.DpiScaleY;
            }

            if (DisplayLayoutHelper.IsOnAnyDisplay(this))
            {
                return true;
            }
        }

        var safeRect = MonitorBoundsHelper.EnsureVisibleOnMonitor(this, Left, Top, Width, Height);
        Left = safeRect.Left;
        Top = safeRect.Top;
        return false;
    }

    public void RestorePlacementAfterDisplayChange()
    {
        if (!IsLoaded || _isClosing || _isClosed)
        {
            return;
        }

        // Windows 11 minimizes the windows of a display that is unplugged. A minimized window cannot be moved,
        // so the note goes to its place when it is restored.
        _placementPending = WindowState != WindowState.Normal;
        if (_placementPending)
        {
            return;
        }

        RestorePlacement();
        RecordPlacement();
        ScheduleGeometrySave();
    }

    private void OnStateChanged(object? sender, EventArgs e)
    {
        if (_placementPending && WindowState == WindowState.Normal)
        {
            // Wait until Windows has finished restoring the window.
            Dispatcher.BeginInvoke(DispatcherPriority.Background, RestorePlacementAfterDisplayChange);
        }
    }

    private void RecordPlacement()
    {
        if (!_placementPending &&
            WindowState == WindowState.Normal &&
            DisplayLayoutHelper.TryGetPosition(this, out var x, out var y))
        {
            _manager.SavePlacement(_note.Id, x, y, Width, _note.IsCollapsed ? _note.ExpandedHeight : Height);
        }
    }

    private void FlushGeometrySave()
    {
        _geometrySaveTimer.Stop();
        if (!_geometryDirty || _isClosing || _isClosed || _suppressCloseSave)
        {
            return;
        }

        _geometryDirty = false;
        UpdateGeometrySnapshot(); // The size seen by the last event may be the one from the middle of a restore.
        CaptureVirtualDesktop(saveIfChanged: false);
        _manager.SaveNoteWindowState(_note, notifyCatalog: false);
        RecordPlacement();
    }

    private async Task FlushAndCloseAsync()
    {
        await FlushEditorAsync();
        if (!_isClosing && !_isClosed)
        {
            try
            {
                Close();
            }
            catch (InvalidOperationException)
            {
            }
        }
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!_suppressCloseSave &&
            !_isShutdownClose &&
            !_hasFlushedBeforeClose &&
            _editorReady &&
            EditorWebView.CoreWebView2 is not null)
        {
            e.Cancel = true;
            _hasFlushedBeforeClose = true;
            _ = FlushAndCloseAsync();
            return;
        }

        _isClosing = true;
        _geometrySaveTimer.Stop();
        _revealFallbackTimer?.Stop();
        _snapEngine?.Dispose();
        _snapEngine = null;

        if (!_suppressCloseSave)
        {
            if (IsLoaded)
            {
                UpdateGeometrySnapshot();
                CaptureVirtualDesktop(saveIfChanged: false);
                RecordPlacement();
            }

            if (!_isShutdownClose)
            {
                _note.IsOpen = false;
                _manager.SaveNoteWindowState(_note, notifyCatalog: true);
            }
            else if (_geometryDirty || !string.IsNullOrWhiteSpace(_note.VirtualDesktopId))
            {
                _geometryDirty = false;
                _manager.SaveNoteWindowState(_note, notifyCatalog: false);
            }
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _isClosing = true;
        _isClosed = true;
        _geometrySaveTimer.Stop();
        _revealFallbackTimer?.Stop();
        _snapEngine?.Dispose();
        _snapEngine = null;
        _manager.LastExternalContextChanged -= OnLastExternalContextChanged;

        try
        {
            if (EditorWebView.CoreWebView2 is { } coreWebView)
            {
                coreWebView.WebMessageReceived -= OnWebMessageReceived;
                coreWebView.NavigationCompleted -= OnNavigationCompleted;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[StickyNoteWindow] WebView2 event unsubscribe failed: {ex.Message}");
        }

        try
        {
            EditorWebView.Dispose();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[StickyNoteWindow] WebView2 dispose failed: {ex.Message}");
        }
    }

    private static SolidColorBrush FreezeBrush(MediaColor color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static string FormatDisplayTitle(string? title, bool isCustomLocked)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return MarkdownPreviewHelper.DefaultTitle;
        }

        if (isCustomLocked)
        {
            return title.Trim();
        }

        var cleaned = MarkdownPreviewHelper.StripMarkdownLine(title);
        return string.IsNullOrWhiteSpace(cleaned) ? MarkdownPreviewHelper.DefaultTitle : cleaned;
    }
}
