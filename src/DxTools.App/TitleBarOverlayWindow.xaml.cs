using System.Windows;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using DxTools.Engine;
using DxTools.Interop;
using Color = System.Windows.Media.Color;
using SystemColors = System.Windows.SystemColors;

namespace DxTools.App;

public partial class TitleBarOverlayWindow : System.Windows.Window
{
    private readonly WindowManager _windowManager;
    private CaptionPalette? _palette;
    private bool _pointerInside;

    public TitleBarOverlayWindow(WindowManager windowManager)
    {
        InitializeComponent();
        _windowManager = windowManager;
    }

    public IntPtr TargetHandle { get; set; }
    internal event Action? PlacementRequested;

    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseDown(e);
        if (e.ChangedButton == MouseButton.Right && TargetHandle != IntPtr.Zero)
        {
            e.Handled = true;
            PlacementRequested?.Invoke();
        }
    }

    public void SetTargetTopmost(bool topmost) => TopmostButton.Tag = topmost ? "Pinned" : null;

    public void SetPalette(bool dark, bool floating)
    {
        var glyph = dark ? Colors.White : Colors.Black;
        var palette = SystemParameters.HighContrast
            ? new CaptionPalette(SystemColors.WindowColor, SystemColors.WindowTextColor,
                SystemColors.HighlightColor, SystemColors.HighlightTextColor, SystemColors.HighlightColor,
                SystemColors.WindowTextColor, SystemColors.WindowColor, SystemColors.WindowTextColor, SystemColors.WindowColor)
            : floating
            ? new CaptionPalette(Shade(36, 245), glyph, Shade(79, 181), glyph, Shade(94, 165),
                Shade(57, 222), glyph, Shade(109, 145), glyph)
            : new CaptionPalette(Color.FromArgb(1, glyph.R, glyph.G, glyph.B), glyph,
                OverlayColor(52), glyph, OverlayColor(66), OverlayColor(26), glyph, OverlayColor(87), glyph);
        if (_palette == palette)
        {
            return;
        }

        _palette = palette;
        SetBrush("TitleBarIdleBrush", palette.Idle);
        SetBrush("TitleBarGlyphBrush", palette.Glyph);
        SetBrush("TitleBarActiveBrush", palette.Active);
        SetBrush("TitleBarActiveGlyphBrush", palette.ActiveGlyph);
        SetBrush("TitleBarActiveHoverBrush", palette.ActiveHover);
        SetBrush("TitleBarHoverBrush", palette.Hover);
        SetBrush("TitleBarHoverGlyphBrush", palette.HoverGlyph);
        SetBrush("TitleBarPressedBrush", palette.Pressed);
        SetBrush("TitleBarPressedGlyphBrush", palette.PressedGlyph);

        Color OverlayColor(byte alpha) => Color.FromArgb(alpha, glyph.R, glyph.G, glyph.B);
        Color Shade(byte darkValue, byte lightValue)
        {
            var value = dark ? darkValue : lightValue;
            return Color.FromRgb(value, value, value);
        }
    }

    private void SetBrush(string key, Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        Resources[key] = brush;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        var handle = new WindowInteropHelper(this).Handle;
        var style = Win32Window.GetWindowLongPtr(handle, Win32Taskbar.GwlExStyle).ToInt64();
        _ = Win32Window.SetWindowLongPtr(
            handle,
            Win32Taskbar.GwlExStyle,
            new IntPtr(style | Win32Taskbar.WsExToolWindow | Win32Taskbar.WsExNoActivate));

        HwndSource.FromHwnd(handle)?.AddHook(WindowProcedure);
    }

    public void SyncPointerState(bool force = false)
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero || !IsVisible)
        {
            _pointerInside = false;
            return;
        }

        if (!Win32Taskbar.GetCursorPos(out var cursor)
            || !Win32Window.GetWindowRect(handle, out var rect))
        {
            return;
        }

        var inside = cursor.X >= rect.Left
            && cursor.X < rect.Right
            && cursor.Y >= rect.Top
            && cursor.Y < rect.Bottom;

        if (inside)
        {
            if (force || !_pointerInside)
            {
                var x = cursor.X - rect.Left;
                var y = cursor.Y - rect.Top;
                var lParam = new IntPtr((y << 16) | (x & 0xFFFF));
                _ = Win32Window.PostMessage(handle, Win32Window.WmMouseMove, IntPtr.Zero, lParam);
            }
        }
        else if (_pointerInside)
        {
            _ = Win32Window.PostMessage(handle, Win32Window.WmMouseLeave, IntPtr.Zero, IntPtr.Zero);
        }

        _pointerInside = inside;
    }

    public void ResetPointerState() => _pointerInside = false;

    private static IntPtr WindowProcedure(
        IntPtr hwnd,
        int message,
        IntPtr wParam,
        IntPtr lParam,
        ref bool handled)
    {
        if (message != Win32Window.WmMouseActivate)
        {
            return IntPtr.Zero;
        }

        handled = true;
        return new IntPtr(Win32Window.MaNoActivate);
    }

    private void Move_Click(object sender, RoutedEventArgs e)
    {
        if (TargetHandle != IntPtr.Zero && TargetHandle == Win32Window.GetForegroundWindow())
        {
            _ = _windowManager.MoveWindow(TargetHandle, 1);
        }
    }

    private void Topmost_Click(object sender, RoutedEventArgs e)
    {
        var target = TargetHandle;
        if (target != IntPtr.Zero && target == Win32Window.GetForegroundWindow())
        {
            _ = _windowManager.ToggleTopmost(target);
            SetTargetTopmost((Win32Window.GetWindowLongPtr(target, Win32Window.GwlExStyle).ToInt64()
                & Win32Window.WsExTopmost) != 0);
        }
    }

    private readonly record struct CaptionPalette(Color Idle, Color Glyph,
        Color Active, Color ActiveGlyph, Color ActiveHover, Color Hover, Color HoverGlyph, Color Pressed, Color PressedGlyph);
}
