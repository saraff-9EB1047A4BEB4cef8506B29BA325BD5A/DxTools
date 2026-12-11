using DxTools.Core;
using DxTools.Interop;

namespace DxTools.Engine;

public static class CaptionPlacementGeometry
{
    public static CaptionWindowMode GetWindowMode(WindowRect frame, WindowRect monitor, bool hasCaption, bool isMaximized)
    {
        // A maximized captioned window can also reach the monitor edges (e.g. with an auto-hidden taskbar).
        if (!hasCaption && Math.Abs(frame.Left - monitor.Left) <= 1 && Math.Abs(frame.Top - monitor.Top) <= 1
            && Math.Abs(frame.Right - monitor.Right) <= 1 && Math.Abs(frame.Bottom - monitor.Bottom) <= 1)
        {
            return CaptionWindowMode.Fullscreen;
        }

        return isMaximized ? CaptionWindowMode.Maximized : CaptionWindowMode.Normal;
    }

    public static CaptionPlacement Capture(WindowRect frame, WindowRect panel, CaptionPlacementMode mode, int gap)
    {
        if (mode == CaptionPlacementMode.Free)
        {
            return new(mode, CaptionEdge.Top, Math.Clamp((panel.Left - frame.Left) / (double)frame.Width, -32, 32),
                Math.Clamp((panel.Top - frame.Top) / (double)frame.Height, -32, 32));
        }

        var outside = mode == CaptionPlacementMode.Outside;
        var anchors = new[]
        {
            Math.Abs(panel.Top - (outside ? frame.Top - gap - panel.Height : frame.Top)),
            Math.Abs(panel.Left - (outside ? frame.Right + gap : frame.Right - panel.Width)),
            Math.Abs(panel.Top - (outside ? frame.Bottom + gap : frame.Bottom - panel.Height)),
            Math.Abs(panel.Left - (outside ? frame.Left - gap - panel.Width : frame.Left)),
        };
        var edge = (CaptionEdge)Array.IndexOf(anchors, anchors.Min());
        return new(mode, edge, Fraction(panel.Left - frame.Left, frame.Width - panel.Width),
            Fraction(panel.Top - frame.Top, frame.Height - panel.Height));
    }

    public static WindowRect? Resolve(CaptionPlacement placement, WindowRect frame, WindowRect workArea, int dpi)
    {
        if (!placement.IsValid || !TitleBarGeometry.TryPlaceFloating(frame, workArea, dpi, out var fallback))
        {
            return null;
        }

        var width = fallback.Width;
        var height = fallback.Height;
        var gap = Gap(dpi);
        var outside = placement.Mode == CaptionPlacementMode.Outside;
        var free = placement.Mode == CaptionPlacementMode.Free;
        var left = frame.Left + (int)Math.Round(placement.X * (free ? frame.Width : Math.Max(0, frame.Width - width)));
        var top = frame.Top + (int)Math.Round(placement.Y * (free ? frame.Height : Math.Max(0, frame.Height - height)));
        if (!free)
        {
            switch (placement.Edge)
            {
                case CaptionEdge.Left: left = outside ? frame.Left - gap - width : frame.Left; break;
                case CaptionEdge.Right: left = outside ? frame.Right + gap : frame.Right - width; break;
                case CaptionEdge.Top: top = outside ? frame.Top - gap - height : frame.Top; break;
                case CaptionEdge.Bottom: top = outside ? frame.Bottom + gap : frame.Bottom - height; break;
            }
        }

        var x = Math.Clamp(left, workArea.Left, workArea.Right - width);
        var y = Math.Clamp(top, workArea.Top, workArea.Bottom - height);
        var result = new WindowRect { Left = x, Top = y, Right = x + width, Bottom = y + height };
        return outside && TitleBarGeometry.Intersects(result, frame) ? fallback : result;
    }

    public static int Gap(int dpi) => Math.Max(1, (int)Math.Round(6 * (dpi > 0 ? dpi : 96) / 96d));

    private static double Fraction(int distance, int length) => length > 0 ? Math.Clamp(distance / (double)length, 0, 1) : 0;
}
