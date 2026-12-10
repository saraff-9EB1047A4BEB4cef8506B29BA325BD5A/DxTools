using System.Windows;
using System.Windows.Automation;
using DxTools.Interop;

namespace DxTools.App.Services;

internal static class TitleBarAccessibility
{
    // Called only on the background probe. A generic client pane or an empty tree is not
    // proof of free caption space: require an explicit title bar covering both buttons.
    internal static bool IsClear(IntPtr hwnd, WindowRect candidate, WindowRect closeButton)
    {
        var cache = new CacheRequest();
        cache.TreeFilter = Automation.RawViewCondition;
        cache.Add(AutomationElement.BoundingRectangleProperty);
        cache.Add(AutomationElement.ControlTypeProperty);
        cache.Add(AutomationElement.IsOffscreenProperty);
        using var activeCache = cache.Activate();

        var root = AutomationElement.FromHandle(hwnd);
        var walker = TreeWalker.RawViewWalker;
        var budget = 96;
        var band = default(WindowRect);
        var hasCaptionButton = false;
        var occupied = new List<WindowRect>();
        return VisitChildren(root, insideTitleBar: false, depth: 0)
            && hasCaptionButton && TitleBarGeometry.IsClear(candidate, band, occupied);

        bool VisitChildren(AutomationElement parent, bool insideTitleBar, int depth)
        {
            if (depth >= 12)
            {
                return false;
            }

            for (var child = walker.GetFirstChild(parent, cache);
                child is not null;
                child = walker.GetNextSibling(child, cache))
            {
                if (--budget < 0)
                {
                    return false;
                }

                var bounds = child.Cached.BoundingRectangle;
                if (!TryReadRect(bounds, out var rect))
                {
                    if (child.Cached.IsOffscreen)
                    {
                        continue;
                    }

                    return false;
                }

                var type = child.Cached.ControlType;
                if (!insideTitleBar && !TitleBarGeometry.Intersects(rect, candidate))
                {
                    continue;
                }

                if (insideTitleBar)
                {
                    occupied.Add(rect);
                    hasCaptionButton |= type == ControlType.Button && TitleBarGeometry.Intersects(rect, closeButton);
                    if (TitleBarGeometry.Intersects(rect, candidate) || !VisitChildren(child, true, depth + 1))
                    {
                        return false;
                    }
                }
                else if (type == ControlType.TitleBar && band.Width == 0
                    && bounds.Contains(new Rect(candidate.Left, candidate.Top, candidate.Width, candidate.Height)))
                {
                    band = rect;
                    if (!VisitChildren(child, true, depth + 1))
                    {
                        return false;
                    }
                }
                else if ((type == ControlType.Pane || type == ControlType.Group) && band.Width == 0)
                {
                    // A structural ancestor is acceptable only if it actually leads to the title bar.
                    if (!VisitChildren(child, false, depth + 1) || band.Width == 0)
                    {
                        return false;
                    }
                }
                else
                {
                    return false;
                }
            }

            return true;
        }
    }

    private static bool TryReadRect(Rect bounds, out WindowRect rect)
    {
        rect = default;
        if (bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0
            || !double.IsFinite(bounds.Left) || !double.IsFinite(bounds.Top)
            || !double.IsFinite(bounds.Right) || !double.IsFinite(bounds.Bottom)
            || bounds.Left < int.MinValue || bounds.Top < int.MinValue
            || bounds.Right > int.MaxValue || bounds.Bottom > int.MaxValue)
        {
            return false;
        }

        // Round occupied rectangles out so that fractional UIA pixels are never treated as free.
        rect = new WindowRect
        {
            Left = (int)Math.Floor(bounds.Left),
            Top = (int)Math.Floor(bounds.Top),
            Right = (int)Math.Ceiling(bounds.Right),
            Bottom = (int)Math.Ceiling(bounds.Bottom),
        };
        return true;
    }
}
