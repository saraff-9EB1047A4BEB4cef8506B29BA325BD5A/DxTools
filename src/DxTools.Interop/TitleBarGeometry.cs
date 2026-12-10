using System.Runtime.InteropServices;

namespace DxTools.Interop;

public static class TitleBarGeometry
{
    private const uint UnavailableBounds = 0x8000 | 0x10000; // STATE_SYSTEM_INVISIBLE | STATE_SYSTEM_OFFSCREEN

    // Must run off the UI thread: this message is dispatched by the target window.
    public static bool TryReadButtons(IntPtr hwnd, out WindowRect title, out WindowRect[] buttons)
    {
        var info = new TitleBarInfoEx { Size = (uint)Marshal.SizeOf<TitleBarInfoEx>() };
        title = default;
        buttons = [];
        if (SendMessageTimeout(hwnd, 0x033F, IntPtr.Zero, ref info, 0x0002, 100, out _) == IntPtr.Zero
            || (info.CloseState & UnavailableBounds) != 0
            || !IsNonEmpty(info.Close))
        {
            return false;
        }

        var measured = new List<WindowRect>(4);
        AddButton(info.MinimizeState, info.Minimize);
        AddButton(info.MaximizeState, info.Maximize);
        AddButton(info.HelpState, info.Help);
        measured.Add(info.Close);
        title = info.Title;
        buttons = measured.ToArray();
        return true;

        void AddButton(uint state, WindowRect rect)
        {
            if ((state & UnavailableBounds) == 0 && IsNonEmpty(rect))
            {
                measured.Add(rect);
            }
        }
    }

    public static bool TryPlace(
        WindowRect frame,
        IReadOnlyList<WindowRect> buttons,
        out WindowRect overlay)
    {
        overlay = default;
        if (buttons.Count == 0 || !Contains(frame, buttons[0]))
        {
            return false;
        }

        var first = buttons[0];
        var previous = first;
        for (var i = 1; i < buttons.Count; i++)
        {
            var button = buttons[i];
            if (!Contains(frame, button) || button.Left != previous.Right
                || button.Top != first.Top || button.Bottom != first.Bottom)
            {
                return false;
            }

            previous = button;
        }

        // Use the nearest real button as the unit, not a default caption metric.
        var candidate = new WindowRect
        {
            Left = first.Left - (2 * first.Width),
            Top = first.Top,
            Right = first.Left,
            Bottom = first.Bottom,
        };

        if (!Contains(frame, candidate))
        {
            return false;
        }

        overlay = candidate;
        return true;
    }

    public static bool IsClear(WindowRect candidate, WindowRect verifiedBand, IReadOnlyList<WindowRect> occupied) =>
        Contains(verifiedBand, candidate) && occupied.All(rect => IsNonEmpty(rect) && !Intersects(rect, candidate));

    public static bool TryPlaceFloating(WindowRect frame, WindowRect workArea, int dpi, out WindowRect overlay)
    {
        overlay = default;
        if (!IsNonEmpty(frame) || !IsNonEmpty(workArea) || !Intersects(frame, workArea))
        {
            return false;
        }

        var scale = (dpi > 0 ? dpi : 96) / 96d;
        var width = Math.Min(2 * (int)Math.Round(46 * scale), workArea.Width);
        var height = Math.Min((int)Math.Round(30 * scale), workArea.Height);
        var gap = Math.Max(1, (int)Math.Round(6 * scale));
        var x = Math.Clamp(frame.Right - width, workArea.Left, workArea.Right - width);
        var y = Math.Clamp(frame.Top, workArea.Top, workArea.Bottom - height);

        // Prefer leaving the entire target unobstructed. A maximized window has no such strip.
        if (frame.Top - gap - height >= workArea.Top)
        {
            overlay = At(x, frame.Top - gap - height);
        }
        else if (frame.Right + gap + width <= workArea.Right)
        {
            overlay = At(frame.Right + gap, y);
        }
        else if (frame.Left - gap - width >= workArea.Left)
        {
            overlay = At(frame.Left - gap - width, y);
        }
        else if (frame.Bottom + gap + height <= workArea.Bottom)
        {
            overlay = At(x, frame.Bottom + gap);
        }
        else
        {
            overlay = At(Math.Clamp(x - gap, workArea.Left, workArea.Right - width),
                Math.Clamp(Math.Min(frame.Bottom, workArea.Bottom) - height - gap,
                    workArea.Top, workArea.Bottom - height));
        }

        return true;

        WindowRect At(int left, int top) => new() { Left = left, Top = top, Right = left + width, Bottom = top + height };
    }

    public static bool Contains(WindowRect outer, WindowRect inner) =>
        IsNonEmpty(inner) && outer.Left <= inner.Left && outer.Top <= inner.Top
        && outer.Right >= inner.Right && outer.Bottom >= inner.Bottom;

    public static bool Intersects(WindowRect first, WindowRect second) =>
        first.Left < second.Right && first.Right > second.Left
        && first.Top < second.Bottom && first.Bottom > second.Top;

    private static bool IsNonEmpty(WindowRect rect) => rect.Width > 0 && rect.Height > 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct TitleBarInfoEx
    {
        public uint Size;
        public WindowRect Title;
        public uint TitleState;
        public uint ReservedState;
        public uint MinimizeState;
        public uint MaximizeState;
        public uint HelpState;
        public uint CloseState;
        public WindowRect TitleBounds;
        public WindowRect ReservedBounds;
        public WindowRect Minimize;
        public WindowRect Maximize;
        public WindowRect Help;
        public WindowRect Close;
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
    private static extern IntPtr SendMessageTimeout(
        IntPtr hwnd, uint message, IntPtr wParam, ref TitleBarInfoEx info, uint flags, uint timeout, out IntPtr result);
}
