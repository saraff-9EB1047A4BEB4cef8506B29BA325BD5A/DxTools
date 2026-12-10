using System.Windows;
using System.Windows.Threading;
using DxTools.Core;
using DxTools.App.ViewModels;
using DxTools.Interop;
using DxTools.Engine;

namespace DxTools.App.Services;

public sealed class TaskbarManager : IDisposable
{
    private readonly DisplayService _display;
    private readonly AppSettings _settings;
    private readonly TaskbarIconCache _icons;
    private readonly WindowManager _windowManager;
    private readonly Action _showSettings;
    private readonly bool _safeMode;
    private readonly WindowCatalog _catalog;
    private readonly TrayMirrorService _trayMirror = new();
    private readonly List<TaskbarWindow> _windows = [];
    private readonly HashSet<ShellTaskbarId> _hiddenShellTaskbars = [];
    private readonly DispatcherTimer _shellTimer;
    private ShellTaskbarId? _primaryTaskbar;
    private Dictionary<ShellTaskbarId, bool> _secondaryTaskbars = [];
    private bool _disposed;

    public TaskbarManager(
        DisplayService display,
        AppSettings settings,
        TaskbarIconCache icons,
        WindowManager windowManager,
        Action showSettings,
        bool safeMode,
        UIAccessClient uiAccess)
    {
        _display = display ?? throw new ArgumentNullException(nameof(display));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _icons = icons ?? throw new ArgumentNullException(nameof(icons));
        _windowManager = windowManager ?? throw new ArgumentNullException(nameof(windowManager));
        _showSettings = showSettings ?? throw new ArgumentNullException(nameof(showSettings));
        _safeMode = safeMode;
        _catalog = new WindowCatalog(display, uiAccess);
        _shellTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _shellTimer.Tick += OnShellTimerTick;
    }

    public void Rebuild()
    {
        if (_disposed)
        {
            return;
        }

        _shellTimer.Stop();
        CloseWindows(_windows);
        _windows.Clear();
        RestoreShellTaskbars(_hiddenShellTaskbars);

        if (_safeMode || !_settings.EnableSecondaryTaskbar)
        {
            return;
        }

        var monitors = _display.GetMonitors();
        if (monitors.Count <= 1)
        {
            return;
        }

        var (primary, shellTaskbars, visibility) = CaptureShellTaskbars();
        _primaryTaskbar = primary;
        _secondaryTaskbars = visibility;

        for (var index = 0; index < monitors.Count; index++)
        {
            if (monitors[index].IsPrimary)
            {
                continue;
            }

            var monitor = monitors[index];
            var monitorTaskbars = shellTaskbars.Where(bar => ContainsMonitor(bar.Rect, monitor)).ToArray();
            var replacements = new List<TaskbarWindow>();
            var hidden = new List<ShellTaskbarId>();

            try
            {
                var rows = Math.Clamp(_settings.SplitRows, 1, 3);
                var columns = Math.Clamp(_settings.SplitColumns, 1, 3);

                if (_settings.EnableSplitTaskbars && rows * columns > 1)
                {
                    var cellWidth = monitor.Width / columns;
                    var cellHeight = monitor.Height / rows;
                    var height = Math.Max(36, (int)Math.Round(48 * monitor.Dpi / 96.0));

                    for (var row = 0; row < rows; row++)
                    {
                        for (var column = 0; column < columns; column++)
                        {
                            var left = monitor.X + (column * cellWidth);
                            var top = monitor.Y + (row * cellHeight);
                            var width = column == columns - 1 ? monitor.Right - left : cellWidth;
                            var cellHeightActual = row == rows - 1 ? monitor.Bottom - top : cellHeight;
                            var bounds = new WindowRect
                            {
                                Left = left,
                                Top = top + cellHeightActual - height,
                                Right = left + width,
                                Bottom = top + cellHeightActual,
                            };

                            var splitViewModel = new TaskbarViewModel(
                                _catalog,
                                monitors,
                                index,
                                _icons,
                                _showSettings,
                                _settings.PinnedApps,
                                _windowManager,
                                contextMenusEnabled: _settings.EnableTaskbarContextMenu,
                                autoHide: false,
                                trayMirror: _trayMirror,
                                windowsChanged: RefreshAll,
                                filterBounds: new Rect(left, top, width, cellHeightActual));

                            CreateReplacement(replacements, splitViewModel, monitor, useAppBar: false, bounds);
                        }
                    }
                }
                else
                {
                    var viewModel = new TaskbarViewModel(
                        _catalog,
                        monitors,
                        index,
                        _icons,
                        _showSettings,
                        _settings.PinnedApps,
                        _windowManager,
                        contextMenusEnabled: _settings.EnableTaskbarContextMenu,
                        autoHide: _settings.TaskbarAutoHide,
                        trayMirror: _trayMirror,
                        windowsChanged: RefreshAll);
                    CreateReplacement(replacements, viewModel, monitor,
                        useAppBar: primary is not null && monitorTaskbars.Length == 0);
                }

                // Commit the swap only after every replacement on this monitor is placed.
                foreach (var bar in monitorTaskbars)
                {
                    if (!Win32Taskbar.IsWindowVisible(bar.Handle))
                    {
                        continue;
                    }

                    hidden.Add(bar.Id);
                    _hiddenShellTaskbars.Add(bar.Id);
                    if (!ShellTaskbars.TrySetVisible(bar.Id, visible: false))
                    {
                        throw new InvalidOperationException("Could not hide the Explorer secondary taskbar.");
                    }
                }

                _windows.AddRange(replacements);
                foreach (var id in hidden)
                {
                    visibility[id] = false;
                }
            }
            catch (Exception ex)
            {
                CloseWindows(replacements);
                RestoreShellTaskbars(hidden);
                DxLog.Exception($"Failed to create taskbar for monitor {monitor.DisplayName}.", ex);
            }
        }

        _shellTimer.Start();
    }

    private static void CreateReplacement(
        List<TaskbarWindow> replacements,
        TaskbarViewModel viewModel,
        MonitorInfo monitor,
        bool useAppBar,
        WindowRect? bounds = null)
    {
        TaskbarWindow window;
        try
        {
            window = new TaskbarWindow(viewModel);
        }
        catch
        {
            viewModel.Dispose();
            throw;
        }

        replacements.Add(window);
        window.Show();
        window.Place(monitor, useAppBar, bounds);
    }

    private static (ShellTaskbarId? Primary, IReadOnlyList<ShellTaskbarInfo> Secondary,
        Dictionary<ShellTaskbarId, bool> Visibility) CaptureShellTaskbars()
    {
        var primary = ShellTaskbars.FindPrimary()?.Id;
        var secondary = ShellTaskbars.FindSecondary();
        return (primary, secondary, secondary.ToDictionary(bar => bar.Id,
            bar => Win32Taskbar.IsWindowVisible(bar.Handle)));
    }

    private void OnShellTimerTick(object? sender, EventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            var (primary, _, visibility) = CaptureShellTaskbars();
            // Secondary windows can arrive after the primary bar, or reappear with the same HWND.
            if (primary != _primaryTaskbar || visibility.Count != _secondaryTaskbars.Count
                || visibility.Any(pair => !_secondaryTaskbars.TryGetValue(pair.Key, out var wasVisible)
                    || pair.Value != wasVisible))
            {
                Rebuild();
            }
        }
        catch (Exception ex)
        {
            DxLog.Exception("Failed to reconcile taskbars after an Explorer change.", ex);
            _shellTimer.Start();
        }
    }

    public void RefreshAll()
    {
        foreach (var window in _windows)
        {
            try
            {
                window.Refresh();
            }
            catch (Exception ex)
            {
                DxLog.Exception("Failed to refresh a taskbar window.", ex);
            }
        }
    }

    private static bool ContainsMonitor(WindowRect rect, MonitorInfo monitor)
    {
        var x = rect.Left + (rect.Width / 2.0);
        var y = rect.Top + (rect.Height / 2.0);
        return x >= monitor.X && x < monitor.Right && y >= monitor.Y && y < monitor.Bottom;
    }

    private void RestoreShellTaskbars(IEnumerable<ShellTaskbarId> taskbars)
    {
        foreach (var id in taskbars.ToArray())
        {
            if (!id.IsCurrent || ShellTaskbars.TrySetVisible(id, visible: true))
            {
                _hiddenShellTaskbars.Remove(id);
            }
            else
            {
                DxLog.Warn("Failed to restore an Explorer secondary taskbar.");
            }
        }
    }

    private static void CloseWindows(IEnumerable<TaskbarWindow> windows)
    {
        foreach (var window in windows)
        {
            try
            {
                window.Close();
            }
            catch (Exception ex)
            {
                DxLog.Exception("Failed to close a taskbar window.", ex);
            }
        }
    }

    public void EmergencyRestore()
    {
        RestoreShellTaskbars(_hiddenShellTaskbars);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _shellTimer.Stop();
        _shellTimer.Tick -= OnShellTimerTick;
        CloseWindows(_windows);
        _windows.Clear();
        RestoreShellTaskbars(_hiddenShellTaskbars);
    }
}
