using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using WinStickies.App.Services;
using WinStickies.Core.Models;
using WinStickies.Core.Services;
using WinStickies.Interop.Windowing;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using WpfButton = System.Windows.Controls.Button;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;
using WpfMenuItem = System.Windows.Controls.MenuItem;
using WpfMessageBox = System.Windows.MessageBox;

namespace WinStickies.App.Views;

/// <summary>
/// Official Windows Sticky Notes-styled notes hub docked near the bottom-right corner.
/// Closing the Hub (X or Alt+F4) hides it while keeping all open sticky notes alive.
/// </summary>
public partial class HubWindow : Window
{
    private enum HubStatusFilter
    {
        All,
        Open,
        Linked,
        Archived
    }

    private sealed record ColorChangeRequest(StickyNote Note, string ColorTheme);

    private readonly NoteWindowManager _manager;
    private readonly ContextMatcher _matcher = new();
    private readonly Dictionary<string, (Border Ring, Ellipse Dot)> _colorSwatches =
        new(StringComparer.OrdinalIgnoreCase);

    private ActiveContext _currentContext = ActiveContext.Empty;
    private HubStatusFilter _statusFilter = HubStatusFilter.All;
    private string? _selectedColorFilter;
    private bool _isDark;
    private WindowBackdropKind _desiredBackdrop = WindowBackdropKind.None;
    private bool _sourceInitialized;
    private bool _isShutdownClose;

    public event EventHandler? ExitAppRequested;
    public event EventHandler? SettingsRequested;

    public HubWindow(NoteWindowManager manager)
    {
        InitializeComponent();
        _manager = manager;

        BuildColorFilterSwatches();
        ApplyAppearance(isDark: false, backdropActive: false);

        SourceInitialized += (_, _) =>
        {
            _sourceInitialized = true;
            DwmHelper.ApplyRoundedCorners(this, smallRadius: false);
            ApplyDwmAndAppearance();
        };
        Loaded += (_, _) => DockBottomRight();
        Closing += OnHubClosing;
        _manager.NotesCatalogChanged += (_, _) => Dispatcher.Invoke(RefreshView);

        SearchBox.GotKeyboardFocus += (_, _) => UpdateSearchFocusVisual(focused: true);
        SearchBox.LostKeyboardFocus += (_, _) => UpdateSearchFocusVisual(focused: false);
    }

    /// <summary>
    /// Marks this window for real shutdown so Closing does not cancel into Hide().
    /// </summary>
    public void CloseForShutdown()
    {
        _isShutdownClose = true;
        Close();
    }

    private void OnHubClosing(object? sender, CancelEventArgs e)
    {
        if (!_isShutdownClose)
        {
            // Closing the Hub must NEVER close open sticky notes or quit the app.
            e.Cancel = true;
            Hide();
        }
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
                : (_isDark ? MediaColor.FromRgb(0x20, 0x20, 0x20) : MediaColor.FromRgb(0xFF, 0xFF, 0xFF));
        }

        ApplyAppearance(_isDark, backdropApplied);
    }

    public void ShowAndActivate()
    {
        if (!IsVisible)
        {
            RefreshView();
            Show();
            AnimateEntrance();
        }

        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
    }

    public void DockBottomRight()
    {
        var work = SystemParameters.WorkArea;
        Left = work.Right - Width - 16;
        Top = work.Bottom - Height - 16;
    }

    public void ToggleVisibility()
    {
        if (IsVisible)
        {
            Hide();
        }
        else
        {
            RefreshView();
            Show();
            AnimateEntrance();
            Activate();
        }
    }

    public void UpdateActiveContext(ActiveContext context)
    {
        _currentContext = context;
        _manager.LastExternalContext = context;
        Dispatcher.Invoke(RefreshView);
    }

    public void ApplyAppearance(bool isDark, bool backdropActive)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(() => ApplyAppearance(isDark, backdropActive));
            return;
        }

        _isDark = isDark;

        if (backdropActive)
        {
            Background = MediaBrushes.Transparent;
            RootBorder.Background = isDark
                ? BrushArgb(0x28, 0x20, 0x20, 0x20)
                : BrushArgb(0xC8, 0xFF, 0xFF, 0xFF);
            RootBorder.BorderBrush = isDark
                ? BrushArgb(0x2C, 0xFF, 0xFF, 0xFF)
                : BrushArgb(0x24, 0x00, 0x00, 0x00);
        }
        else
        {
            var surface = isDark ? BrushRgb(0x20, 0x20, 0x20) : BrushRgb(0xFF, 0xFF, 0xFF);
            Background = surface;
            RootBorder.Background = surface;
            RootBorder.BorderBrush = isDark ? BrushRgb(0x38, 0x38, 0x38) : BrushRgb(0xE0, 0xE0, 0xE0);
        }

        Resources["HubCaptionForegroundBrush"] = isDark ? BrushRgb(0xEB, 0xEB, 0xEB) : BrushRgb(0x1F, 0x1F, 0x1F);
        Resources["HubCaptionHoverBrush"] = isDark ? BrushArgb(0x18, 0xFF, 0xFF, 0xFF) : BrushArgb(0x12, 0x00, 0x00, 0x00);
        Resources["HubCaptionPressedBrush"] = isDark ? BrushArgb(0x28, 0xFF, 0xFF, 0xFF) : BrushArgb(0x1F, 0x00, 0x00, 0x00);

        Resources["HubSearchBorderBrush"] = isDark ? BrushRgb(0x45, 0x45, 0x45) : BrushRgb(0xD6, 0xD6, 0xD6);
        Resources["HubSearchHoverBorderBrush"] = isDark ? BrushRgb(0x5A, 0x5A, 0x5A) : BrushRgb(0xBD, 0xBD, 0xBD);
        Resources["HubSearchFocusBorderBrush"] = isDark ? BrushRgb(0x60, 0xCD, 0xFF) : BrushRgb(0x00, 0x67, 0xC0);

        Resources["HubFilterHoverBrush"] = isDark ? BrushArgb(0x16, 0xFF, 0xFF, 0xFF) : BrushArgb(0x10, 0x00, 0x00, 0x00);
        Resources["HubFilterPressedBrush"] = isDark ? BrushArgb(0x24, 0xFF, 0xFF, 0xFF) : BrushArgb(0x1C, 0x00, 0x00, 0x00);

        Resources["HubScrollThumbBrush"] = isDark ? BrushArgb(0x45, 0xFF, 0xFF, 0xFF) : BrushArgb(0x33, 0x00, 0x00, 0x00);
        Resources["HubScrollThumbHoverBrush"] = isDark ? BrushArgb(0x68, 0xFF, 0xFF, 0xFF) : BrushArgb(0x55, 0x00, 0x00, 0x00);
        Resources["HubScrollThumbDragBrush"] = isDark ? BrushArgb(0x88, 0xFF, 0xFF, 0xFF) : BrushArgb(0x77, 0x00, 0x00, 0x00);

        AppTitleText.Foreground = isDark ? BrushRgb(0xF5, 0xF5, 0xF5) : BrushRgb(0x1B, 0x1B, 0x1B);
        NoteCountPill.Background = isDark ? BrushRgb(0x32, 0x32, 0x32) : BrushRgb(0xEF, 0xEF, 0xEF);
        NoteCountText.Foreground = isDark ? BrushRgb(0xC8, 0xC8, 0xC8) : BrushRgb(0x59, 0x59, 0x59);

        ContextStatusPill.Background = isDark ? BrushRgb(0x2E, 0x2E, 0x2E) : BrushRgb(0xF2, 0xF2, 0xF2);
        ContextStatusText.Foreground = isDark ? BrushRgb(0xBF, 0xBF, 0xBF) : BrushRgb(0x66, 0x66, 0x66);
        UpdateContextDotBrush();

        SearchBoxContainer.Background = isDark ? BrushRgb(0x2B, 0x2B, 0x2B) : BrushRgb(0xF2, 0xF2, 0xF2);
        SearchIconPath.Stroke = isDark ? BrushRgb(0xA6, 0xA6, 0xA6) : BrushRgb(0x61, 0x61, 0x61);
        SearchPlaceholder.Foreground = isDark ? BrushRgb(0x96, 0x96, 0x96) : BrushRgb(0x73, 0x73, 0x73);
        SearchBox.Foreground = isDark ? BrushRgb(0xF5, 0xF5, 0xF5) : BrushRgb(0x1B, 0x1B, 0x1B);
        SearchBox.CaretBrush = isDark ? BrushRgb(0x60, 0xCD, 0xFF) : BrushRgb(0x00, 0x67, 0xC0);
        UpdateSearchFocusVisual(SearchBox.IsKeyboardFocusWithin);

        UpdateFilterVisuals();

        SuggestionsPanel.Background = isDark ? BrushRgb(0x1F, 0x2C, 0x3D) : BrushRgb(0xEE, 0xF6, 0xFF);
        SuggestionsPanel.BorderBrush = isDark ? BrushRgb(0x2F, 0x4A, 0x6E) : BrushRgb(0xC8, 0xDF, 0xF8);
        SuggestionsHeaderText.Foreground = isDark ? BrushRgb(0x7C, 0xC8, 0xFF) : BrushRgb(0x00, 0x55, 0xA4);

        EmptyStateTitle.Foreground = isDark ? BrushRgb(0xD8, 0xD8, 0xD8) : BrushRgb(0x4B, 0x55, 0x63);
        EmptyStateSubtitle.Foreground = isDark ? BrushRgb(0x9E, 0x9E, 0x9E) : BrushRgb(0x6B, 0x72, 0x80);
    }

    public void RefreshView()
    {
        IReadOnlyList<StickyNote> activeNotesForContext;
        IEnumerable<StickyNote> baseNotes;

        if (_statusFilter == HubStatusFilter.Archived)
        {
            var allIncludingArchived = _manager.GetAllNotes(includeArchived: true);
            baseNotes = allIncludingArchived.Where(n => n.IsArchived);
            activeNotesForContext = allIncludingArchived;
        }
        else
        {
            var activeNotes = _manager.GetAllNotes();
            activeNotesForContext = activeNotes;
            baseNotes = _statusFilter switch
            {
                HubStatusFilter.Open => activeNotes.Where(n => n.IsOpen),
                HubStatusFilter.Linked => activeNotes.Where(n => n.ContextLinks.Count > 0),
                _ => activeNotes
            };
        }

        if (!string.IsNullOrWhiteSpace(_selectedColorFilter))
        {
            baseNotes = baseNotes.Where(n =>
                string.Equals(n.ColorTheme, _selectedColorFilter, StringComparison.OrdinalIgnoreCase));
        }

        var query = SearchBox.Text?.Trim() ?? string.Empty;
        var filtered = string.IsNullOrWhiteSpace(query)
            ? baseNotes.ToList()
            : baseNotes.Where(n =>
                n.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                n.ContentMarkdown.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                n.ContextLinks.Any(l =>
                    l.DisplayLabel.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    l.MatchValue.Contains(query, StringComparison.OrdinalIgnoreCase)))
              .ToList();

        NoteCountText.Text = filtered.Count.ToString();

        var cardItems = filtered.Select(n => new NoteCardItem(n)).ToList();
        NotesList.ItemsSource = cardItems;

        if (cardItems.Count == 0)
        {
            EmptyStatePanel.Visibility = Visibility.Visible;
            if (!string.IsNullOrWhiteSpace(query))
            {
                EmptyStateTitle.Text = "Sin coincidencias";
                EmptyStateSubtitle.Text = $"No hay notas que contengan «{query}».";
            }
            else if (!string.IsNullOrWhiteSpace(_selectedColorFilter))
            {
                EmptyStateTitle.Text = "Sin notas de este color";
                EmptyStateSubtitle.Text = "Elige otro color o pulsa «Todos».";
            }
            else
            {
                (EmptyStateTitle.Text, EmptyStateSubtitle.Text) = _statusFilter switch
                {
                    HubStatusFilter.Archived => ("No hay notas archivadas", "Las notas que archives aparecerán aquí."),
                    HubStatusFilter.Open => ("No hay notas abiertas", "Haz doble clic en una nota para abrirla en el escritorio."),
                    HubStatusFilter.Linked => ("No hay notas vinculadas", "Vincula una nota a una app, archivo o web para verla aquí."),
                    _ => ("No hay notas todavía", "Pulsa «+» arriba a la izquierda para crear la primera.")
                };
            }
        }
        else
        {
            EmptyStatePanel.Visibility = Visibility.Collapsed;
        }

        if (!_currentContext.IsEmpty)
        {
            var label = !string.IsNullOrWhiteSpace(_currentContext.Domain)
                ? $"{_currentContext.ProcessName} · {_currentContext.Domain}"
                : _currentContext.ProcessName;
            ContextStatusText.Text = label;
            UpdateContextDotBrush();

            var matches = _matcher.MatchNotes(activeNotesForContext, _currentContext)
                .Select(m => new NoteCardItem(
                    m.Note,
                    string.IsNullOrWhiteSpace(m.MatchedLink.DisplayLabel)
                        ? m.MatchedLink.MatchValue
                        : m.MatchedLink.DisplayLabel))
                .ToList();

            SuggestedNotesList.ItemsSource = matches;
            SuggestionsPanel.Visibility = matches.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        else
        {
            ContextStatusText.Text = "Sin contexto";
            UpdateContextDotBrush();
            SuggestionsPanel.Visibility = Visibility.Collapsed;
        }
    }

    private void BuildColorFilterSwatches()
    {
        ColorSwatchesPanel.Children.Clear();
        _colorSwatches.Clear();

        var swatchButtonStyle = (Style)FindResource("HubColorSwatchButtonStyle");

        foreach (var theme in NoteThemePalette.All)
        {
            var dot = new Ellipse
            {
                Width = 10,
                Height = 10,
                Fill = theme.SwatchBrush,
                StrokeThickness = 0.8
            };

            var ring = new Border
            {
                Width = 16,
                Height = 16,
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1.6),
                BorderBrush = MediaBrushes.Transparent,
                Background = MediaBrushes.Transparent,
                Child = dot
            };

            var button = new WpfButton
            {
                Style = swatchButtonStyle,
                Tag = theme.Key,
                ToolTip = $"Filtrar por {theme.DisplayName}",
                Margin = new Thickness(0, 0, 4, 0),
                Content = ring
            };
            button.Click += ColorFilterSwatch_Click;

            _colorSwatches[theme.Key] = (ring, dot);
            ColorSwatchesPanel.Children.Add(button);
        }
    }

    private void UpdateFilterVisuals()
    {
        var accentUnderline = _isDark ? BrushRgb(0x60, 0xCD, 0xFF) : BrushRgb(0x00, 0x67, 0xC0);
        var activeFg = _isDark ? BrushRgb(0xFF, 0xFF, 0xFF) : BrushRgb(0x1B, 0x1B, 0x1B);
        var inactiveFg = _isDark ? BrushRgb(0xA8, 0xA8, 0xA8) : BrushRgb(0x66, 0x66, 0x66);

        ApplyTabState(FilterAllButton, _statusFilter == HubStatusFilter.All, accentUnderline, activeFg, inactiveFg);
        ApplyTabState(FilterOpenButton, _statusFilter == HubStatusFilter.Open, accentUnderline, activeFg, inactiveFg);
        ApplyTabState(FilterLinkedButton, _statusFilter == HubStatusFilter.Linked, accentUnderline, activeFg, inactiveFg);
        ApplyTabState(FilterArchivedButton, _statusFilter == HubStatusFilter.Archived, accentUnderline, activeFg, inactiveFg);
        ApplyTabState(ColorFilterAllButton, string.IsNullOrWhiteSpace(_selectedColorFilter), accentUnderline, activeFg, inactiveFg);

        var dotBorder = _isDark ? BrushArgb(0x48, 0xFF, 0xFF, 0xFF) : BrushArgb(0x30, 0x00, 0x00, 0x00);

        foreach (var (key, pair) in _colorSwatches)
        {
            var isSelected = string.Equals(_selectedColorFilter, key, StringComparison.OrdinalIgnoreCase);
            pair.Ring.BorderBrush = isSelected ? accentUnderline : MediaBrushes.Transparent;
            pair.Dot.Stroke = dotBorder;
        }
    }

    private static void ApplyTabState(
        WpfButton button,
        bool isActive,
        SolidColorBrush accentUnderline,
        SolidColorBrush activeFg,
        SolidColorBrush inactiveFg)
    {
        button.BorderBrush = isActive ? accentUnderline : MediaBrushes.Transparent;
        button.Foreground = isActive ? activeFg : inactiveFg;
        button.FontWeight = isActive ? FontWeights.SemiBold : FontWeights.Normal;
    }

    private void UpdateContextDotBrush()
    {
        if (!_currentContext.IsEmpty)
        {
            ContextStatusDot.Fill = _isDark
                ? BrushRgb(0x4A, 0xDE, 0x80)
                : BrushRgb(0x16, 0xA3, 0x4A);
        }
        else
        {
            ContextStatusDot.Fill = _isDark
                ? BrushRgb(0x6E, 0x6E, 0x6E)
                : BrushRgb(0x9C, 0xA3, 0xAF);
        }
    }

    private void UpdateSearchFocusVisual(bool focused)
    {
        SearchBottomLine.Height = focused ? 2.0 : 0.0;
        SearchBottomLine.Background = focused
            ? (_isDark ? BrushRgb(0x60, 0xCD, 0xFF) : BrushRgb(0x00, 0x67, 0xC0))
            : MediaBrushes.Transparent;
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

    private void OpenCardNote(StickyNote note)
    {
        if (note.IsArchived)
        {
            _manager.SetArchived(note, false);
        }

        _manager.OpenOrFocusNote(note);
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed && e.OriginalSource is not WpfButton)
        {
            DragMove();
        }
    }

    private void Settings_Click(object sender, RoutedEventArgs e) =>
        SettingsRequested?.Invoke(this, EventArgs.Empty);

    private void NewNote_Click(object sender, RoutedEventArgs e) => _manager.CreateNewNote();

    private void BringAllToFront_Click(object sender, RoutedEventArgs e) =>
        _manager.BringAllOpenNotesToFront();

    private void HubMenuButton_Click(object sender, RoutedEventArgs e)
    {
        if (HubMoreMenu is not null)
        {
            HubMoreMenu.PlacementTarget = HubMenuButton;
            HubMoreMenu.Placement = PlacementMode.Bottom;
            HubMoreMenu.IsOpen = true;
        }
    }

    private void HideHub_Click(object sender, RoutedEventArgs e) => Hide();

    private void ExitAppMenu_Click(object sender, RoutedEventArgs e) =>
        ExitAppRequested?.Invoke(this, EventArgs.Empty);

    private void StatusFilter_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton { Tag: string tag } &&
            Enum.TryParse<HubStatusFilter>(tag, ignoreCase: true, out var filter) &&
            filter != _statusFilter)
        {
            _statusFilter = filter;
            UpdateFilterVisuals();
            RefreshView();
        }
    }

    private void ColorFilterAll_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedColorFilter is not null)
        {
            _selectedColorFilter = null;
            UpdateFilterVisuals();
            RefreshView();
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
            RefreshView();
        }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var hasText = !string.IsNullOrEmpty(SearchBox.Text);
        SearchPlaceholder.Visibility = hasText ? Visibility.Collapsed : Visibility.Visible;
        ClearSearchButton.Visibility = hasText ? Visibility.Visible : Visibility.Collapsed;
        RefreshView();
    }

    private void ClearSearch_Click(object sender, RoutedEventArgs e)
    {
        SearchBox.Clear();
        SearchBox.Focus();
    }

    private void NotesList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (NotesList.SelectedItem is NoteCardItem card)
        {
            OpenCardNote(card.Note);
        }
    }

    private void NotesList_KeyDown(object sender, WpfKeyEventArgs e)
    {
        if (e.Key == Key.Enter && NotesList.SelectedItem is NoteCardItem card)
        {
            OpenCardNote(card.Note);
            e.Handled = true;
        }
    }

    private void OpenSuggestedNote_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfButton { Tag: StickyNote note })
        {
            OpenCardNote(note);
        }
    }

    private void CardMoreButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not WpfButton { DataContext: NoteCardItem card } btn)
        {
            return;
        }

        // Walk up to CardBorder to reuse its ContextMenu cleanly.
        var parent = VisualTreeHelper.GetParent(btn);
        while (parent is not null && parent is not Border { ContextMenu: not null })
        {
            parent = VisualTreeHelper.GetParent(parent);
        }

        if (parent is Border { ContextMenu: { } menu })
        {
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
            PopulateColorSubmenu(menu, card);
        }
    }

    private void PopulateColorSubmenu(System.Windows.Controls.ContextMenu menu, NoteCardItem card)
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
                Width = 11,
                Height = 11,
                Fill = theme.SwatchBrush,
                Stroke = isCurrent
                    ? activeRing
                    : (theme.IsDark ? BrushArgb(0x60, 0xFF, 0xFF, 0xFF) : BrushArgb(0x38, 0x00, 0x00, 0x00)),
                StrokeThickness = isCurrent ? 1.6 : 0.9
            };

            var item = new WpfMenuItem
            {
                Header = theme.DisplayName,
                Icon = swatch,
                FontWeight = isCurrent ? FontWeights.SemiBold : FontWeights.Normal,
                Tag = new ColorChangeRequest(card.Note, theme.Key)
            };
            item.Click += CardChangeColorMenu_Click;
            colorSubmenu.Items.Add(item);
        }
    }

    private void CardOpenMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfMenuItem { Tag: StickyNote note })
        {
            OpenCardNote(note);
        }
    }

    private void CardChangeColorMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfMenuItem { Tag: ColorChangeRequest request })
        {
            request.Note.ColorTheme = request.ColorTheme;
            _manager.SaveNote(request.Note);
        }
    }

    private void CardArchiveMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfMenuItem { Tag: StickyNote note })
        {
            _manager.SetArchived(note, !note.IsArchived);
        }
    }

    private void CardDeleteMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is WpfMenuItem { Tag: StickyNote note })
        {
            var noteTitle = string.IsNullOrWhiteSpace(note.Title) ? "Sin título" : note.Title;
            var result = WpfMessageBox.Show(
                this,
                $"¿Eliminar permanentemente la nota «{noteTitle}»?\nEsta acción no se puede deshacer.",
                "Eliminar nota",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No);

            if (result == MessageBoxResult.Yes)
            {
                _manager.DeleteNote(note.Id);
            }
        }
    }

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
