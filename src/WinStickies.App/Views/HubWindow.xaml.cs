using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using WinStickies.App.Services;
using WinStickies.Core.Models;
using WinStickies.Core.Services;
using WinStickies.Interop.Input;
using WinStickies.Interop.Windowing;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using WpfButton = System.Windows.Controls.Button;
using WpfContextMenu = System.Windows.Controls.ContextMenu;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;
using WpfMenuItem = System.Windows.Controls.MenuItem;
using WpfMouseEventArgs = System.Windows.Input.MouseEventArgs;

namespace WinStickies.App.Views;

/// <summary>
/// Microsoft OneNote Sticky Notes-styled Hub with inline note editing, Source linking,
/// contextual "Your notes for ..." recommendations, and Dock to Desktop via AppBarDockHelper.
/// Closing the Hub hides it to tray while keeping all open floating sticky notes alive.
/// </summary>
public partial class HubWindow : Window
{
    private enum HubStatusFilter
    {
        All,
        Linked,
        Archived
    }

    private sealed record ColorChangeRequest(StickyNote Note, string ColorTheme);

    private readonly record struct InlineSelectionState(
        bool Bold,
        bool Italic,
        bool Underline,
        bool Strike,
        bool BulletList,
        bool TaskList);

    private const double InlineCollapsedHeight = 44;
    private static readonly TimeSpan InlineResizeDuration = TimeSpan.FromMilliseconds(200);

    private readonly NoteWindowManager _manager;
    private readonly AppSettingsService? _settingsService;
    private readonly AppBarDockHelper _dockHelper;
    private readonly ContextMatcher _matcher = new();
    private readonly Dictionary<string, (Border Ring, Ellipse Dot)> _colorSwatches =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _noteOrder = [];
    private readonly List<string> _relatedOrder = [];

    private ActiveContext _currentContext = ActiveContext.Empty;
    private HubStatusFilter _statusFilter = HubStatusFilter.All;
    private string? _selectedColorFilter;
    private bool _isDark;
    private WindowBackdropKind _desiredBackdrop = WindowBackdropKind.None;
    private bool _sourceInitialized;
    private bool _initialPositionApplied;
    private bool _isShutdownClose;
    private bool _suppressDockPersist;
    private bool _refreshPendingOnShow;
    private int _hideGeneration;

    // Inline editor state
    private StickyNote? _inlineNote;
    private bool _inlineWebViewInitialized;
    private bool _inlineWebViewInitializing;
    private bool _inlineEditorReady;
    private bool _pendingInlineFocus;
    private bool _inlineHasCustomTitle;
    private bool _pressStartedOutsideInlineEditor;
    private bool _isSyncingInlineEdit;
    private int _openInlineSequence;
    private string _lastSyncedInlineMarkdown = string.Empty;
    private NoteThemeColors _inlineTheme = NoteThemePalette.Get("yellow");
    private InlineSelectionState _lastInlineSelectionState;
    private DateTime _inlineMorePopupClosedUtc = DateTime.MinValue;

    // In-place editing: which list holds the edited note, and the screen position it should keep
    private bool? _inlineHostRelated; // null until the lists decide where a newly opened note sits
    private double? _inlineAnchorTop;
    private bool _inlineExpanding;
    private bool _inlineRevealPending;
    private bool _inlineRevealWaiting;
    private (int Width, int Top, int Bottom) _inlineWebViewClip;

    // A click opens the note at once, so the second click of a double-click is matched against it
    private (StickyNote Note, System.Windows.Point Position, DateTime AtUtc)? _lastCardClick;

    public event EventHandler? ExitAppRequested;
    public event EventHandler? SettingsRequested;

    public HubWindow(NoteWindowManager manager, AppSettingsService? settingsService = null)
    {
        InitializeComponent();
        _manager = manager;
        _settingsService = settingsService;

        var defaultDockWidth = _settingsService?.Current.HubDockedWidth ?? AppSettings.DefaultHubDockedWidth;
        _dockHelper = new AppBarDockHelper(this, defaultDockWidth);
        _dockHelper.DockedStateChanged += OnDockedStateChanged;
        _dockHelper.DockedWidthChanged += OnDockedWidthChanged;

        BuildColorFilterSwatches();
        ApplyAppearance(isDark: false, backdropActive: false);

        SourceInitialized += (_, _) =>
        {
            _sourceInitialized = true;
            DwmHelper.SetCornerPreference(this, rounded: !_dockHelper.IsDocked, smallRadius: false);
            ApplyDwmAndAppearance();
        };

        Loaded += OnHubLoaded;
        MainScrollContent.LayoutUpdated += (_, _) =>
        {
            PositionInlineEditor();
            ClipInlineWebView();
        };
        StateChanged += OnHubStateChanged;
        Closing += OnHubClosing;

        _manager.NotesCatalogChanged += (_, _) => Dispatcher.Invoke(OnNotesCatalogChanged);
        _manager.LastExternalContextChanged += (_, ctx) => ApplyActiveContext(ctx);
    }

    private void OnHubLoaded(object sender, RoutedEventArgs e)
    {
        if (_initialPositionApplied)
        {
            return;
        }

        _initialPositionApplied = true;
        DockBottomRight();

        if (_settingsService?.Current.HubDocked == true)
        {
            _suppressDockPersist = true;
            try
            {
                _dockHelper.Dock(DockEdge.Right, _settingsService.Current.HubDockedWidth);
            }
            finally
            {
                _suppressDockPersist = false;
            }
        }

        UpdateDockChromeState(_dockHelper.IsDocked);
    }

    private void OnHubStateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Minimized)
        {
            _dockHelper.SuspendForHideOrMinimize();
        }
        else if (IsVisible)
        {
            if (_dockHelper.IsDocked)
            {
                _dockHelper.ResumeAfterShowOrRestore();
            }

            if (_refreshPendingOnShow)
            {
                _refreshPendingOnShow = false;
                RefreshView();
            }
        }
    }

    private void OnDockedStateChanged(bool isDocked)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(() => OnDockedStateChanged(isDocked));
            return;
        }

        UpdateDockChromeState(isDocked);

        if (!_suppressDockPersist && _settingsService is not null)
        {
            var updated = _settingsService.Current.Clone();
            updated.HubDocked = isDocked;
            updated.HubDockedWidth = _dockHelper.DockedWidthDip;
            _settingsService.Save(updated);
        }
    }

    private void OnDockedWidthChanged(double widthDip)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(() => OnDockedWidthChanged(widthDip));
            return;
        }

        if (_suppressDockPersist || _settingsService is null)
        {
            return;
        }

        var updated = _settingsService.Current.Clone();
        updated.HubDockedWidth = widthDip;
        _settingsService.Save(updated);
    }

    private void UpdateDockChromeState(bool isDocked)
    {
        DockMenuItem.Header = isDocked ? "Undock from desktop" : "Dock to desktop";
        RootBorder.CornerRadius = isDocked ? new CornerRadius(0) : new CornerRadius(8);
        RootBorder.BorderThickness = isDocked ? new Thickness(1, 0, 0, 0) : new Thickness(1);
        Resources["HubCloseCaptionCornerRadius"] = isDocked ? new CornerRadius(0) : new CornerRadius(0, 7, 0, 0);
        if (_sourceInitialized)
        {
            DwmHelper.SetCornerPreference(this, rounded: !isDocked, smallRadius: false);
        }
    }

    /// <summary>
    /// Marks this window for real shutdown so Closing does not cancel into Hide(),
    /// flushes any pending inline editor edits, and disposes AppBarDockHelper so desktop work area is cleanly restored.
    /// </summary>
    public void CloseForShutdown()
    {
        if (_isShutdownClose)
        {
            return;
        }

        _isShutdownClose = true;
        FlushInlineEditorSyncForShutdown();
        _dockHelper.Dispose();
        Close();
    }

    private void OnHubClosing(object? sender, CancelEventArgs e)
    {
        if (!_isShutdownClose)
        {
            // Closing the Hub hides it to tray without closing open sticky notes.
            e.Cancel = true;
            _ = HideHubAsync();
        }
    }

    private async Task HideHubAsync()
    {
        var generation = ++_hideGeneration;
        await FlushInlineEditorScriptAsync();

        if (_isShutdownClose || generation != _hideGeneration)
        {
            return;
        }

        _dockHelper.SuspendForHideOrMinimize();
        Hide();
    }

    public void ApplySystemTheme(bool isDark, WindowBackdropKind backdrop)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(() => ApplySystemTheme(isDark, backdrop));
            return;
        }

        _isDark = isDark;
        _desiredBackdrop = backdrop;

        if (_sourceInitialized)
        {
            ApplyDwmAndAppearance();
        }
        else
        {
            ApplyAppearance(isDark, backdropActive: false);
        }
    }

    private void ApplyDwmAndAppearance()
    {
        DwmHelper.ApplyImmersiveDarkMode(this, _isDark);
        var backdropApplied = DwmHelper.ApplySystemBackdrop(this, _desiredBackdrop);

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero && HwndSource.FromHwnd(hwnd)?.CompositionTarget is { } target)
        {
            target.BackgroundColor = backdropApplied
                ? Colors.Transparent
                : (_isDark ? MediaColor.FromRgb(0x20, 0x20, 0x20) : MediaColor.FromRgb(0xF3, 0xF3, 0xF3));
        }

        ApplyAppearance(_isDark, backdropApplied);
    }

    public void ShowAndActivate()
    {
        _hideGeneration++;

        if (!IsVisible)
        {
            _refreshPendingOnShow = false;
            ForgetNoteOrder();
            RefreshView();
            Show();
            if (!_dockHelper.IsDocked)
            {
                AnimateEntrance();
            }
        }
        else if (_refreshPendingOnShow)
        {
            _refreshPendingOnShow = false;
            RefreshView();
        }

        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        _dockHelper.ResumeAfterShowOrRestore();
        Activate();
    }

    public void DockBottomRight()
    {
        var work = SystemParameters.WorkArea;
        var targetWidth = double.IsFinite(Width) && Width > 0 ? Width : 360;
        var targetHeight = Math.Min(double.IsFinite(Height) && Height > 0 ? Height : 600, work.Height - 32);
        Height = Math.Max(MinHeight, targetHeight);
        Left = work.Right - targetWidth - 16;
        Top = work.Bottom - Height - 16;
    }

    public void ToggleVisibility()
    {
        if (IsVisible && WindowState != WindowState.Minimized)
        {
            _ = HideHubAsync();
        }
        else
        {
            ShowAndActivate();
        }
    }

    public void UpdateActiveContext(ActiveContext context) =>
        ApplyActiveContext(context);

    private void ApplyActiveContext(ActiveContext context)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(() => ApplyActiveContext(context));
            return;
        }

        var normalized = context ?? ActiveContext.Empty;
        if (AreEquivalentContexts(_currentContext, normalized))
        {
            return;
        }

        _currentContext = normalized;

        if (!IsVisible || WindowState == WindowState.Minimized)
        {
            _refreshPendingOnShow = true;
            return;
        }

        UpdateInlineSourceUi();
        RefreshNotesLists();
    }

    private static bool AreEquivalentContexts(ActiveContext a, ActiveContext b)
    {
        if (a.IsEmpty && b.IsEmpty)
        {
            return true;
        }

        return string.Equals(a.ProcessName, b.ProcessName, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(a.WindowTitle, b.WindowTitle, StringComparison.Ordinal) &&
               string.Equals(a.Url, b.Url, StringComparison.Ordinal) &&
               string.Equals(a.Domain, b.Domain, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(a.FilePath, b.FilePath, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(a.IconBase64, b.IconBase64, StringComparison.Ordinal);
    }

    public void ApplyAppearance(bool isDark, bool backdropActive)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(() => ApplyAppearance(isDark, backdropActive));
            return;
        }

        _isDark = isDark;
        FluentThemeResources.Apply(this, isDark);
        if (HubMoreMenu is not null)
        {
            FluentThemeResources.Apply(HubMoreMenu, isDark);
        }

        if (backdropActive)
        {
            Background = MediaBrushes.Transparent;
            RootBorder.Background = isDark
                ? BrushArgb(0x28, 0x20, 0x20, 0x20)
                : BrushArgb(0xD2, 0xF5, 0xF5, 0xF5);
            RootBorder.BorderBrush = isDark
                ? BrushArgb(0x2C, 0xFF, 0xFF, 0xFF)
                : BrushArgb(0x24, 0x00, 0x00, 0x00);
        }
        else
        {
            var surface = isDark ? BrushRgb(0x20, 0x20, 0x20) : BrushRgb(0xF3, 0xF3, 0xF3);
            Background = surface;
            RootBorder.Background = surface;
            RootBorder.BorderBrush = isDark ? BrushRgb(0x38, 0x38, 0x38) : BrushRgb(0xDF, 0xDF, 0xDF);
        }

        var surfaceClearTypeHint = backdropActive ? ClearTypeHint.Auto : ClearTypeHint.Enabled;
        RenderOptions.SetClearTypeHint(RootContentGrid, surfaceClearTypeHint);
        RenderOptions.SetClearTypeHint(MainScrollContentStack, surfaceClearTypeHint);

        Resources["HubPrimaryTextBrush"] = isDark ? BrushRgb(0xF5, 0xF5, 0xF5) : BrushRgb(0x1B, 0x1B, 0x1B);
        Resources["HubSubtleTextBrush"] = isDark ? BrushRgb(0xB0, 0xB0, 0xB0) : BrushRgb(0x61, 0x61, 0x61);
        Resources["HubDividerBrush"] = isDark ? BrushRgb(0x3D, 0x3D, 0x3D) : BrushRgb(0xDD, 0xDD, 0xDD);

        Resources["HubCaptionForegroundBrush"] = isDark ? BrushRgb(0xEB, 0xEB, 0xEB) : BrushRgb(0x1F, 0x1F, 0x1F);
        Resources["HubCaptionHoverBrush"] = isDark ? BrushArgb(0x18, 0xFF, 0xFF, 0xFF) : BrushArgb(0x12, 0x00, 0x00, 0x00);
        Resources["HubCaptionPressedBrush"] = isDark ? BrushArgb(0x28, 0xFF, 0xFF, 0xFF) : BrushArgb(0x1F, 0x00, 0x00, 0x00);

        Resources["HubNewNoteBgBrush"] = isDark ? BrushRgb(0x2D, 0x2D, 0x2D) : BrushRgb(0xFF, 0xFF, 0xFF);
        Resources["HubNewNoteHoverBgBrush"] = isDark ? BrushRgb(0x36, 0x36, 0x36) : BrushRgb(0xF8, 0xF8, 0xF8);
        Resources["HubNewNotePressedBgBrush"] = isDark ? BrushRgb(0x27, 0x27, 0x27) : BrushRgb(0xEE, 0xEE, 0xEE);
        Resources["HubNewNoteBorderBrush"] = isDark ? BrushRgb(0x44, 0x44, 0x44) : BrushRgb(0xDC, 0xDC, 0xDC);

        Resources["HubSearchBgBrush"] = isDark ? BrushRgb(0x2B, 0x2B, 0x2B) : BrushRgb(0xFF, 0xFF, 0xFF);
        Resources["HubSearchBorderBrush"] = isDark ? BrushRgb(0x45, 0x45, 0x45) : BrushRgb(0xD6, 0xD6, 0xD6);
        Resources["HubSearchHoverBorderBrush"] = isDark ? BrushRgb(0x5A, 0x5A, 0x5A) : BrushRgb(0xBD, 0xBD, 0xBD);
        Resources["HubSearchFocusBorderBrush"] = isDark ? BrushRgb(0x60, 0xCD, 0xFF) : BrushRgb(0x00, 0x67, 0xC0);

        Resources["HubFilterPanelBgBrush"] = isDark ? BrushRgb(0x28, 0x28, 0x28) : BrushRgb(0xFA, 0xFA, 0xFA);
        Resources["HubFilterPanelBorderBrush"] = isDark ? BrushRgb(0x3A, 0x3A, 0x3A) : BrushRgb(0xE5, 0xE5, 0xE5);
        Resources["HubFilterHoverBrush"] = isDark ? BrushArgb(0x16, 0xFF, 0xFF, 0xFF) : BrushArgb(0x10, 0x00, 0x00, 0x00);
        Resources["HubFilterPressedBrush"] = isDark ? BrushArgb(0x24, 0xFF, 0xFF, 0xFF) : BrushArgb(0x1C, 0x00, 0x00, 0x00);

        Resources["HubChipActiveBgBrush"] = isDark ? BrushArgb(0x28, 0x60, 0xCD, 0xFF) : BrushArgb(0x1A, 0x00, 0x67, 0xC0);
        Resources["HubChipActiveFgBrush"] = isDark ? BrushRgb(0x7C, 0xC8, 0xFF) : BrushRgb(0x00, 0x5A, 0x9E);

        Resources["HubScrollThumbBrush"] = isDark ? BrushArgb(0x45, 0xFF, 0xFF, 0xFF) : BrushArgb(0x33, 0x00, 0x00, 0x00);
        Resources["HubScrollThumbHoverBrush"] = isDark ? BrushArgb(0x68, 0xFF, 0xFF, 0xFF) : BrushArgb(0x55, 0x00, 0x00, 0x00);
        Resources["HubScrollThumbDragBrush"] = isDark ? BrushArgb(0x88, 0xFF, 0xFF, 0xFF) : BrushArgb(0x77, 0x00, 0x00, 0x00);

        NoteCountPill.Background = isDark ? BrushRgb(0x32, 0x32, 0x32) : BrushRgb(0xE8, 0xE8, 0xE8);
        NoteCountText.Foreground = isDark ? BrushRgb(0xC8, 0xC8, 0xC8) : BrushRgb(0x59, 0x59, 0x59);

        UpdateFilterVisuals();
    }

    public void RefreshView()
    {
        RefreshNotesLists();
        UpdateInlineSourceUi();
    }

    private void OnNotesCatalogChanged()
    {
        // Notes keep their place while one is being edited; outside changes re-sort by recency.
        if (_inlineNote is null && !_isSyncingInlineEdit)
        {
            ForgetNoteOrder();
        }

        if (IsVisible && WindowState != WindowState.Minimized)
        {
            RefreshNotesLists();
        }
        else
        {
            _refreshPendingOnShow = true;
        }

        if (_inlineNote is null || _isSyncingInlineEdit)
        {
            return;
        }

        var latest = _manager.GetNoteById(_inlineNote.Id);
        if (latest is null)
        {
            CloseInlineEditorImmediate();
            return;
        }

        var colorChanged = !string.Equals(_inlineNote.ColorTheme, latest.ColorTheme, StringComparison.OrdinalIgnoreCase);
        var contentChanged = !string.Equals(_lastSyncedInlineMarkdown, latest.ContentMarkdown, StringComparison.Ordinal);

        _inlineNote = latest;
        _inlineHasCustomTitle = !MarkdownPreviewHelper.IsAutoDerivedTitle(latest.Title, latest.ContentMarkdown);
        UpdateInlineSourceUi();

        if (colorChanged)
        {
            ApplyInlineEditorTheme(latest.ColorTheme);
            if (_inlineEditorReady)
            {
                _manager.WebViewEnvironment.ApplyWebViewBackground(InlineEditorWebView, latest.ColorTheme);
                PostToInlineEditor(new { type = "setTheme", theme = NoteThemePalette.Get(latest.ColorTheme).Key });
            }
        }

        if (contentChanged && _inlineEditorReady)
        {
            _lastSyncedInlineMarkdown = latest.ContentMarkdown ?? string.Empty;
            PostToInlineEditor(new
            {
                type = "load",
                noteId = latest.Id,
                markdown = _lastSyncedInlineMarkdown,
                theme = NoteThemePalette.Get(latest.ColorTheme).Key,
                focus = false
            });
        }
    }

    private void RefreshNotesLists()
    {
        var showArchived = _statusFilter == HubStatusFilter.Archived;
        var allNotes = StableOrder.Keep(_manager.GetAllNotes(includeArchived: showArchived), n => n.Id, _noteOrder);
        var activeNotes = allNotes.Where(n => !n.IsArchived).ToList();
        var editingId = _inlineNote?.Id;
        RecentSectionTitle.Text = showArchived ? "Archived" : "Recent notes";

        // Section A: "Your notes for [icon] <App>"
        var query = SearchBox.Text?.Trim() ?? string.Empty;
        if (!_currentContext.IsEmpty && _statusFilter != HubStatusFilter.Archived && string.IsNullOrWhiteSpace(query))
        {
            var matched = _matcher.MatchNotes(activeNotes, _currentContext)
                .Where(m => _inlineHostRelated != false || m.Note.Id != editingId)
                .Select(m => new NoteCardItem(
                    m.Note,
                    matchedSource: m.MatchedLink,
                    isOpenInWindow: _manager.IsNoteOpenInWindow(m.Note.Id),
                    isEditing: m.Note.Id == editingId))
                .ToList();
            matched = StableOrder.Keep(matched, c => c.Note.Id, _relatedOrder);

            if (matched.Count > 0)
            {
                var ctxIcon = SourceIconHelper.DecodeIcon(_currentContext.IconBase64);
                RelatedContextIcon.Source = ctxIcon;
                RelatedContextIcon.Visibility = ctxIcon is not null ? Visibility.Visible : Visibility.Collapsed;
                RelatedContextTitle.Text = _currentContext.DisplayTitle;
                RelatedContextTitle.ToolTip = _currentContext.DisplayTitle;
                RelatedNotesList.ItemsSource = matched;
                RelatedNotesPanel.Visibility = Visibility.Visible;
            }
            else
            {
                RelatedNotesList.ItemsSource = null;
                RelatedNotesPanel.Visibility = Visibility.Collapsed;
            }
        }
        else
        {
            RelatedNotesList.ItemsSource = null;
            RelatedNotesPanel.Visibility = Visibility.Collapsed;
        }

        // A note listed in the related section is not repeated below. The edited note stays in whichever
        // section it was in, so linking it while editing does not make it jump.
        var relatedIds = RelatedNotesList.ItemsSource?.Cast<NoteCardItem>().Select(c => c.Note.Id).ToHashSet()
            ?? [];
        _inlineHostRelated = editingId is null ? null : relatedIds.Contains(editingId);

        // Section B: "Recent notes" / filtered list
        bool PassesFilters(StickyNote n) =>
            (_statusFilter switch
            {
                HubStatusFilter.Archived => n.IsArchived,
                HubStatusFilter.Linked => n.ContextLinks.Count > 0,
                _ => true
            }) &&
            (string.IsNullOrWhiteSpace(_selectedColorFilter) ||
             string.Equals(n.ColorTheme, _selectedColorFilter, StringComparison.OrdinalIgnoreCase)) &&
            (string.IsNullOrWhiteSpace(query) ||
             n.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
             n.ContentMarkdown.Contains(query, StringComparison.OrdinalIgnoreCase) ||
             n.ContextLinks.Any(l =>
                 l.DisplayLabel.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                 l.MatchValue.Contains(query, StringComparison.OrdinalIgnoreCase)));

        // The edited note is listed even when the filters would hide it, so the editor keeps its slot.
        var filtered = allNotes
            .Where(n => PassesFilters(n) || n.Id == editingId)
            .ToList();
        var listed = filtered.Where(n => !relatedIds.Contains(n.Id)).ToList();

        NoteCountText.Text = listed.Count.ToString();

        var cardItems = listed
            .Select(n => new NoteCardItem(
                n,
                isOpenInWindow: _manager.IsNoteOpenInWindow(n.Id),
                isEditing: n.Id == editingId))
            .ToList();
        RecentNotesList.ItemsSource = cardItems;

        // Not empty when every match is already listed above.
        if (filtered.Count == 0)
        {
            EmptyStatePanel.Visibility = Visibility.Visible;
            if (!string.IsNullOrWhiteSpace(query))
            {
                EmptyStateTitle.Text = "No matches";
                EmptyStateSubtitle.Text = $"No notes contain \"{query}\".";
            }
            else if (!string.IsNullOrWhiteSpace(_selectedColorFilter))
            {
                EmptyStateTitle.Text = "No notes with this color";
                EmptyStateSubtitle.Text = "Click the same color again to clear the filter.";
            }
            else
            {
                (EmptyStateTitle.Text, EmptyStateSubtitle.Text) = _statusFilter switch
                {
                    HubStatusFilter.Archived => ("No archived notes", "Notes you archive will appear here."),
                    HubStatusFilter.Linked => ("No linked notes", "Link a note to an app, file, or website to see it here."),
                    _ => ("No notes yet", "Click \"+ Note\" above to create your first one.")
                };
            }
        }
        else
        {
            EmptyStatePanel.Visibility = Visibility.Collapsed;
        }
    }

    // =========================================================================
    // Inline Note Editor Lifecycle & WebView2 Bridge (Zero White Flash)
    // =========================================================================

    public void StartNewInlineNote()
    {
        _manager.RefreshLastExternalContextIfEmpty();
        var note = _manager.CreateInlineNote();
        OpenInlineNote(note, focusEditor: true);
    }

    private async void OpenInlineNote(StickyNote note, bool focusEditor, Border? sourceCard = null)
    {
        var seq = ++_openInlineSequence;

        // Measured before anything rebuilds the lists: the editor grows out of this card.
        var fromHeight = sourceCard?.ActualHeight ?? InlineCollapsedHeight;
        var anchorTop = sourceCard?.TranslatePoint(default, MainScrollViewer).Y;

        if (_inlineNote is not null && !string.Equals(_inlineNote.Id, note.Id, StringComparison.Ordinal))
        {
            await FlushInlineEditorScriptAsync();
            if (seq != _openInlineSequence)
            {
                return;
            }
        }

        var latest = _manager.GetNoteById(note.Id) ?? note;
        var previousId = _inlineNote?.Id;
        var previousList = InlineHostList;
        if (previousId != latest.Id)
        {
            _inlineHostRelated = null;
        }
        _inlineNote = latest;
        _inlineAnchorTop = null;
        _lastSyncedInlineMarkdown = latest.ContentMarkdown ?? string.Empty;
        _pendingInlineFocus = focusEditor;
        _inlineHasCustomTitle = !MarkdownPreviewHelper.IsAutoDerivedTitle(latest.Title, _lastSyncedInlineMarkdown);

        ApplyInlineEditorTheme(latest.ColorTheme);
        UpdateInlineSourceUi();

        InlineEditorCard.Visibility = Visibility.Visible;
        InlineEditorWebView.Visibility = Visibility.Hidden;

        _manager.WebViewEnvironment.ApplyWebViewBackground(InlineEditorWebView, latest.ColorTheme);
        RefreshNotesLists();
        UpdateLayout();

        if (previousId != latest.Id)
        {
            if (previousId is not null)
            {
                AnimateCardCollapse(previousList, previousId);
            }

            AnimateEditorExpand(fromHeight, anchorTop);
        }

        if (!_inlineWebViewInitialized && !_inlineWebViewInitializing)
        {
            _inlineWebViewInitializing = true;
            try
            {
                await _manager.WebViewEnvironment.InitializeWebViewAsync(
                    InlineEditorWebView,
                    latest.ColorTheme,
                    compact: true);

                if (InlineEditorWebView.CoreWebView2 is not null)
                {
                    InlineEditorWebView.CoreWebView2.WebMessageReceived += OnInlineEditorMessageReceived;
                }

                _inlineWebViewInitialized = true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[HubWindow] Inline WebView2 init error: {ex.Message}");
            }
            finally
            {
                _inlineWebViewInitializing = false;
            }
        }
        else if (_inlineEditorReady)
        {
            LoadCurrentNoteIntoInlineEditor();
        }
    }

    private void LoadCurrentNoteIntoInlineEditor()
    {
        if (_inlineNote is null || !_inlineEditorReady)
        {
            return;
        }

        var palette = NoteThemePalette.Get(_inlineNote.ColorTheme);
        _manager.WebViewEnvironment.ApplyWebViewBackground(InlineEditorWebView, palette.Key);

        PostToInlineEditor(new
        {
            type = "setTypography",
            fontFamily = _inlineNote.FontFamily,
            fontSize = _inlineNote.FontSize
        });

        var shouldFocus = _pendingInlineFocus;
        _pendingInlineFocus = false;

        _lastSyncedInlineMarkdown = _inlineNote.ContentMarkdown ?? string.Empty;
        PostToInlineEditor(new
        {
            type = "load",
            noteId = _inlineNote.Id,
            markdown = _lastSyncedInlineMarkdown,
            theme = palette.Key,
            focus = shouldFocus,
            doubleClickMs = _lastCardClick is { } click && click.Note.Id == _inlineNote.Id
                ? Math.Max(0, InputMetricsHelper.GetDoubleClickTimeMs() - (DateTime.UtcNow - click.AtUtc).TotalMilliseconds)
                : 0
        });

        // Reveal WebView2 after TipTap paints the themed document (prevents any white or stale flash)
        var targetNoteId = _inlineNote.Id;
        Dispatcher.BeginInvoke(async () =>
        {
            await Task.Delay(35);
            if (_inlineNote is not null &&
                string.Equals(_inlineNote.Id, targetNoteId, StringComparison.Ordinal) &&
                InlineEditorCard.Visibility == Visibility.Visible)
            {
                _inlineRevealPending = shouldFocus;
                if (!_inlineExpanding)
                {
                    RevealInlineWebView();
                }
                else
                {
                    _inlineRevealWaiting = true;
                }
            }
        }, DispatcherPriority.Loaded);
    }

    private void RevealInlineWebView()
    {
        _inlineRevealWaiting = false;
        InlineEditorWebView.Visibility = Visibility.Visible;
        InlineEditorWebView.UpdateWindowPos(); // See StickyNoteWindow.RevealEditor
        _inlineWebViewClip = default;
        ClipInlineWebView();
        if (_inlineRevealPending)
        {
            _inlineRevealPending = false;
            InlineEditorWebView.Focus();
            PostToInlineEditor(new { type = "focus" });
        }
    }

    // The hosted window ignores the ScrollViewer's clipping, so it is cut to the visible part here.
    private void ClipInlineWebView()
    {
        var web = InlineEditorWebView;
        if (_inlineNote is null || web.Handle == IntPtr.Zero || !web.IsVisible || web.ActualHeight <= 0)
        {
            return;
        }

        var origin = web.PointToScreen(default);
        var corner = web.PointToScreen(new System.Windows.Point(web.ActualWidth, web.ActualHeight));
        var viewTop = MainScrollViewer.PointToScreen(default).Y;
        var viewBottom = MainScrollViewer.PointToScreen(new System.Windows.Point(0, MainScrollViewer.ActualHeight)).Y;

        var top = (int)Math.Round(Math.Clamp(viewTop - origin.Y, 0, corner.Y - origin.Y));
        var bottom = (int)Math.Round(Math.Clamp(viewBottom - origin.Y, top, corner.Y - origin.Y));
        var clip = ((int)Math.Round(corner.X - origin.X), top, bottom);
        if (clip != _inlineWebViewClip)
        {
            _inlineWebViewClip = clip;
            WindowClipHelper.Clip(web.Handle, 0, clip.top, clip.Item1, clip.bottom);
        }
    }

    private async Task CloseInlineEditorAsync(bool save)
    {
        InlineMorePopup.IsOpen = false;
        var closingNote = _inlineNote;

        if (save)
        {
            await FlushInlineEditorScriptAsync();
        }

        if (!ReferenceEquals(_inlineNote, closingNote))
        {
            return;
        }

        CloseInlineEditorImmediate();
    }

    private void CloseInlineEditorImmediate()
    {
        var closingId = _inlineNote?.Id;
        var closingList = InlineHostList;

        InlineMorePopup.IsOpen = false;
        InlineEditorWebView.Visibility = Visibility.Hidden;
        InlineEditorCard.Visibility = Visibility.Collapsed;
        _inlineNote = null;
        _inlineHostRelated = null;
        _inlineAnchorTop = null;
        _inlineExpanding = false;
        _inlineRevealWaiting = false;
        _lastSyncedInlineMarkdown = string.Empty;
        ResetInlineFormatButtonStates();
        RefreshNotesLists();

        if (closingId is not null)
        {
            UpdateLayout();
            AnimateCardCollapse(closingList, closingId);
        }
    }

    // =========================================================================
    // In-place placement & animation
    // =========================================================================

    private ItemsControl InlineHostList => _inlineHostRelated == true ? RelatedNotesList : RecentNotesList;

    private double InlineEditorHeight => (double)FindResource("InlineEditorHeight");

    private static Border? FindCard(ItemsControl list, string noteId)
    {
        var item = list.Items.OfType<NoteCardItem>().FirstOrDefault(c => c.Note.Id == noteId);
        if (item is null ||
            list.ItemContainerGenerator.ContainerFromItem(item) is not ContentPresenter { ContentTemplate: { } template } presenter)
        {
            return null;
        }

        presenter.ApplyTemplate();
        return template.FindName("CardBorder", presenter) as Border;
    }

    private void PositionInlineEditor()
    {
        if (_inlineNote is null ||
            FindCard(InlineHostList, _inlineNote.Id) is not { } slot ||
            !slot.IsDescendantOf(MainScrollContent))
        {
            return;
        }

        var top = slot.TranslatePoint(default, MainScrollContent).Y;
        if (Math.Abs(InlineEditorCard.Margin.Top - top) > 0.5)
        {
            InlineEditorCard.Margin = new Thickness(0, top, 0, 0);
        }

        // While the card above folds, scroll with it so the clicked note stays under the pointer.
        if (_inlineAnchorTop is { } anchor)
        {
            var drift = slot.TranslatePoint(default, MainScrollViewer).Y - anchor;
            var offset = Math.Clamp(MainScrollViewer.VerticalOffset + drift, 0, MainScrollViewer.ScrollableHeight);
            if (Math.Abs(offset - MainScrollViewer.VerticalOffset) > 0.5)
            {
                MainScrollViewer.ScrollToVerticalOffset(offset);
            }
        }
    }

    private void AnimateEditorExpand(double fromHeight, double? anchorTop)
    {
        _inlineExpanding = false;
        if (_inlineNote is null || FindCard(InlineHostList, _inlineNote.Id) is not { } slot)
        {
            return;
        }

        _inlineAnchorTop = anchorTop;
        _inlineExpanding = true;
        PositionInlineEditor();

        var height = InlineEditorHeight;
        AnimateHeight(slot, fromHeight, height);
        AnimateHeight(InlineEditorCard, fromHeight, height, () =>
        {
            _inlineAnchorTop = null;
            _inlineExpanding = false;
            InlineEditorCard.BringIntoView();
            if (_inlineRevealWaiting)
            {
                RevealInlineWebView();
            }
        });
    }

    private void AnimateCardCollapse(ItemsControl list, string noteId)
    {
        if (FindCard(list, noteId) is { } card && card.ActualHeight > 0)
        {
            AnimateHeight(card, InlineEditorHeight, card.ActualHeight);
        }
    }

    private static void AnimateHeight(FrameworkElement element, double from, double to, Action? completed = null)
    {
        var animation = new DoubleAnimation(from, to, SystemParameters.ClientAreaAnimation ? InlineResizeDuration : TimeSpan.Zero)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        };
        if (completed is not null)
        {
            animation.Completed += (_, _) => completed();
        }
        element.BeginAnimation(HeightProperty, animation);
    }

    private void ForgetNoteOrder()
    {
        _noteOrder.Clear();
        _relatedOrder.Clear();
    }

    private async Task FlushInlineEditorScriptAsync()
    {
        if (_inlineNote is null)
        {
            return;
        }

        var noteToFlush = _inlineNote;
        var hadCustomTitle = _inlineHasCustomTitle;

        if (_inlineEditorReady && InlineEditorWebView.CoreWebView2 is not null)
        {
            try
            {
                var scriptTask = InlineEditorWebView.CoreWebView2.ExecuteScriptAsync(
                    $"window.flushEditor ? window.flushEditor({JsonSerializer.Serialize(noteToFlush.Id)}) : null");
                var completed = await Task.WhenAny(scriptTask, Task.Delay(250));
                if (completed == scriptTask)
                {
                    var rawResult = await scriptTask;
                    if (!string.IsNullOrWhiteSpace(rawResult) &&
                        !string.Equals(rawResult, "null", StringComparison.Ordinal))
                    {
                        var md = JsonSerializer.Deserialize<string>(rawResult);
                        if (md is not null)
                        {
                            noteToFlush.ContentMarkdown = md;
                            if (ReferenceEquals(_inlineNote, noteToFlush))
                            {
                                _lastSyncedInlineMarkdown = md;
                            }

                            if (!hadCustomTitle)
                            {
                                noteToFlush.Title = MarkdownPreviewHelper.DeriveTitle(md);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[HubWindow] Flush inline editor script error: {ex.Message}");
            }
        }

        FlushInlineNoteSave(noteToFlush);
    }

    private void FlushInlineEditorSyncForShutdown()
    {
        if (_inlineNote is null)
        {
            return;
        }

        if (!_inlineEditorReady || InlineEditorWebView.CoreWebView2 is null)
        {
            FlushInlineNoteSave(_inlineNote);
            return;
        }

        var frame = new DispatcherFrame();
        var flushTask = FlushInlineEditorScriptAsync();
        _ = flushTask.ContinueWith(
            _ => frame.Continue = false,
            TaskScheduler.Default);

        var timeoutTimer = new DispatcherTimer(DispatcherPriority.Send)
        {
            Interval = TimeSpan.FromMilliseconds(300)
        };
        timeoutTimer.Tick += (_, _) =>
        {
            timeoutTimer.Stop();
            frame.Continue = false;
        };
        timeoutTimer.Start();

        try
        {
            Dispatcher.PushFrame(frame);
        }
        finally
        {
            timeoutTimer.Stop();
        }
    }

    private void FlushInlineNoteSave(StickyNote? note = null)
    {
        var target = note ?? _inlineNote;
        if (target is null)
        {
            return;
        }

        _isSyncingInlineEdit = true;
        try
        {
            _manager.SyncFromInlineEditor(target);
        }
        finally
        {
            _isSyncingInlineEdit = false;
        }
    }

    private void OnInlineEditorMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            if (!doc.RootElement.TryGetProperty("type", out var typeProp))
            {
                return;
            }

            switch (typeProp.GetString())
            {
                case "popOut":
                    if (_inlineNote is not null)
                    {
                        _ = PopOutNoteAsync(_inlineNote);
                    }
                    break;

                case "ready":
                    _inlineEditorReady = true;
                    if (_inlineNote is not null)
                    {
                        LoadCurrentNoteIntoInlineEditor();
                    }
                    break;

                case "contentChanged":
                {
                    if (!doc.RootElement.TryGetProperty("markdown", out var mdProp))
                    {
                        break;
                    }

                    var msgNoteId = doc.RootElement.TryGetProperty("noteId", out var idProp)
                        ? idProp.GetString()
                        : null;

                    StickyNote? targetNote = null;
                    var isCurrentInline = false;

                    if (!string.IsNullOrWhiteSpace(msgNoteId))
                    {
                        if (_inlineNote is not null &&
                            string.Equals(_inlineNote.Id, msgNoteId, StringComparison.Ordinal))
                        {
                            targetNote = _inlineNote;
                            isCurrentInline = true;
                        }
                        else
                        {
                            targetNote = _manager.GetNoteById(msgNoteId);
                        }
                    }
                    else if (_inlineNote is not null)
                    {
                        targetNote = _inlineNote;
                        isCurrentInline = true;
                    }

                    if (targetNote is null)
                    {
                        break;
                    }

                    var md = mdProp.GetString() ?? string.Empty;
                    if (isCurrentInline)
                    {
                        targetNote.ContentMarkdown = md;
                        _lastSyncedInlineMarkdown = md;

                        if (!_inlineHasCustomTitle)
                        {
                            targetNote.Title = MarkdownPreviewHelper.DeriveTitle(md);
                        }
                    }
                    else
                    {
                        var wasAutoTitle = MarkdownPreviewHelper.IsAutoDerivedTitle(
                            targetNote.Title,
                            targetNote.ContentMarkdown);
                        targetNote.ContentMarkdown = md;
                        if (wasAutoTitle)
                        {
                            targetNote.Title = MarkdownPreviewHelper.DeriveTitle(md);
                        }
                    }

                    _isSyncingInlineEdit = true;
                    try
                    {
                        _manager.SyncFromInlineEditor(targetNote);
                    }
                    finally
                    {
                        _isSyncingInlineEdit = false;
                    }
                    break;
                }

                case "selectionState":
                    UpdateInlineFormatActiveStates(doc.RootElement);
                    break;

                case "openExternalUrl":
                    if (doc.RootElement.TryGetProperty("url", out var urlProp))
                    {
                        TryOpenExternalUrl(urlProp.GetString());
                    }
                    break;

                case "saveImageDataUrl":
                {
                    var imgNoteId = doc.RootElement.TryGetProperty("noteId", out var imgIdProp)
                        ? imgIdProp.GetString()
                        : _inlineNote?.Id;

                    if (string.IsNullOrWhiteSpace(imgNoteId) ||
                        _inlineNote is null ||
                        !string.Equals(_inlineNote.Id, imgNoteId, StringComparison.Ordinal))
                    {
                        break;
                    }

                    var dataUrl = doc.RootElement.TryGetProperty("dataUrl", out var dProp) ? dProp.GetString() : null;
                    var mimeType = doc.RootElement.TryGetProperty("mimeType", out var mProp)
                        ? mProp.GetString() ?? "image/png"
                        : "image/png";

                    if (!string.IsNullOrWhiteSpace(dataUrl))
                    {
                        var saved = _manager.WebViewEnvironment.SaveDataUrlImageWithMetadata(dataUrl, mimeType);
                        _manager.RegisterAttachment(new NoteAttachment
                        {
                            NoteId = imgNoteId,
                            RelativePath = saved.RelativePath,
                            MimeType = saved.MimeType,
                            SizeBytes = saved.SizeBytes
                        });
                        PostToInlineEditor(new { type = "insertImage", src = saved.VirtualUrl });
                    }
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[HubWindow] Inline editor bridge error: {ex.Message}");
        }
    }

    private static void TryOpenExternalUrl(string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl) || !Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var uri))
        {
            return;
        }

        if (!uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
            !uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (uri.Host.Equals(SharedWebViewEnvironment.EditorHostName, StringComparison.OrdinalIgnoreCase) ||
            uri.Host.Equals(SharedWebViewEnvironment.AttachmentsHostName, StringComparison.OrdinalIgnoreCase))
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
            Debug.WriteLine($"[HubWindow] Failed to open external URL '{uri.AbsoluteUri}': {ex.Message}");
        }
    }

    private void PostToInlineEditor(object payload)
    {
        if (!_inlineEditorReady || InlineEditorWebView.CoreWebView2 is null)
        {
            return;
        }

        var json = JsonSerializer.Serialize(payload);
        InlineEditorWebView.CoreWebView2.PostWebMessageAsJson(json);
    }

    private void ApplyInlineEditorTheme(string? colorKey)
    {
        var palette = NoteThemePalette.Get(colorKey);
        _inlineTheme = palette;

        InlineEditorCard.Background = palette.BodyBrush;
        InlineEditorCard.BorderBrush = palette.BorderBrush;
        InlineAccentStripe.Background = palette.CardAccentBrush;

        Resources["InlineActionHoverBrush"] = palette.IsDark
            ? BrushArgb(0x20, 0xFF, 0xFF, 0xFF)
            : BrushArgb(0x16, 0x00, 0x00, 0x00);
        Resources["InlineActionPressedBrush"] = palette.IsDark
            ? BrushArgb(0x30, 0xFF, 0xFF, 0xFF)
            : BrushArgb(0x24, 0x00, 0x00, 0x00);
        Resources["InlineFormatActiveBgBrush"] = palette.IsDark
            ? BrushArgb(0x44, 0x60, 0xCD, 0xFF)
            : BrushArgb(0x30, 0x00, 0x67, 0xC0);
        Resources["InlineFormatActiveHoverBgBrush"] = palette.IsDark
            ? BrushArgb(0x5A, 0x60, 0xCD, 0xFF)
            : BrushArgb(0x44, 0x00, 0x67, 0xC0);
        Resources["InlineFormatActiveBorderBrush"] = palette.IsDark
            ? BrushArgb(0xAA, 0x60, 0xCD, 0xFF)
            : BrushArgb(0x99, 0x00, 0x67, 0xC0);
        Resources["InlineBottomBorderBrush"] = palette.IsDark
            ? BrushArgb(0x24, 0xFF, 0xFF, 0xFF)
            : BrushArgb(0x18, 0x00, 0x00, 0x00);

        InlineSourceLabel.Foreground = palette.MutedForegroundBrush;
        InlineSourcePill.Background = palette.SourcePillBrush;
        InlineClearSourceButton.Foreground = palette.MutedForegroundBrush;
        InlineLinkCurrentButton.Foreground = palette.MutedForegroundBrush;
        InlineLinkCurrentText.Foreground = palette.MutedForegroundBrush;

        InlineMoreButton.Foreground = palette.ForegroundBrush;
        InlinePopOutButton.Foreground = palette.ForegroundBrush;
        InlineBoldBtn.Foreground = palette.ForegroundBrush;
        InlineItalicBtn.Foreground = palette.ForegroundBrush;
        InlineUnderlineBtn.Foreground = palette.ForegroundBrush;
        InlineStrikeBtn.Foreground = palette.ForegroundBrush;
        InlineBulletBtn.Foreground = palette.ForegroundBrush;
        InlineTaskBtn.Foreground = palette.ForegroundBrush;
        InlineDoneButton.Foreground = palette.ForegroundBrush;

        ApplyInlineFormatActiveStates(_lastInlineSelectionState);
        UpdateInlineSourceUi();
        BuildInlineMoreColorSwatches();
    }

    private void UpdateInlineSourceUi()
    {
        if (_inlineNote is null)
        {
            InlineSourceContainer.Visibility = Visibility.Collapsed;
            InlineLinkCurrentButton.Visibility = Visibility.Collapsed;
            return;
        }

        InlineArchivePopupText.Text = _inlineNote.IsArchived ? "Restore note" : "Archive note";

        var source = _inlineNote.ContextLinks.FirstOrDefault();
        if (source is not null)
        {
            var display = SourceIconHelper.GetSourceDisplayText(source);
            var icon = SourceIconHelper.DecodeIcon(source.IconBase64);
            var isWeb = SourceIconHelper.IsWebUrl(source);

            InlineSourceIcon.Source = icon;
            InlineSourceIcon.Visibility = icon is not null ? Visibility.Visible : Visibility.Collapsed;
            InlineSourceText.Text = display;
            InlineSourceText.ToolTip = isWeb ? $"{display}\n{source.MatchValue}" : display;
            InlineSourceText.TextDecorations = isWeb ? TextDecorations.Underline : null;
            InlineSourceText.Foreground = isWeb ? _inlineTheme.SourceLinkBrush : _inlineTheme.ForegroundBrush;

            InlineSourceContainer.Visibility = Visibility.Visible;
            InlineLinkCurrentButton.Visibility = Visibility.Collapsed;
            return;
        }

        InlineSourceContainer.Visibility = Visibility.Collapsed;

        var ctx = !_manager.LastExternalContext.IsEmpty ? _manager.LastExternalContext : _currentContext;
        if (!ctx.IsEmpty)
        {
            var ctxIcon = SourceIconHelper.DecodeIcon(ctx.IconBase64);
            InlineLinkCurrentIcon.Source = ctxIcon;
            InlineLinkCurrentIcon.Visibility = ctxIcon is not null ? Visibility.Visible : Visibility.Collapsed;
            InlineLinkCurrentText.Text = $"Link to {ctx.DisplayTitle}";
            InlineLinkCurrentButton.ToolTip = $"Link this note to \"{ctx.DisplayTitle}\"";
            InlineLinkCurrentButton.Visibility = Visibility.Visible;
        }
        else
        {
            InlineLinkCurrentButton.Visibility = Visibility.Collapsed;
        }
    }

    private void BuildInlineMoreColorSwatches()
    {
        InlineColorSwatchesPanel.Children.Clear();
        var activeRing = _isDark ? BrushRgb(0x60, 0xCD, 0xFF) : BrushRgb(0x00, 0x67, 0xC0);
        var swatchButtonStyle = (Style)FindResource("HubColorSwatchButtonStyle");

        foreach (var theme in NoteThemePalette.All)
        {
            var isCurrent = _inlineNote is not null &&
                            string.Equals(_inlineNote.ColorTheme, theme.Key, StringComparison.OrdinalIgnoreCase);

            var dot = new Ellipse
            {
                Width = 18,
                Height = 18,
                Fill = theme.SwatchBrush,
                Stroke = theme.IsDark ? BrushArgb(0x55, 0xFF, 0xFF, 0xFF) : BrushArgb(0x28, 0x00, 0x00, 0x00),
                StrokeThickness = 1
            };

            var ring = new Border
            {
                Width = 24,
                Height = 24,
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(isCurrent ? 2 : 0),
                BorderBrush = isCurrent ? activeRing : MediaBrushes.Transparent,
                Child = dot
            };

            var btn = new WpfButton
            {
                Style = swatchButtonStyle,
                Width = 26,
                Height = 26,
                Margin = new Thickness(2, 0, 2, 0),
                ToolTip = theme.DisplayName,
                Tag = theme.Key,
                Content = ring
            };
            btn.Click += InlineColorSwatch_Click;
            InlineColorSwatchesPanel.Children.Add(btn);
        }
    }

    private void UpdateInlineFormatActiveStates(JsonElement root)
    {
        _lastInlineSelectionState = new InlineSelectionState(
            Bold: GetJsonBool(root, "bold"),
            Italic: GetJsonBool(root, "italic"),
            Underline: GetJsonBool(root, "underline"),
            Strike: GetJsonBool(root, "strike"),
            BulletList: GetJsonBool(root, "bulletList"),
            TaskList: GetJsonBool(root, "taskList"));
        ApplyInlineFormatActiveStates(_lastInlineSelectionState);
    }

    private void ApplyInlineFormatActiveStates(InlineSelectionState state)
    {
        FormatButtonState.SetIsActive(InlineBoldBtn, state.Bold);
        FormatButtonState.SetIsActive(InlineItalicBtn, state.Italic);
        FormatButtonState.SetIsActive(InlineUnderlineBtn, state.Underline);
        FormatButtonState.SetIsActive(InlineStrikeBtn, state.Strike);
        FormatButtonState.SetIsActive(InlineBulletBtn, state.BulletList);
        FormatButtonState.SetIsActive(InlineTaskBtn, state.TaskList);
    }

    private void ResetInlineFormatButtonStates()
    {
        _lastInlineSelectionState = default;
        ApplyInlineFormatActiveStates(_lastInlineSelectionState);
    }

    private static bool GetJsonBool(JsonElement root, string name) =>
        root.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.True;

    // =========================================================================
    // Filter Controls & Swatches
    // =========================================================================

    private void BuildColorFilterSwatches()
    {
        ColorSwatchesPanel.Children.Clear();
        _colorSwatches.Clear();

        var swatchButtonStyle = (Style)FindResource("HubColorSwatchButtonStyle");

        foreach (var theme in NoteThemePalette.All)
        {
            var dot = new Ellipse
            {
                Width = 12,
                Height = 12,
                Fill = theme.SwatchBrush,
                StrokeThickness = 1
            };

            var ring = new Border
            {
                Width = 18,
                Height = 18,
                CornerRadius = new CornerRadius(9),
                BorderThickness = new Thickness(2),
                BorderBrush = MediaBrushes.Transparent,
                Background = MediaBrushes.Transparent,
                Child = dot
            };

            var button = new WpfButton
            {
                Style = swatchButtonStyle,
                Tag = theme.Key,
                ToolTip = $"Filter by {theme.DisplayName}",
                Margin = new Thickness(0, 0, 5, 0),
                Content = ring
            };
            button.Click += ColorFilterSwatch_Click;

            _colorSwatches[theme.Key] = (ring, dot);
            ColorSwatchesPanel.Children.Add(button);
        }
    }

    private void UpdateFilterVisuals()
    {
        var activeBg = (SolidColorBrush)Resources["HubChipActiveBgBrush"];
        var activeFg = (SolidColorBrush)Resources["HubChipActiveFgBrush"];
        var inactiveFg = (SolidColorBrush)Resources["HubSubtleTextBrush"];
        var accentRing = (SolidColorBrush)Resources["HubSearchFocusBorderBrush"];

        ApplyChipState(FilterAllButton, _statusFilter == HubStatusFilter.All, activeBg, activeFg, inactiveFg);
        ApplyChipState(FilterLinkedButton, _statusFilter == HubStatusFilter.Linked, activeBg, activeFg, inactiveFg);
        ApplyChipState(FilterArchivedButton, _statusFilter == HubStatusFilter.Archived, activeBg, activeFg, inactiveFg);

        var dotBorder = _isDark ? BrushArgb(0x48, 0xFF, 0xFF, 0xFF) : BrushArgb(0x30, 0x00, 0x00, 0x00);

        foreach (var (key, pair) in _colorSwatches)
        {
            var isSelected = string.Equals(_selectedColorFilter, key, StringComparison.OrdinalIgnoreCase);
            pair.Ring.BorderBrush = isSelected ? accentRing : MediaBrushes.Transparent;
            pair.Dot.Stroke = dotBorder;
        }

        var hasActiveFilter = _statusFilter != HubStatusFilter.All || !string.IsNullOrWhiteSpace(_selectedColorFilter);
        FilterActiveDot.Visibility = hasActiveFilter ? Visibility.Visible : Visibility.Collapsed;
    }

    private static void ApplyChipState(
        WpfButton button,
        bool isActive,
        SolidColorBrush activeBg,
        SolidColorBrush activeFg,
        SolidColorBrush inactiveFg)
    {
        button.Background = isActive ? activeBg : MediaBrushes.Transparent;
        button.Foreground = isActive ? activeFg : inactiveFg;
        button.FontWeight = isActive ? FontWeights.SemiBold : FontWeights.Medium;
    }

    private void AnimateEntrance()
    {
        RootBorder.BeginAnimation(UIElement.OpacityProperty, null);
        RootContentTranslate.BeginAnimation(TranslateTransform.YProperty, null);

        RootBorder.Opacity = 1.0;
        RootContentTranslate.Y = 0.0;

        var duration = new Duration(TimeSpan.FromMilliseconds(140));
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        var opacityAnim = new DoubleAnimation(0.0, 1.0, duration)
        {
            EasingFunction = ease,
            FillBehavior = FillBehavior.Stop
        };
        var slideAnim = new DoubleAnimation(10.0, 0.0, duration)
        {
            EasingFunction = ease,
            FillBehavior = FillBehavior.Stop
        };

        RootBorder.BeginAnimation(UIElement.OpacityProperty, opacityAnim);
        RootContentTranslate.BeginAnimation(TranslateTransform.YProperty, slideAnim);
    }

    private async Task PopOutNoteAsync(StickyNote note)
    {
        if (_inlineNote is not null && string.Equals(_inlineNote.Id, note.Id, StringComparison.Ordinal))
        {
            var target = _inlineNote;
            await CloseInlineEditorAsync(save: true);
            note = target;
        }

        if (note.IsArchived)
        {
            _manager.SetArchived(note, false);
        }

        _manager.OpenOrFocusNote(note);
    }

    private void ConfirmAndDeleteNote(StickyNote note)
    {
        var confirmed = FluentConfirmDialog.Show(
            this,
            "Delete note",
            "Are you sure you want to delete this note? This action cannot be undone.",
            confirmText: "Delete",
            cancelText: "Cancel",
            isDanger: true,
            isDark: _isDark);

        if (!confirmed)
        {
            if (_inlineNote is not null && InlineEditorCard.Visibility == Visibility.Visible)
            {
                InlineEditorWebView.Focus();
            }
            return;
        }

        if (_inlineNote is not null && string.Equals(_inlineNote.Id, note.Id, StringComparison.Ordinal))
        {
            CloseInlineEditorImmediate();
        }

        _manager.DeleteNote(note.Id);
    }

    // =========================================================================
    // Header & Menu Event Handlers
    // =========================================================================

    private void Window_PreviewKeyDown(object sender, WpfKeyEventArgs e)
    {
        if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            SearchPanel.Visibility = Visibility.Visible;
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && SearchPanel.Visibility == Visibility.Visible && SearchBox.IsKeyboardFocusWithin)
        {
            if (!string.IsNullOrEmpty(SearchBox.Text))
            {
                SearchBox.Clear();
            }
            else
            {
                SearchPanel.Visibility = Visibility.Collapsed;
            }
            e.Handled = true;
        }
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed &&
            !_dockHelper.IsDocked &&
            !IsInsideButton(e.OriginalSource as DependencyObject))
        {
            var (left, top) = (Left, Top);
            DragMove();

            // DragMove swallows the mouse-up, so a click that did not move the window is handled here.
            if (Left == left && Top == top)
            {
                CloseInlineEditorAfterClick();
            }
        }
    }

    // As in Microsoft Sticky Notes, clicking in the Hub outside the note being edited ends the edit.
    // The close waits for the mouse-up so the button under the pointer still gets its click before
    // the editor card collapses and moves it.
    private void Window_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_lastCardClick is { } click &&
            e.ChangedButton == MouseButton.Left &&
            (DateTime.UtcNow - click.AtUtc).TotalMilliseconds <= InputMetricsHelper.GetDoubleClickTimeMs() &&
            (e.GetPosition(this) - click.Position).Length < 5)
        {
            _lastCardClick = null;
            _pressStartedOutsideInlineEditor = false;
            e.Handled = true;
            _ = PopOutNoteAsync(click.Note);
            return;
        }

        _lastCardClick = null;
        _pressStartedOutsideInlineEditor = !KeepsInlineEditorOpen(e.OriginalSource as DependencyObject);
    }

    private void Window_PreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_pressStartedOutsideInlineEditor)
        {
            CloseInlineEditorAfterClick();
        }
    }

    private bool KeepsInlineEditorOpen(DependencyObject? source)
    {
        var current = source;
        while (current is not null)
        {
            // Note cards switch the editor to their own note, and scrolling is not leaving the note.
            if (ReferenceEquals(current, InlineEditorCard) ||
                current is System.Windows.Controls.Primitives.ScrollBar or FrameworkElement { DataContext: NoteCardItem })
            {
                return true;
            }

            // The logical parent bridges the editor's color popup back to the card.
            current = (current is Visual ? VisualTreeHelper.GetParent(current) : null)
                ?? LogicalTreeHelper.GetParent(current);
        }
        return false;
    }

    private void CloseInlineEditorAfterClick()
    {
        _pressStartedOutsideInlineEditor = false;
        if (_inlineNote is null)
        {
            return;
        }

        var sequence = _openInlineSequence;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, async () =>
        {
            // The click may have opened another note in the meantime ("+ Note").
            if (sequence == _openInlineSequence && _inlineNote is not null)
            {
                await CloseInlineEditorAsync(save: true);
            }
        });
    }

    private static bool IsInsideButton(DependencyObject? source)
    {
        var current = source;
        while (current is not null)
        {
            if (current is WpfButton)
            {
                return true;
            }
            current = VisualTreeHelper.GetParent(current);
        }
        return false;
    }

    private void HubMenuButton_Click(object sender, RoutedEventArgs e)
    {
        if (HubMoreMenu is not null)
        {
            FluentThemeResources.Apply(HubMoreMenu, _isDark);
            HubMoreMenu.PlacementTarget = HubMenuButton;
            HubMoreMenu.Placement = PlacementMode.Bottom;
            HubMoreMenu.IsOpen = true;
        }
    }

    private void Settings_Click(object sender, RoutedEventArgs e) =>
        SettingsRequested?.Invoke(this, EventArgs.Empty);

    private void BringAllToFront_Click(object sender, RoutedEventArgs e) =>
        _manager.BringAllOpenNotesToFront();

    private void ToggleDock_Click(object sender, RoutedEventArgs e)
    {
        var width = _settingsService?.Current.HubDockedWidth ?? AppSettings.DefaultHubDockedWidth;
        _dockHelper.ToggleDock(DockEdge.Right, width);
    }

    private void ExitAppMenu_Click(object sender, RoutedEventArgs e) =>
        ExitAppRequested?.Invoke(this, EventArgs.Empty);

    private void MinimizeHub_Click(object sender, RoutedEventArgs e)
    {
        if (_dockHelper.IsDocked)
        {
            _dockHelper.SuspendForHideOrMinimize();
        }
        WindowState = WindowState.Minimized;
    }

    private async void HideHub_Click(object sender, RoutedEventArgs e) => await HideHubAsync();

    // =========================================================================
    // Inline Note Event Handlers
    // =========================================================================

    private void NewInlineNote_Click(object sender, RoutedEventArgs e) => StartNewInlineNote();

    private void InlineSourceText_MouseEnter(object sender, WpfMouseEventArgs e)
    {
        if (_inlineNote?.ContextLinks.FirstOrDefault() is { } source && SourceIconHelper.IsWebUrl(source))
        {
            InlineSourceText.Foreground = _inlineTheme.SourceLinkHoverBrush;
        }
    }

    private void InlineSourceText_MouseLeave(object sender, WpfMouseEventArgs e)
    {
        if (_inlineNote?.ContextLinks.FirstOrDefault() is { } source && SourceIconHelper.IsWebUrl(source))
        {
            InlineSourceText.Foreground = _inlineTheme.SourceLinkBrush;
        }
    }

    private void InlineSourceText_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_inlineNote?.ContextLinks.FirstOrDefault() is { } source)
        {
            SourceIconHelper.TryActivateSource(source);
            e.Handled = true;
        }
    }

    private void InlineClearSource_Click(object sender, RoutedEventArgs e)
    {
        if (_inlineNote is null)
        {
            return;
        }

        _manager.ClearNoteSource(_inlineNote);
        UpdateInlineSourceUi();
    }

    private void InlineLinkCurrent_Click(object sender, RoutedEventArgs e)
    {
        if (_inlineNote is null)
        {
            return;
        }

        _manager.LinkNoteToCurrentContext(_inlineNote);
        UpdateInlineSourceUi();
    }

    private void InlineMorePopup_Closed(object? sender, EventArgs e)
    {
        _inlineMorePopupClosedUtc = DateTime.UtcNow;
    }

    private void InlineMoreButton_Click(object sender, RoutedEventArgs e)
    {
        if (InlineMorePopup.IsOpen)
        {
            InlineMorePopup.IsOpen = false;
            return;
        }

        if ((DateTime.UtcNow - _inlineMorePopupClosedUtc).TotalMilliseconds < 180)
        {
            return;
        }

        BuildInlineMoreColorSwatches();
        InlineMorePopup.IsOpen = true;
    }

    private void InlineColorSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (_inlineNote is null || sender is not WpfButton { Tag: string colorKey })
        {
            return;
        }

        InlineMorePopup.IsOpen = false;
        _isSyncingInlineEdit = true;
        try
        {
            _manager.UpdateNoteColor(_inlineNote, colorKey);
        }
        finally
        {
            _isSyncingInlineEdit = false;
        }

        ApplyInlineEditorTheme(colorKey);
        _manager.WebViewEnvironment.ApplyWebViewBackground(InlineEditorWebView, colorKey);
        PostToInlineEditor(new { type = "setTheme", theme = NoteThemePalette.Get(colorKey).Key });
        RefreshNotesLists();
    }

    private async void InlineArchive_Click(object sender, RoutedEventArgs e)
    {
        if (_inlineNote is null)
        {
            return;
        }

        InlineMorePopup.IsOpen = false;
        var note = _inlineNote;
        var nextArchived = !note.IsArchived;
        await CloseInlineEditorAsync(save: true);
        _manager.SetArchived(note, nextArchived);
    }

    private void InlineDelete_Click(object sender, RoutedEventArgs e)
    {
        if (_inlineNote is null)
        {
            return;
        }

        InlineMorePopup.IsOpen = false;
        ConfirmAndDeleteNote(_inlineNote);
    }

    private async void InlinePopOut_Click(object sender, RoutedEventArgs e)
    {
        if (_inlineNote is null)
        {
            return;
        }

        await PopOutNoteAsync(_inlineNote);
    }

    private void InlineFormat_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton { Tag: string command })
        {
            PostToInlineEditor(new { type = "format", command });
        }
    }

    private async void InlineDone_Click(object sender, RoutedEventArgs e) =>
        await CloseInlineEditorAsync(save: true);

    // =========================================================================
    // Search & Filter Event Handlers
    // =========================================================================

    private void SearchToggle_Click(object sender, RoutedEventArgs e)
    {
        if (SearchPanel.Visibility == Visibility.Visible)
        {
            if (!string.IsNullOrEmpty(SearchBox.Text))
            {
                SearchBox.Clear();
            }
            SearchPanel.Visibility = Visibility.Collapsed;
        }
        else
        {
            SearchPanel.Visibility = Visibility.Visible;
            SearchBox.Focus();
        }
    }

    private void FilterToggle_Click(object sender, RoutedEventArgs e)
    {
        FilterPanel.Visibility = FilterPanel.Visibility == Visibility.Visible
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    private void StatusFilter_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton { Tag: string tag } &&
            Enum.TryParse<HubStatusFilter>(tag, ignoreCase: true, out var filter) &&
            filter != _statusFilter)
        {
            _statusFilter = filter;
            UpdateFilterVisuals();
            RefreshNotesLists();
        }
    }

    private void ColorFilterSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton { Tag: string colorKey })
        {
            _selectedColorFilter = string.Equals(_selectedColorFilter, colorKey, StringComparison.OrdinalIgnoreCase)
                ? null
                : colorKey;
            UpdateFilterVisuals();
            RefreshNotesLists();
        }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var hasText = !string.IsNullOrEmpty(SearchBox.Text);
        SearchPlaceholder.Visibility = hasText ? Visibility.Collapsed : Visibility.Visible;
        ClearSearchButton.Visibility = hasText ? Visibility.Visible : Visibility.Collapsed;
        RefreshNotesLists();
    }

    private void ClearSearch_Click(object sender, RoutedEventArgs e)
    {
        SearchBox.Clear();
        SearchBox.Focus();
    }

    // =========================================================================
    // Note Card Interactions & Context Menu
    // =========================================================================

    private void CardSource_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Stop bubbling so clicking the Source link does not open the card inline.
        e.Handled = true;
    }

    private void CardSource_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: NoteCardItem card } && card.PrimarySource is not null)
        {
            SourceIconHelper.TryActivateSource(card.PrimarySource);
            e.Handled = true;
        }
    }

    private void CardBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border { DataContext: NoteCardItem card })
        {
            return;
        }

        if (IsInsideButton(e.OriginalSource as DependencyObject))
        {
            return;
        }

        _lastCardClick = (card.Note, e.GetPosition(this), DateTime.UtcNow);
        OpenInlineNote(card.Note, focusEditor: true, (Border)sender);
        e.Handled = true;
    }

    private void CardPopOutButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton { DataContext: NoteCardItem card })
        {
            _ = PopOutNoteAsync(card.Note);
            e.Handled = true;
        }
    }

    private void CardMoreButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not WpfButton { DataContext: NoteCardItem card } btn)
        {
            return;
        }

        var parent = VisualTreeHelper.GetParent(btn);
        while (parent is not null && parent is not Border { ContextMenu: not null })
        {
            parent = VisualTreeHelper.GetParent(parent);
        }

        if (parent is Border { ContextMenu: { } menu })
        {
            menu.DataContext = card;
            FluentThemeResources.Apply(menu, _isDark);
            PopulateColorSubmenu(menu, card);
            menu.PlacementTarget = btn;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        }

        e.Handled = true;
    }

    private void CardBorder_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is Border { DataContext: NoteCardItem card, ContextMenu: { } menu })
        {
            menu.DataContext = card;
            FluentThemeResources.Apply(menu, _isDark);
            PopulateColorSubmenu(menu, card);
        }
    }

    private void PopulateColorSubmenu(WpfContextMenu menu, NoteCardItem card)
    {
        var colorSubmenu = menu.Items
            .OfType<WpfMenuItem>()
            .FirstOrDefault(m => Equals(m.Tag, "ChangeColorSubmenu"));

        if (colorSubmenu is null)
        {
            return;
        }

        colorSubmenu.Items.Clear();

        var activeRing = _isDark ? BrushRgb(0x60, 0xCD, 0xFF) : BrushRgb(0x00, 0x67, 0xC0);

        foreach (var theme in NoteThemePalette.All)
        {
            var isCurrent = string.Equals(card.Note.ColorTheme, theme.Key, StringComparison.OrdinalIgnoreCase);
            var swatch = new Ellipse
            {
                Width = 12,
                Height = 12,
                Fill = theme.SwatchBrush,
                Stroke = isCurrent
                    ? activeRing
                    : (theme.IsDark ? BrushArgb(0x60, 0xFF, 0xFF, 0xFF) : BrushArgb(0x38, 0x00, 0x00, 0x00)),
                StrokeThickness = isCurrent ? 2 : 1
            };

            var item = new WpfMenuItem
            {
                Header = theme.DisplayName,
                Icon = swatch,
                FontWeight = isCurrent ? FontWeights.SemiBold : FontWeights.Normal,
                CommandParameter = new ColorChangeRequest(card.Note, theme.Key)
            };
            item.Click += CardChangeColorMenu_Click;
            colorSubmenu.Items.Add(item);
        }
    }

    private void CardEditInlineMenu_Click(object sender, RoutedEventArgs e)
    {
        if (ResolveNoteFromMenuItem(sender) is { } note)
        {
            OpenInlineNote(note, focusEditor: true, FindCard(RelatedNotesList, note.Id) ?? FindCard(RecentNotesList, note.Id));
        }
    }

    private void CardPopOutMenu_Click(object sender, RoutedEventArgs e)
    {
        if (ResolveNoteFromMenuItem(sender) is { } note)
        {
            _ = PopOutNoteAsync(note);
        }
    }

    private void CardChangeColorMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfMenuItem { CommandParameter: ColorChangeRequest request })
        {
            _manager.UpdateNoteColor(request.Note, request.ColorTheme);
        }
    }

    private async void CardArchiveMenu_Click(object sender, RoutedEventArgs e)
    {
        if (ResolveNoteFromMenuItem(sender) is { } note)
        {
            if (_inlineNote is not null && string.Equals(_inlineNote.Id, note.Id, StringComparison.Ordinal))
            {
                await CloseInlineEditorAsync(save: true);
            }

            _manager.SetArchived(note, !note.IsArchived);
        }
    }

    private void CardDeleteMenu_Click(object sender, RoutedEventArgs e)
    {
        if (ResolveNoteFromMenuItem(sender) is { } note)
        {
            ConfirmAndDeleteNote(note);
        }
    }

    private static StickyNote? ResolveNoteFromMenuItem(object sender)
    {
        if (sender is not WpfMenuItem item)
        {
            return null;
        }

        if (item.CommandParameter is StickyNote paramNote)
        {
            return paramNote;
        }

        if (item.DataContext is NoteCardItem card)
        {
            return card.Note;
        }

        return null;
    }

    // =========================================================================
    // Brush Helpers
    // =========================================================================

    private static SolidColorBrush BrushRgb(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(MediaColor.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private static SolidColorBrush BrushArgb(byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(MediaColor.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }
}
