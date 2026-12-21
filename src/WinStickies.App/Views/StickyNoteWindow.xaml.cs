using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using WinStickies.App.Services;
using WinStickies.Core.Models;
using WinStickies.Interop.Windowing;
using MediaColor = System.Windows.Media.Color;
using WpfClipboard = System.Windows.Clipboard;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;
using WpfMenuItem = System.Windows.Controls.MenuItem;
using WpfMessageBox = System.Windows.MessageBox;
using WpfOpenFileDialog = Microsoft.Win32.OpenFileDialog;

namespace WinStickies.App.Views;

public sealed record ColorOptionItem(
    string Key,
    string DisplayName,
    SolidColorBrush SwatchBrush,
    SolidColorBrush TextBrush,
    Visibility SelectedVisibility);

public partial class StickyNoteWindow : Window
{
    private readonly StickyNote _note;
    private readonly NoteWindowManager _manager;
    private readonly SharedWebViewEnvironment _webViewEnv;
    private readonly bool _restoreVirtualDesktop;
    private readonly DispatcherTimer _geometrySaveTimer;
    private MagneticSnapEngine? _snapEngine;
    private bool _suppressCloseSave;
    private bool _isShutdownClose;
    private bool _editorReady;
    private bool _formatToolbarVisible;
    private bool _geometryDirty;
    private bool _customTitleLocked;
    private DateTime _colorPopupClosedUtc = DateTime.MinValue;
    private DateTime _contextPopupClosedUtc = DateTime.MinValue;

    public StickyNoteWindow(
        StickyNote note,
        NoteWindowManager manager,
        SharedWebViewEnvironment webViewEnv,
        bool restoreVirtualDesktop = false)
    {
        InitializeComponent();
        _note = note;
        _manager = manager;
        _webViewEnv = webViewEnv;
        _restoreVirtualDesktop = restoreVirtualDesktop;

        _geometrySaveTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(350)
        };
        _geometrySaveTimer.Tick += (_, _) => FlushGeometrySave();

        Left = _note.X;
        Top = _note.Y;
        Width = Math.Max(_note.Width, MinWidth);
        Height = _note.IsCollapsed
            ? WindowShadeHelper.CollapsedHeightDip
            : Math.Max(_note.Height, WindowShadeHelper.DefaultMinExpandedHeightDip);
        Topmost = _note.AlwaysOnTop;
        Opacity = Math.Clamp(_note.Opacity, 0.35, 1.0);

        TitleText.Text = _note.Title;
        PinButton.Opacity = _note.AlwaysOnTop ? 1.0 : 0.45;
        UpdateLinkButtonIndicator();
        EditorContainer.Visibility = _note.IsCollapsed ? Visibility.Collapsed : Visibility.Visible;
        UpdateCollapsedTitleBarVisuals();

        FormatToolbar.InitializeState(_note.FontFamily, _note.FontSize, Opacity);
        FormatToolbar.FormatCommandRequested += (_, cmd) => PostToEditor(new { type = "format", command = cmd });
        FormatToolbar.TypographyChanged += (_, typo) =>
        {
            _note.FontFamily = typo.FontFamily;
            _note.FontSize = typo.FontSize;
            PostToEditor(new { type = "setTypography", fontFamily = _note.FontFamily, fontSize = _note.FontSize });
            _manager.SaveNote(_note);
        };
        FormatToolbar.TextColorRequested += (_, color) => PostToEditor(new { type = "setTextColor", color });
        FormatToolbar.HighlightColorRequested += (_, color) => PostToEditor(new { type = "setHighlightColor", color });
        FormatToolbar.OpacityChanged += (_, val) =>
        {
            _note.Opacity = Math.Clamp(val, 0.35, 1.0);
            Opacity = _note.Opacity;
            ScheduleGeometrySave();
        };
        FormatToolbar.InsertLinkRequested += (_, _) => OpenInsertLinkDialog();
        FormatToolbar.InsertImageRequested += (_, _) => InsertImageFromFile();

        ContextLinksFlyout.AddLinkRequested += (_, link) =>
        {
            _manager.AddContextLink(_note, link);
            UpdateLinkButtonIndicator();
            RefreshContextLinksFlyout();
        };
        ContextLinksFlyout.RemoveLinkRequested += (_, linkId) =>
        {
            _manager.RemoveContextLink(_note, linkId);
            UpdateLinkButtonIndicator();
            RefreshContextLinksFlyout();
        };

        ApplyTheme(_note.ColorTheme);

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        LocationChanged += (_, _) => ScheduleGeometrySave();
        SizeChanged += (_, _) => ScheduleGeometrySave();
        Activated += (_, _) =>
        {
            _manager.NotifyNoteActivated(_note.Id);
            CaptureVirtualDesktop();
        };
        Closing += OnClosing;
    }

    public void UpdateSnapThreshold(int thresholdDip)
    {
        if (_snapEngine is not null)
        {
            _snapEngine.SnapThresholdDip = thresholdDip;
        }
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        DwmHelper.ApplyRoundedCorners(this, smallRadius: false);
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
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await _webViewEnv.InitializeWebViewAsync(EditorWebView);
            EditorWebView.CoreWebView2.WebMessageReceived += OnWebMessageReceived;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[StickyNoteWindow] WebView2 init failed: {ex.Message}");
        }
    }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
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
                    break;

                case "contentChanged":
                    if (doc.RootElement.TryGetProperty("markdown", out var mdProp))
                    {
                        var md = mdProp.GetString() ?? string.Empty;
                        _note.ContentMarkdown = md;
                        if (!_customTitleLocked)
                        {
                            _note.Title = DeriveTitleFromMarkdown(md);
                            TitleText.Text = _note.Title;
                        }
                        _manager.SaveNote(_note);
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
                        Link: GetBool(root, "link"));
                    FormatToolbar.UpdateSelectionState(state);
                    break;

                case "fontSizeDelta":
                    if (doc.RootElement.TryGetProperty("delta", out var deltaProp) && deltaProp.TryGetInt32(out var delta))
                    {
                        var nextSize = delta == 0 ? 14.0 : Math.Clamp(_note.FontSize + delta, 10.0, 32.0);
                        if (Math.Abs(nextSize - _note.FontSize) > 0.01)
                        {
                            _note.FontSize = nextSize;
                            FormatToolbar.InitializeState(_note.FontFamily, _note.FontSize, Opacity);
                            PostToEditor(new { type = "setTypography", fontFamily = _note.FontFamily, fontSize = _note.FontSize });
                            ScheduleGeometrySave();
                        }
                    }
                    break;

                case "saveImageDataUrl":
                    var dataUrl = doc.RootElement.GetProperty("dataUrl").GetString();
                    var mime = doc.RootElement.GetProperty("mimeType").GetString() ?? "image/png";
                    if (!string.IsNullOrWhiteSpace(dataUrl))
                    {
                        SaveAndInsertDataUrlImage(dataUrl, mime);
                    }
                    break;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[StickyNoteWindow] Bridge message error: {ex.Message}");
        }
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
        PostToEditor(new
        {
            type = "load",
            markdown = _note.ContentMarkdown,
            theme = _note.ColorTheme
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
        if (!_editorReady || EditorWebView.CoreWebView2 is null)
        {
            return;
        }

        var json = JsonSerializer.Serialize(payload);
        EditorWebView.CoreWebView2.PostWebMessageAsJson(json);
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (TitleEditBox.Visibility == Visibility.Visible)
        {
            return;
        }

        if (e.ClickCount == 2)
        {
            ToggleCollapse();
            return;
        }

        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    public void ToggleCollapse()
    {
        _note.IsCollapsed = !_note.IsCollapsed;
        var expanded = _note.ExpandedHeight;
        WindowShadeHelper.ApplyState(this, _note.IsCollapsed, ref expanded);
        _note.ExpandedHeight = expanded;
        EditorContainer.Visibility = _note.IsCollapsed ? Visibility.Collapsed : Visibility.Visible;
        FormatToolbar.Visibility = (!_note.IsCollapsed && _formatToolbarVisible)
            ? Visibility.Visible
            : Visibility.Collapsed;
        UpdateCollapsedTitleBarVisuals();
        _manager.SaveNote(_note);
    }

    private void UpdateCollapsedTitleBarVisuals()
    {
        var secondaryVisibility = _note.IsCollapsed ? Visibility.Collapsed : Visibility.Visible;
        FormatToggleButton.Visibility = secondaryVisibility;
        OpacityButton.Visibility = secondaryVisibility;
    }

    private void ApplyTheme(string themeKey)
    {
        var palette = NoteThemePalette.Get(themeKey);
        _note.ColorTheme = palette.Key;

        TitleBar.Background = palette.HeaderBrush;
        Background = palette.BodyBrush;
        RootBorder.BorderBrush = palette.BorderBrush;
        TitleText.Foreground = palette.ForegroundBrush;
        TitleEditBox.Foreground = palette.ForegroundBrush;
        TitleEditBox.CaretBrush = palette.ForegroundBrush;

        // Keep all titlebar vector icons readable on both light and Grafito themes
        NewNoteButton.Foreground = palette.ForegroundBrush;
        ColorPickerButton.Foreground = palette.ForegroundBrush;
        FormatToggleButton.Foreground = palette.ForegroundBrush;
        LinkContextButton.Foreground = palette.ForegroundBrush;
        PinButton.Foreground = palette.ForegroundBrush;
        OpacityButton.Foreground = palette.ForegroundBrush;
        CloseButton.Foreground = palette.ForegroundBrush;

        FormatToolbar.ApplyThemeBrushes(palette.HeaderBrush, palette.BorderBrush, palette.ForegroundBrush, palette.IsDark);

        CurrentColorDot.Fill = palette.SwatchBrush;
        CurrentColorDot.Stroke = palette.IsDark
            ? new SolidColorBrush(MediaColor.FromArgb(0x66, 0xFF, 0xFF, 0xFF))
            : new SolidColorBrush(MediaColor.FromArgb(0x40, 0x00, 0x00, 0x00));

        Resources["TitleBarHoverBrush"] = palette.IsDark
            ? new SolidColorBrush(MediaColor.FromArgb(0x26, 0xFF, 0xFF, 0xFF))
            : new SolidColorBrush(MediaColor.FromArgb(0x18, 0x00, 0x00, 0x00));
        Resources["TitleBarPressedBrush"] = palette.IsDark
            ? new SolidColorBrush(MediaColor.FromArgb(0x38, 0xFF, 0xFF, 0xFF))
            : new SolidColorBrush(MediaColor.FromArgb(0x28, 0x00, 0x00, 0x00));

        RefreshColorPickerOptions(palette);
        if (ContextLinksPopup.IsOpen)
        {
            RefreshContextLinksFlyout();
        }
        PostToEditor(new { type = "setTheme", theme = palette.Key });
    }

    private void RefreshColorPickerOptions(NoteThemeColors activePalette)
    {
        var isDarkFlyout = activePalette.IsDark;
        var textBrush = new SolidColorBrush(isDarkFlyout
            ? MediaColor.FromRgb(0xF3, 0xF4, 0xF6)
            : MediaColor.FromRgb(0x1B, 0x1B, 0x1B));
        textBrush.Freeze();

        ColorPickerSurface.Background = new SolidColorBrush(isDarkFlyout
            ? MediaColor.FromRgb(0x2C, 0x2E, 0x34)
            : MediaColor.FromRgb(0xFF, 0xFF, 0xFF));
        ColorPickerSurface.BorderBrush = new SolidColorBrush(isDarkFlyout
            ? MediaColor.FromRgb(0x43, 0x46, 0x50)
            : MediaColor.FromRgb(0xD8, 0xDC, 0xE3));
        ColorPickerHeader.Foreground = new SolidColorBrush(isDarkFlyout
            ? MediaColor.FromRgb(0x9C, 0xA3, 0xAF)
            : MediaColor.FromRgb(0x6B, 0x72, 0x80));

        Resources["PopupHoverBrush"] = isDarkFlyout
            ? new SolidColorBrush(MediaColor.FromArgb(0x1E, 0xFF, 0xFF, 0xFF))
            : new SolidColorBrush(MediaColor.FromArgb(0x0E, 0x00, 0x00, 0x00));
        Resources["PopupPressedBrush"] = isDarkFlyout
            ? new SolidColorBrush(MediaColor.FromArgb(0x30, 0xFF, 0xFF, 0xFF))
            : new SolidColorBrush(MediaColor.FromArgb(0x1A, 0x00, 0x00, 0x00));

        ColorOptionsList.ItemsSource = NoteThemePalette.All
            .Select(t => new ColorOptionItem(
                Key: t.Key,
                DisplayName: t.DisplayName,
                SwatchBrush: t.SwatchBrush,
                TextBrush: textBrush,
                SelectedVisibility: t.Key == activePalette.Key ? Visibility.Visible : Visibility.Collapsed))
            .ToList();
    }

    private void UpdateLinkButtonIndicator()
    {
        LinkContextButton.Opacity = _note.ContextLinks.Count > 0 ? 1.0 : 0.6;
    }

    private void RefreshContextLinksFlyout()
    {
        var palette = NoteThemePalette.Get(_note.ColorTheme);
        ContextLinksFlyout.Bind(_note, _manager.LastExternalContext, palette.IsDark);
    }

    private void NewNoteButton_Click(object sender, RoutedEventArgs e) =>
        _manager.CreateNewNote(_note.ColorTheme);

    private void FormatToggleButton_Click(object sender, RoutedEventArgs e)
    {
        if (_note.IsCollapsed)
        {
            ToggleCollapse();
        }

        _formatToolbarVisible = !_formatToolbarVisible;
        FormatToolbar.Visibility = _formatToolbarVisible ? Visibility.Visible : Visibility.Collapsed;
        FormatToggleButton.Opacity = _formatToolbarVisible ? 1.0 : 0.65;
    }

    private void ColorPickerButton_Click(object sender, RoutedEventArgs e)
    {
        ContextLinksPopup.IsOpen = false;
        if (ColorPickerPopup.IsOpen)
        {
            ColorPickerPopup.IsOpen = false;
            return;
        }

        // Guard against immediate re-open when clicking button while StaysOpen=False closes popup
        if ((DateTime.UtcNow - _colorPopupClosedUtc).TotalMilliseconds < 180)
        {
            return;
        }

        RefreshColorPickerOptions(NoteThemePalette.Get(_note.ColorTheme));
        ColorPickerPopup.IsOpen = true;
    }

    private void ColorPickerPopup_Closed(object? sender, EventArgs e)
    {
        _colorPopupClosedUtc = DateTime.UtcNow;
    }

    private void ColorOption_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string themeKey })
        {
            ApplyTheme(themeKey);
            _manager.SaveNote(_note);
        }

        ColorPickerPopup.IsOpen = false;
    }

    private void LinkContextButton_Click(object sender, RoutedEventArgs e)
    {
        ColorPickerPopup.IsOpen = false;
        if (ContextLinksPopup.IsOpen)
        {
            ContextLinksPopup.IsOpen = false;
            return;
        }

        if ((DateTime.UtcNow - _contextPopupClosedUtc).TotalMilliseconds < 180)
        {
            return;
        }

        RefreshContextLinksFlyout();
        ContextLinksPopup.IsOpen = true;
    }

    private void ContextLinksPopup_Closed(object? sender, EventArgs e)
    {
        _contextPopupClosedUtc = DateTime.UtcNow;
    }

    private void Window_PreviewKeyDown(object sender, WpfKeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (ColorPickerPopup.IsOpen)
            {
                ColorPickerPopup.IsOpen = false;
                e.Handled = true;
            }
            else if (ContextLinksPopup.IsOpen)
            {
                ContextLinksPopup.IsOpen = false;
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
        _manager.SaveNote(_note);
    }

    private void OpacityButton_Click(object sender, RoutedEventArgs e)
    {
        SetNoteOpacity(_note.Opacity > 0.85 ? 0.78 : 1.0);
    }

    private void SetNoteOpacity(double value)
    {
        _note.Opacity = Math.Clamp(value, 0.35, 1.0);
        Opacity = _note.Opacity;
        FormatToolbar.InitializeState(_note.FontFamily, _note.FontSize, Opacity);
        _manager.SaveNote(_note);
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    // --- Context Menu Actions ---

    private void NoteContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        CollapseMenuItem.Header = _note.IsCollapsed ? "Desplegar nota" : "Colapsar nota";
        AlwaysOnTopMenuItem.IsChecked = _note.AlwaysOnTop;
    }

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
            TitleText.Text = _note.Title;
            _customTitleLocked = true;
            _manager.SaveNote(_note);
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

    private void InsertLinkMenu_Click(object sender, RoutedEventArgs e) => OpenInsertLinkDialog();

    private void OpenInsertLinkDialog()
    {
        var palette = NoteThemePalette.Get(_note.ColorTheme);
        var dialog = new InsertLinkDialog(isDark: palette.IsDark)
        {
            Owner = this
        };

        if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.ResultUrl))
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
            Title = "Insertar imagen en la nota",
            Filter = "Imágenes|*.png;*.jpg;*.jpeg;*.webp;*.gif|Todos los archivos|*.*"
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

    private void OpacityPresetMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfMenuItem { Tag: string raw } &&
            double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var val))
        {
            SetNoteOpacity(val);
        }
    }

    private void DuplicateNoteMenu_Click(object sender, RoutedEventArgs e) =>
        _manager.DuplicateNote(_note);

    private void ExportNoteMenu_Click(object sender, RoutedEventArgs e) =>
        NoteExportHelper.ExportWithDialog(_note, this);

    private void ArchiveNoteMenu_Click(object sender, RoutedEventArgs e) =>
        _manager.SetArchived(_note, isArchived: true);

    private void DeleteNoteMenu_Click(object sender, RoutedEventArgs e)
    {
        var result = WpfMessageBox.Show(
            this,
            $"¿Eliminar permanentemente la nota «{_note.Title}»?",
            "Eliminar nota",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);

        if (result == MessageBoxResult.Yes)
        {
            _manager.DeleteNote(_note.Id);
        }
    }

    public void CloseWithoutSavingOpenFlag()
    {
        _suppressCloseSave = true;
        Close();
    }

    public void CloseForShutdown()
    {
        _isShutdownClose = true;
        Close();
    }

    private void CaptureVirtualDesktop(bool saveIfChanged = true)
    {
        var desktopId = VirtualDesktopHelper.TryGetWindowDesktopId(this);
        if (!string.IsNullOrWhiteSpace(desktopId) &&
            !string.Equals(desktopId, _note.VirtualDesktopId, StringComparison.OrdinalIgnoreCase))
        {
            _note.VirtualDesktopId = desktopId;
            if (saveIfChanged && IsLoaded)
            {
                _manager.SaveNote(_note);
            }
        }
    }

    private void ScheduleGeometrySave()
    {
        if (!IsLoaded)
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
        _note.X = Left;
        _note.Y = Top;
        _note.Width = Width;
        _note.Height = Height;
        if (!_note.IsCollapsed && Height > WindowShadeHelper.CollapsedHeightDip + 8)
        {
            _note.ExpandedHeight = Height;
        }
    }

    private void FlushGeometrySave()
    {
        _geometrySaveTimer.Stop();
        if (!_geometryDirty)
        {
            return;
        }

        _geometryDirty = false;
        CaptureVirtualDesktop(saveIfChanged: false);
        _manager.SaveNote(_note);
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _geometrySaveTimer.Stop();
        _snapEngine?.Dispose();

        if (!_suppressCloseSave)
        {
            if (IsLoaded)
            {
                UpdateGeometrySnapshot();
                CaptureVirtualDesktop(saveIfChanged: false);
            }

            if (!_isShutdownClose)
            {
                _note.IsOpen = false;
                _manager.SaveNote(_note);
            }
            else if (_geometryDirty || !string.IsNullOrWhiteSpace(_note.VirtualDesktopId))
            {
                _geometryDirty = false;
                _manager.SaveNote(_note);
            }
        }
    }

    private static string DeriveTitleFromMarkdown(string markdown)
    {
        foreach (var rawLine in markdown.Split('\n'))
        {
            var line = rawLine.Trim().TrimStart('#', '-', '*', '>', ' ');
            if (!string.IsNullOrWhiteSpace(line))
            {
                return line.Length > 48 ? line[..48] + "…" : line;
            }
        }
        return "Nueva nota";
    }
}
