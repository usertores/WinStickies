using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using WinStickies.Interop.Windowing;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;

namespace WinStickies.App.Controls;

/// <summary>
/// Root surface of every menu, drop-down and tooltip. Windows draws the corners, shadow, frame and Acrylic
/// of the popup window, so this element only paints a tint edge to edge.
/// </summary>
public sealed class FlyoutSurface : Border
{
    /// <summary>How much of the surface colour covers the Acrylic behind it.</summary>
    private const double AcrylicTintOpacity = 0.72;
    private static readonly Duration EntranceDuration = new(TimeSpan.FromMilliseconds(120));

    public static readonly DependencyProperty SurfaceBrushProperty = DependencyProperty.Register(
        nameof(SurfaceBrush),
        typeof(Brush),
        typeof(FlyoutSurface),
        new FrameworkPropertyMetadata(null, static (d, _) => ((FlyoutSurface)d).ApplyFrame()));

    public static readonly DependencyProperty IsToolTipProperty = DependencyProperty.Register(
        nameof(IsToolTip),
        typeof(bool),
        typeof(FlyoutSurface),
        new FrameworkPropertyMetadata(false));

    private HwndSource? _source;

    public FlyoutSurface()
    {
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        PresentationSource.AddSourceChangedHandler(this, OnSourceChanged);
    }

    /// <summary>Opaque colour of the surface. It is tinted over the Acrylic when that is available.</summary>
    public Brush? SurfaceBrush
    {
        get => (Brush?)GetValue(SurfaceBrushProperty);
        set => SetValue(SurfaceBrushProperty, value);
    }

    /// <summary>Tooltips use the small corner radius.</summary>
    public bool IsToolTip
    {
        get => (bool)GetValue(IsToolTipProperty);
        set => SetValue(IsToolTipProperty, value);
    }

    private void OnSourceChanged(object sender, SourceChangedEventArgs e)
    {
        _source = e.NewSource as HwndSource;
        if (_source is null)
        {
            return;
        }

        ApplyFrame();
        PlayEntrance();
    }

    private void ApplyFrame()
    {
        if (_source is not { IsDisposed: false } source)
        {
            return;
        }

        var surface = (SurfaceBrush as SolidColorBrush)?.Color ?? Colors.White;
        var hasAcrylic = !source.UsesPerPixelOpacity &&
                         DwmHelper.ApplyFlyoutFrame(source.Handle, IsDark(surface), IsToolTip);

        if (source.CompositionTarget is { } target && !source.UsesPerPixelOpacity)
        {
            target.BackgroundColor = hasAcrylic ? Colors.Transparent : surface;
        }

        var tint = new SolidColorBrush(hasAcrylic
            ? Color.FromArgb((byte)Math.Round(255 * AcrylicTintOpacity), surface.R, surface.G, surface.B)
            : surface);
        tint.Freeze();
        Background = tint;

        // Windows 10 gives popups no frame of its own.
        BorderThickness = new Thickness(DwmHelper.SupportsNativeFrame ? 0 : 1);
    }

    private void PlayEntrance()
    {
        if (Child is not { } content || !SystemParameters.ClientAreaAnimation || !SystemParameters.MenuAnimation)
        {
            return;
        }

        // Opacity only: WPF leaves text soft for a while after moving it.
        content.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, EntranceDuration)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        });
    }

    private static bool IsDark(Color color) =>
        (0.299 * color.R) + (0.587 * color.G) + (0.114 * color.B) < 128;
}
