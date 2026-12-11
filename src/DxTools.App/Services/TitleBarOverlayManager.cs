using System.Runtime.InteropServices;
using System.IO;
using System.Text;
using System.Windows.Interop;
using System.Windows.Threading;
using DxTools.Core;
using DxTools.Engine;
using DxTools.Interop;

namespace DxTools.App.Services;

public sealed class TitleBarOverlayManager : IDisposable
{
    private readonly AppSettings _settings;
    private readonly SettingsStore _settingsStore;
    private readonly TitleBarOverlayWindow _window;
    private readonly DispatcherTimer _timer;
    private readonly Win32Window.WinEventDelegate _winEventCallback;
    private bool _visible;
    private bool _disposed;
    private bool _refreshQueued;
    private IntPtr _foregroundHook;
    private IntPtr _locationHook;
    private IntPtr _lastTarget;
    private WindowRect _lastPlacement;
    private CaptionSnapshot? _snapshot;
    private Task<WindowRect?>? _probe;
    private long _generation;
    private long _probeGeneration;
    private long _probeStartedAt;
    private long _nextProbeAt;
    private long _placementExpiresAt;
    private WindowRect? _placement;
    private DragState? _drag;
    private (IntPtr Handle, uint ProcessId, string? Key) _identity;
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMilliseconds(120);

    public TitleBarOverlayManager(WindowManager windowManager, AppSettings settings, SettingsStore settingsStore)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
        _window = new TitleBarOverlayWindow(windowManager);
        _window.PlacementRequested += BeginPlacement;
        _ = new WindowInteropHelper(_window).EnsureHandle();

        _timer = new DispatcherTimer
        {
            Interval = RefreshInterval,
        };
        _timer.Tick += (_, _) => Update();
        _timer.Start();

        _winEventCallback = OnWinEvent;
        _foregroundHook = Win32Window.SetWinEventHook(
            Win32Window.EventSystemForeground,
            Win32Window.EventSystemForeground,
            IntPtr.Zero,
            _winEventCallback,
            0,
            0,
            Win32Window.WineventOutOfContext);
        _locationHook = Win32Window.SetWinEventHook(
            Win32Window.EventObjectLocationChange,
            Win32Window.EventObjectLocationChange,
            IntPtr.Zero,
            _winEventCallback,
            0,
            0,
            Win32Window.WineventOutOfContext);
    }

    private void OnWinEvent(
        IntPtr hook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint eventThread,
        uint eventTime)
    {
        if (_disposed || idObject != 0 || idChild != 0)
        {
            return;
        }

        if (eventType == Win32Window.EventObjectLocationChange
            && hwnd != Win32Window.GetForegroundWindow())
        {
            return;
        }

        QueueRefresh();
    }

    private void QueueRefresh()
    {
        if (_refreshQueued || _disposed)
        {
            return;
        }

        _refreshQueued = true;
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null)
        {
            _refreshQueued = false;
            Update();
            return;
        }

        _ = dispatcher.BeginInvoke(
            new Action(() =>
            {
                _refreshQueued = false;
                if (!_disposed)
                {
                    Update();
                }
            }),
            DispatcherPriority.Background);
    }

    public void Refresh() => Update();

    private void Update()
    {
        if (_disposed)
        {
            return;
        }

        if (!_settings.EnableTitleBarButtons)
        {
            Hide();
            SetSnapshot(null);
            return;
        }

        var target = Win32Window.GetForegroundWindow();
        if (target == IntPtr.Zero
            || target == Win32Window.GetShellWindow()
            || !Win32Window.IsWindow(target))
        {
            Hide();
            SetSnapshot(null);
            return;
        }

        var threadId = Win32Window.GetWindowThreadProcessId(target, out var processId);
        var style = Win32Window.GetWindowLongPtr(target, Win32Window.GwlStyle).ToInt64();
        var exStyle = Win32Window.GetWindowLongPtr(target, Win32Window.GwlExStyle).ToInt64();
        if (threadId == 0 || processId == Environment.ProcessId
            || Win32Taskbar.IsIconic(target))
        {
            Hide();
            SetSnapshot(null);
            return;
        }

        var screen = System.Windows.Forms.Screen.FromHandle(target);
        var monitorBounds = ToWindowRect(screen.Bounds);
        if (ReadSnapshot(target, threadId, processId, style, exStyle, monitorBounds) is not { } snapshot)
        {
            Hide();
            SetSnapshot(null);
            return;
        }

        SetSnapshot(snapshot);
        var key = GetPlacementKey(snapshot);
        var workArea = snapshot.WindowMode == CaptionWindowMode.Fullscreen ? monitorBounds : ToWindowRect(screen.WorkingArea);
        var custom = ReadDrag(snapshot, workArea, key);
        if (custom is null && key is not null)
        {
            _settings.CaptionPlacements.TryGetValue(key, out custom);
        }

        if (custom is null && snapshot.CanMeasureCaption)
        {
            UpdateProbe(snapshot);
        }

        var caption = custom is null && Environment.TickCount64 < _placementExpiresAt ? _placement : null;
        var floating = caption is null;
        WindowRect placement;
        if (custom is not null && CaptionPlacementGeometry.Resolve(custom, snapshot.Frame, workArea, (int)snapshot.Dpi) is { } configured)
        {
            placement = configured;
        }
        else if (caption is { } measured)
        {
            placement = measured;
        }
        else
        {
            if (!TitleBarGeometry.TryPlaceFloating(snapshot.Frame, workArea, (int)snapshot.Dpi, out placement))
            {
                Hide();
                return;
            }
        }

        var handle = new WindowInteropHelper(_window).Handle;
        var targetChanged = target != _lastTarget;
        var geometryChanged = targetChanged || !_visible || !placement.Equals(_lastPlacement);
        _window.TargetHandle = target;
        _window.SetPalette(IsDarkWindow(target), floating);
        _window.SetTargetTopmost((exStyle & Win32Window.WsExTopmost) != 0);

        if (!_visible)
        {
            // Size/move the hidden HWND before Show. WPF uses the HWND's actual monitor DPI for layout.
            if (!Position(handle, placement))
            {
                _window.TargetHandle = IntPtr.Zero;
                return;
            }

            _window.Show();
            _visible = true;
        }

        // Keep above a target that may itself have just become topmost.
        if (!PositionVisibleOverlay(handle, placement))
        {
            Hide();
            return;
        }

        if (targetChanged)
        {
            DxLog.Info($"Titlebar overlay target changed: hwnd=0x{target.ToInt64():X}, pid={processId}.");
        }

        _lastTarget = target;
        _lastPlacement = placement;
        if (_drag is null)
        {
            _window.SyncPointerState(geometryChanged);
        }
    }

    private void BeginPlacement()
    {
        var target = _window.TargetHandle;
        if (!_visible || target == IntPtr.Zero || target != Win32Window.GetForegroundWindow()
            || _snapshot is not { } snapshot || snapshot.Handle != target
            || GetPlacementKey(snapshot) is not { } key)
        {
            return;
        }

        if (IsDown(VkShift) && IsDown(VkControl))
        {
            SavePlacement(key, null);
            Update();
            return;
        }

        if (Win32Taskbar.GetCursorPos(out var cursor))
        {
            _drag = new DragState(target, key, cursor,
                (cursor.X - _lastPlacement.Left) / (double)_lastPlacement.Width,
                (cursor.Y - _lastPlacement.Top) / (double)_lastPlacement.Height) { Mode = ReadDragMode() };
            _timer.Interval = TimeSpan.FromMilliseconds(16);
        }
    }

    private CaptionPlacement? ReadDrag(CaptionSnapshot snapshot, WindowRect workArea, string? key)
    {
        if (_drag is not { } drag)
        {
            return null;
        }

        // The placement key includes the window mode; changing modes cancels an in-progress drag.
        if (drag.Target != snapshot.Handle || drag.Key != key || !Win32Taskbar.GetCursorPos(out var cursor)
            || !TitleBarGeometry.TryPlaceFloating(snapshot.Frame, workArea, (int)snapshot.Dpi, out var panel))
        {
            EndDrag();
            return null;
        }

        // A non-activating overlay cannot reliably capture a drag outside its HWND.
        var held = IsDown(System.Windows.Forms.SystemInformation.MouseButtonsSwapped ? VkLeftButton : VkRightButton);
        if (held)
        {
            drag.Mode = ReadDragMode();
        }

        drag.Moved |= Math.Abs(cursor.X - drag.Start.X) >= 4 || Math.Abs(cursor.Y - drag.Start.Y) >= 4;
        CaptionPlacement? placement = null;
        if (drag.Moved)
        {
            var left = cursor.X - (int)Math.Round(panel.Width * drag.GrabX);
            var top = cursor.Y - (int)Math.Round(panel.Height * drag.GrabY);
            var desired = new WindowRect { Left = left, Top = top, Right = left + panel.Width, Bottom = top + panel.Height };
            placement = CaptionPlacementGeometry.Capture(snapshot.Frame, desired, drag.Mode, CaptionPlacementGeometry.Gap((int)snapshot.Dpi));
        }

        if (!held)
        {
            EndDrag();
            if (placement is not null)
            {
                SavePlacement(drag.Key, placement);
            }

            return null;
        }

        return placement;
    }

    private void EndDrag()
    {
        if (_drag is not null)
        {
            _drag = null;
            _timer.Interval = RefreshInterval;
        }
    }

    private void SavePlacement(string key, CaptionPlacement? placement)
    {
        var placements = _settings.CaptionPlacements;
        placements.TryGetValue(key, out var previous);
        if (placement == previous)
        {
            return;
        }

        Set(placement);
        try
        {
            _settingsStore.Save(_settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            Set(previous);
            DxLog.Exception("Failed to save caption button placement.", ex);
        }

        void Set(CaptionPlacement? value)
        {
            if (value is null)
            {
                placements.Remove(key);
            }
            else
            {
                placements[key] = value;
            }
        }
    }

    private string? GetPlacementKey(CaptionSnapshot snapshot)
    {
        var (target, processId) = (snapshot.Handle, snapshot.ProcessId);
        if (_identity.Handle != target || _identity.ProcessId != processId)
        {
            var className = new StringBuilder(256);
            var classLength = Win32Taskbar.GetClassNameW(target, className, className.Capacity);
            var path = Win32Taskbar.GetProcessPath(processId);
            _identity = (target, processId, classLength > 0 && path.Length > 0
                ? CaptionPlacement.WindowKey(path, className.ToString()) : null);
        }

        return _identity.Key is { } key ? CaptionPlacement.KeyForMode(key, snapshot.WindowMode) : null;
    }

    private const int VkLeftButton = 0x01, VkRightButton = 0x02, VkShift = 0x10, VkControl = 0x11;

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    private static bool IsDown(int virtualKey) => GetAsyncKeyState(virtualKey) < 0;

    private static CaptionPlacementMode ReadDragMode() => IsDown(VkControl) ? CaptionPlacementMode.Outside
        : IsDown(VkShift) ? CaptionPlacementMode.Inside : CaptionPlacementMode.Free;

    private sealed record DragState(IntPtr Target, string Key, NativePoint Start, double GrabX, double GrabY)
    {
        public CaptionPlacementMode Mode { get; set; }
        public bool Moved { get; set; }
    }

    private static bool Position(IntPtr handle, WindowRect placement, bool move = true) =>
        Win32Window.SetWindowPos(handle, Win32Window.HwndTopmost,
            placement.Left, placement.Top, placement.Width, placement.Height,
            Win32Window.SwpNoActivate | (move ? 0 : Win32Window.SwpNoSize | Win32Window.SwpNoMove));

    private static bool PositionVisibleOverlay(IntPtr handle, WindowRect placement)
    {
        if (!Win32Window.GetWindowRect(handle, out var actual))
        {
            return false;
        }

        if (actual.Equals(placement))
        {
            return Position(handle, placement, move: false);
        }

        // WPF can apply the suggested rectangle on the first move across a DPI boundary.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            if (!Position(handle, placement) || !Win32Window.GetWindowRect(handle, out actual))
            {
                return false;
            }

            if (actual.Equals(placement))
            {
                return true;
            }
        }

        return false;
    }

    private static WindowRect ToWindowRect(System.Drawing.Rectangle rect) =>
        new() { Left = rect.Left, Top = rect.Top, Right = rect.Right, Bottom = rect.Bottom };

    private static CaptionSnapshot? ReadSnapshot(
        IntPtr hwnd, uint threadId, uint processId, long style, long exStyle, WindowRect monitorBounds)
    {
        var clientOrigin = new NativePoint();
        if (!Win32Window.GetWindowRect(hwnd, out var window))
        {
            return null;
        }

        if (Win32Window.DwmGetWindowAttribute(hwnd, DwmWindowAttributeExtendedFrameBounds,
                out WindowRect frame, Marshal.SizeOf<WindowRect>()) != 0 || frame.Width <= 0 || frame.Height <= 0)
        {
            frame = window;
        }

        var hasCaption = (style & Win32Window.WsCaption) == Win32Window.WsCaption;
        var windowMode = CaptionPlacementGeometry.GetWindowMode(frame, monitorBounds, hasCaption, Win32Window.IsZoomed(hwnd));
        var canMeasureCaption = hasCaption
            && (exStyle & Win32Window.WsExLayoutRtl) == 0
            && Win32Window.ClientToScreen(hwnd, ref clientOrigin);
        return new CaptionSnapshot(hwnd, threadId, processId, style, canMeasureCaption,
            Win32Window.GetDpiForWindow(hwnd), window, frame, clientOrigin.Y, windowMode);
    }

    private void SetSnapshot(CaptionSnapshot? snapshot)
    {
        if (_snapshot == snapshot)
        {
            return;
        }

        _snapshot = snapshot;
        _generation++;
        _placement = null;
        _nextProbeAt = 0;
    }

    private void UpdateProbe(CaptionSnapshot snapshot)
    {
        var now = Environment.TickCount64;
        if (_probe is { IsCompleted: true })
        {
            // Provider failures are negative measurements, including those from an old target.
            _ = _probe.Exception;
            if (_probeGeneration == _generation)
            {
                _placement = _probe.IsCompletedSuccessfully ? _probe.Result : null;
                _placementExpiresAt = _probeStartedAt + 650;
            }

            _probe = null;
        }

        // A hung accessibility provider must not block the dispatcher or spawn more workers.
        if (_probe is null && now >= _nextProbeAt)
        {
            _probeGeneration = _generation;
            _probeStartedAt = now;
            _nextProbeAt = now + 360;
            _probe = Task.Run(() => MeasurePlacement(snapshot));
        }
    }

    private static WindowRect? MeasurePlacement(CaptionSnapshot snapshot)
    {
        if (!TitleBarGeometry.TryReadButtons(snapshot.Handle, out var title, out var buttons)
            || !TitleBarGeometry.TryPlace(snapshot.Frame, buttons, out var candidate))
        {
            return null;
        }

        // Standard non-client captions have no app-drawn client controls in this strip.
        if (title.Height > 0 && candidate.Bottom <= snapshot.ClientTop)
        {
            return candidate.Left >= title.Left + candidate.Width ? candidate : null;
        }

        return TitleBarAccessibility.IsClear(snapshot.Handle, candidate, buttons[^1]) ? candidate : null;
    }

    private void Hide()
    {
        EndDrag();
        if (!_visible)
        {
            return;
        }

        _window.Hide();
        _window.TargetHandle = IntPtr.Zero;
        _window.ResetPointerState();
        _lastTarget = IntPtr.Zero;
        _lastPlacement = default;
        _visible = false;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _timer.Stop();

        if (_foregroundHook != IntPtr.Zero)
        {
            _ = Win32Window.UnhookWinEvent(_foregroundHook);
            _foregroundHook = IntPtr.Zero;
        }

        if (_locationHook != IntPtr.Zero)
        {
            _ = Win32Window.UnhookWinEvent(_locationHook);
            _locationHook = IntPtr.Zero;
        }

        _window.Close();
    }

    private bool IsDarkWindow(IntPtr hwnd)
    {
        var value = 0;
        if (TryGetDwmValue(hwnd, DwmUseImmersiveDarkMode, out value)
            || TryGetDwmValue(hwnd, DwmUseImmersiveDarkModeBefore20H1, out value))
        {
            return value != 0;
        }

        return ThemeManager.Resolve(_settings.Theme) == AppTheme.Dark;
    }

    private static bool TryGetDwmValue(IntPtr hwnd, int attribute, out int value)
    {
        value = 0;
        try
        {
            return Win32Window.DwmGetWindowAttribute(
                hwnd,
                attribute,
                out value,
                sizeof(int)) == 0;
        }
        catch (DllNotFoundException)
        {
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            return false;
        }
    }

    private const int DwmWindowAttributeExtendedFrameBounds = 9;
    private const int DwmUseImmersiveDarkMode = 20;
    private const int DwmUseImmersiveDarkModeBefore20H1 = 19;

    private readonly record struct CaptionSnapshot(
        IntPtr Handle, uint ThreadId, uint ProcessId, long Style, bool CanMeasureCaption, uint Dpi,
        WindowRect Window, WindowRect Frame, int ClientTop, CaptionWindowMode WindowMode);
}
