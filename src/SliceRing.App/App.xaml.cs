using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using SliceRing.App.Themes;
using SliceRing.App.UI;
using SliceRing.Core.Configuration;
using SliceRing.Core.Execution;
using SliceRing.Core.Features;
using SliceRing.Core.Logging;
using SliceRing.Core.Registry;
using SliceRing.Native;

namespace SliceRing.App;

public partial class App : System.Windows.Application
{
    private const string SingleInstanceMutexName = "Global\\SliceRing_SingleInstance_Mutex";
    private const string ShowWindowEventName = "Global\\SliceRing_ShowWindow_Event";

    private Mutex? _singleInstanceMutex;
    private EventWaitHandle? _showWindowEvent;
    private CancellationTokenSource? _ipcCts;

    private SettingsStore _settingsStore = null!;
    private AppSettings _settings = null!;
    private ActionRegistry _registry = null!;
    private volatile bool _registryDirty;
    private volatile bool _profilesDirty;
    private FileSystemWatcher? _pluginsWatcher;
    private FileSystemWatcher? _userConfigWatcher;
    private FileSystemWatcher? _profilesWatcher;

    private BackendLocator _locator = null!;
    private MediaAnalyzer _analyzer = null!;
    private SmartOrderEngine _smartOrder = null!;
    private ProfileManager _profiles = null!;
    private UndoHistoryStore _undoStore = null!;
    private JobQueue _jobQueue = null!;

    private TrayController? _tray;
    private InputHookService? _hooks;
    private ExplorerSelectionService _selectionService = null!;
    private HwndSource? _messageWindow;

    private RadialWheelWindow _wheelWindow = null!;
    private ToastWindow _toastWindow = null!;
    private MainWindow? _mainWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, exArgs) =>
        {
            AppLogger.Instance.Error("Unhandled WPF Dispatcher exception", exArgs.Exception);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, exArgs) =>
        {
            if (exArgs.ExceptionObject is Exception ex)
                AppLogger.Instance.Error("Unhandled AppDomain exception", ex);
        };

        _singleInstanceMutex = new Mutex(true, SingleInstanceMutexName, out bool isNew);
        if (!isNew)
        {
            // Signal the already-running instance to show its Control Center window
            try
            {
                using var existingEvt = EventWaitHandle.OpenExisting(ShowWindowEventName);
                existingEvt.Set();
            }
            catch { }

            Shutdown();
            return;
        }

        StartSecondInstanceListener();

        SliceRingPaths.EnsureDirectoriesExist();
        AppLogger.Instance.Info("SliceRing starting up...");

        _settingsStore = new SettingsStore();
        _settings = _settingsStore.Load();

        // If Start with Windows is enabled, refresh the HKCU Run path in case SliceRing.exe was moved
        StartupManager.RefreshPathIfEnabled();
        bool startupEnabled = StartupManager.IsEnabled();
        if (_settings.StartWithWindows != startupEnabled)
        {
            _settings.StartWithWindows = startupEnabled;
            _settingsStore.Save(_settings);
        }

        _registry = new ActionRegistry();
        var loadResult = _registry.LoadFromDefaultLocations();
        _registry.ApplyTargetSizePresets(_settings.TargetSizePresetsMb);
        AppLogger.Instance.Info($"Loaded {loadResult.Actions.Count} actions ({loadResult.Warnings.Count} warning(s)).");
        StartPluginWatchers();

        _locator = new BackendLocator(_settings);
        _analyzer = new MediaAnalyzer(_locator);
        _smartOrder = new SmartOrderEngine();
        _profiles = new ProfileManager();
        _undoStore = new UndoHistoryStore();
        _jobQueue = new JobQueue(_settings, _locator, _analyzer, _undoStore);
        _jobQueue.BatchUpdated += OnBatchUpdated;
        _jobQueue.BatchCompleted += OnBatchCompleted;

        _selectionService = new ExplorerSelectionService();

        // Pre-warm hidden wheel window so even the very first open has zero layout/font stutter
        _wheelWindow = new RadialWheelWindow();
        _wheelWindow.SliceExecuted += OnWheelSliceExecuted;
        _wheelWindow.WheelCancelled += (_, _) => SetWheelOpenState(false);
        _wheelWindow.PreWarm();

        _toastWindow = new ToastWindow();
        _toastWindow.CancelRequested += batchId => _jobQueue.CancelBatch(batchId);
        _toastWindow.DeleteLastResultRequested += OnDeleteLastResult;

        // Hidden message-only window for WM_HOTKEY
        var parameters = new HwndSourceParameters("SliceRingMessageSink")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0
        };
        _messageWindow = new HwndSource(parameters);
        _messageWindow.AddHook(WndProc);

        _hooks = new InputHookService(_settings);
        _hooks.TriggerActivated += OnTriggerActivated;
        _hooks.TriggerReleased += OnTriggerReleased;
        _hooks.CancelRequested += OnCancelRequested;
        _hooks.MouseClickWhileWheelOpen += OnMouseClickWhileWheelOpen;
        _hooks.Start(_messageWindow.Handle);

        _tray = new TrayController(StartupManager.IsEnabled());
        _tray.StartWithWindowsToggled += enabled =>
        {
            StartupManager.SetEnabled(enabled);
            _settings.StartWithWindows = enabled;
            _settingsStore.Save(_settings);
            _mainWindow?.RefreshDynamicState();
        };
        _tray.OpenPluginsFolderRequested += () => OpenInShell(SliceRingPaths.PluginsDir);
        _tray.OpenLogRequested += () => OpenInShell(SliceRingPaths.LogFilePath);
        _tray.OpenSettingsRequested += ShowMainWindow;
        _tray.TestWheelRequested += ShowDemoWheelAtCursor;
        _tray.ExitRequested += ShutdownGracefully;

        AppLogger.Instance.Info($"SliceRing ready. Design={_settings.WheelDesign}, Trigger={_settings.TriggerKeyName} ({_settings.TriggerMode}, tap={_settings.TapWindowMs}ms, hold={_settings.HoldDelayMs}ms), Fallback={_hooks.ActiveHotkeyDisplay}.");

        // Open the SliceRing Control Center window unless launched silently at Windows startup with --minimized
        bool startMinimized = e.Args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));
        if (!startMinimized)
        {
            ShowMainWindow();
        }
    }

    private void StartSecondInstanceListener()
    {
        try
        {
            _showWindowEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowWindowEventName);
            _ipcCts = new CancellationTokenSource();
            var ct = _ipcCts.Token;
            Task.Run(() =>
            {
                while (!ct.IsCancellationRequested)
                {
                    if (_showWindowEvent.WaitOne(500))
                    {
                        Dispatcher.BeginInvoke(ShowMainWindow);
                    }
                }
            }, ct);
        }
        catch { }
    }

    private void StartPluginWatchers()
    {
        try
        {
            _pluginsWatcher = new FileSystemWatcher(SliceRingPaths.PluginsDir, "*.json")
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.CreationTime,
                EnableRaisingEvents = true
            };
            _pluginsWatcher.Changed += (_, _) => _registryDirty = true;
            _pluginsWatcher.Created += (_, _) => _registryDirty = true;
            _pluginsWatcher.Deleted += (_, _) => _registryDirty = true;
            _pluginsWatcher.Renamed += (_, _) => _registryDirty = true;

            _userConfigWatcher = new FileSystemWatcher(SliceRingPaths.AppDataDir, "actions.json")
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.CreationTime | NotifyFilters.FileName,
                EnableRaisingEvents = true
            };
            _userConfigWatcher.Changed += (_, _) => _registryDirty = true;
            _userConfigWatcher.Created += (_, _) => _registryDirty = true;
            _userConfigWatcher.Deleted += (_, _) => _registryDirty = true;

            _profilesWatcher = new FileSystemWatcher(SliceRingPaths.AppDataDir, "profiles.json")
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.CreationTime | NotifyFilters.FileName,
                EnableRaisingEvents = true
            };
            _profilesWatcher.Changed += (_, _) => _profilesDirty = true;
            _profilesWatcher.Created += (_, _) => _profilesDirty = true;
            _profilesWatcher.Deleted += (_, _) => _profilesDirty = true;
            _profilesWatcher.Renamed += (_, _) => _profilesDirty = true;
        }
        catch (Exception ex)
        {
            AppLogger.Instance.Warn($"Could not start plugin folder watcher: {ex.Message}");
        }
    }

    private void ReloadRegistryIfDirty()
    {
        if (_registryDirty)
        {
            _registryDirty = false;
            var res = _registry.LoadFromDefaultLocations();
            _registry.ApplyTargetSizePresets(_settings.TargetSizePresetsMb);
            AppLogger.Instance.Info($"Hot-reloaded registry: {res.Actions.Count} actions ({res.Warnings.Count} warnings).");
        }

        if (_profilesDirty)
        {
            _profilesDirty = false;
            _profiles.Reload();
            AppLogger.Instance.Info($"Hot-reloaded folder profiles: {_profiles.Profiles.Count} profile(s).");
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_hooks != null && _hooks.HandleWindowMessage(msg, wParam))
            handled = true;
        return IntPtr.Zero;
    }

    private void OnTriggerActivated(object? sender, TriggerEventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (_wheelWindow.IsWheelOpen) return;

            var selection = _selectionService.GetCurrentSelection();
            AppLogger.Instance.Debug($"Trigger [{e.Source}] at ({e.CursorX},{e.CursorY}) | Explorer/Desktop={selection.IsExplorerOrDesktop} ({selection.ForegroundWindowClass}) | Selected={selection.SelectedPaths.Count}");

            if (e.Source == TriggerSource.KeyboardHold)
            {
                if (!selection.IsExplorerOrDesktop || selection.SelectedPaths.Count == 0)
                    return;
            }
            else if (e.Source == TriggerSource.FallbackHotkey)
            {
                if (selection.SelectedPaths.Count == 0)
                {
                    _toastWindow.ShowInfo("SliceRing", "Select one or more files in File Explorer or on the Desktop first.");
                    return;
                }
            }

            ReloadRegistryIfDirty();

            var paths = selection.SelectedPaths;
            var profile = _profiles.MatchProfile(selection.ActiveFolderPath, selection.ForegroundProcessName);

            List<ActionDefinition> actions = paths.Count > 0
                ? _registry.GetActionsForFiles(paths, _settings.DisabledActionIds)
                : _registry.AllActions.Where(a => !_settings.DisabledActionIds.Contains(a.Id)).Take(8).ToList();

            actions = _profiles.ApplyProfile(profile, actions);
            actions = _smartOrder.OrderActions(paths, actions, _settings.SmartOrderingEnabled);

            if (actions.Count == 0)
            {
                _toastWindow.ShowInfo("SliceRing", "No enabled actions match the selected file(s). Open SliceRing to enable actions.");
                return;
            }

            var slices = BuildWheelSlices(actions, paths);
            SetWheelOpenState(true);
            _wheelWindow.OpenWheel(
                e.CursorX,
                e.CursorY,
                paths,
                slices,
                _settings.WheelDesign,
                _settings.WheelAnimation,
                _settings.WheelScale,
                _settings.ShowHoverPreview,
                profile?.Name);
        });
    }

    private void OnTriggerReleased(object? sender, TriggerEventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (_wheelWindow.IsWheelOpen)
                _wheelWindow.CompleteOnKeyRelease();
        });
    }

    private void OnCancelRequested(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (_wheelWindow.IsWheelOpen)
                _wheelWindow.CancelAndClose();
        });
    }

    private void OnMouseClickWhileWheelOpen(object? sender, TriggerEventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (_wheelWindow.IsWheelOpen && !_wheelWindow.ContainsPhysicalPoint(e.CursorX, e.CursorY))
            {
                _wheelWindow.CancelAndClose();
            }
        });
    }

    private void OnWheelSliceExecuted(object? sender, WheelSelectionResult e)
    {
        SetWheelOpenState(false);

        ActionDefinition? action = null;
        ActionOption? option = null;

        if (e.SelectedSlice.Tag is ActionDefinition directAction)
        {
            action = directAction;
        }
        else if (e.SelectedSlice.Tag is ActionOption subOpt && e.ParentSlice?.Tag is ActionDefinition parentAction)
        {
            action = parentAction;
            option = subOpt;
        }

        if (action == null) return;

        if (e.FilePaths.Count == 0)
        {
            _toastWindow.ShowInfo(
                "SliceRing Preview",
                $"Select files in Explorer or Desktop and use {_settings.TriggerKeyName} to run '{action.Label}'.");
            return;
        }

        // Guard against dropping an incompatible file type onto a generic drag-fallback slice
        var compatible = _registry.GetActionsForFiles(e.FilePaths, disabledActionIds: null);
        if (!compatible.Any(a => a.Id.Equals(action.Id, StringComparison.OrdinalIgnoreCase)))
        {
            _toastWindow.ShowInfo(
                "SliceRing",
                $"'{action.Label}' doesn't apply to the dropped file type(s).");
            return;
        }

        _smartOrder.RecordUsage(e.FilePaths, action.Id);

        string? trimStart = null;
        string? trimEnd = null;
        if (action.RequiresTrimDialog)
        {
            var info = _analyzer.Probe(e.FilePaths[0]);
            var dlg = new TrimDialog(e.FilePaths[0], info.DurationSeconds, _locator.Resolve("ffmpeg"));
            if (dlg.ShowDialog() != true)
                return;
            trimStart = dlg.TrimStart;
            trimEnd = dlg.TrimEnd;
        }

        PartitionSettings? partition = null;
        if (action.RequiresPartitionDialog || option?.RequiresPartitionDialog == true)
        {
            var info = _analyzer.Probe(e.FilePaths[0]);
            var pdlg = new PartitionDialog(e.FilePaths[0], info.DurationSeconds);
            if (pdlg.ShowDialog() != true)
                return;
            partition = pdlg.ResultSettings;
        }

        ImageCompressSettings? imgCompress = null;
        byte[]? preRenderedImage = null;
        if (action.RequiresImageCompressDialog || option?.RequiresImageCompressDialog == true)
        {
            var idlg = new ImageCompressDialog(e.FilePaths, _locator.Resolve("magick"));
            if (idlg.ShowDialog() != true)
                return;
            imgCompress = idlg.ResultSettings;
            preRenderedImage = e.FilePaths.Count == 1 ? idlg.LastEncodedBytes : null;
        }

        _jobQueue.Enqueue(new JobExecutionRequest
        {
            Action = action,
            Option = option,
            InputPaths = e.FilePaths,
            TrimStart = trimStart,
            TrimEnd = trimEnd,
            Partition = partition,
            ImageCompress = imgCompress,
            PreRenderedImageBytes = preRenderedImage
        });
    }

    private void OnBatchUpdated(JobBatch batch)
    {
        if (!_settings.ShowToasts) return;
        if (batch.Status is JobStatus.Queued or JobStatus.Running)
        {
            Dispatcher.BeginInvoke(() => _toastWindow.ShowBatchProgress(batch));
        }
    }

    private void OnBatchCompleted(JobBatch batch)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (!string.IsNullOrEmpty(batch.ClipboardTextResult))
            {
                try { System.Windows.Clipboard.SetText(batch.ClipboardTextResult); }
                catch (Exception ex) { AppLogger.Instance.Warn($"Clipboard copy failed: {ex.Message}"); }
            }

            if (_settings.ShowToasts)
                _toastWindow.ShowBatchCompleted(batch);
        });
    }

    private void OnDeleteLastResult(string batchId)
    {
        var (deleted, error) = _undoStore.DeleteBatchOutputs(batchId);
        if (error != null)
            _toastWindow.ShowInfo("SliceRing Undo", error);
        else
            _toastWindow.ShowInfo("SliceRing Undo", $"Deleted {deleted} output file(s). Originals are untouched.");
    }

    private void OnUndoLatestFromDashboard()
    {
        var latest = _undoStore.GetLatest();
        if (latest == null)
        {
            _toastWindow.ShowInfo("SliceRing Undo", "No recent SliceRing output found to undo.");
            return;
        }
        OnDeleteLastResult(latest.BatchId);
    }

    private List<WheelSliceItem> BuildWheelSlices(IReadOnlyList<ActionDefinition> actions, IReadOnlyList<string> paths)
    {
        var list = new List<WheelSliceItem>(actions.Count);
        foreach (var a in actions)
        {
            string? missingHint = _locator.GetMissingBackendHint(a);
            string glyph = ActionIcons.For(a.Id, a.Category);

            var subItems = a.SubOptions.Select(opt => new WheelSliceItem
            {
                Id = $"{a.Id}:{opt.Id}",
                Label = opt.Label,
                Icon = glyph,
                Category = a.Category,
                Description = string.IsNullOrWhiteSpace(opt.Description) ? a.Description : opt.Description,
                EstimatedOutputText = MediaAnalyzer.EstimateOutputSizeText(paths, a, opt),
                MissingBackendHint = missingHint,
                Tag = opt
            }).ToList();

            list.Add(new WheelSliceItem
            {
                Id = a.Id,
                Label = a.Label,
                Icon = glyph,
                Category = a.Category,
                Description = a.Description,
                EstimatedOutputText = subItems.Count == 0 ? MediaAnalyzer.EstimateOutputSizeText(paths, a) : null,
                MissingBackendHint = missingHint,
                SubOptions = subItems,
                Tag = a
            });
        }
        return list;
    }

    private void ShowMainWindow()
    {
        ReloadRegistryIfDirty();

        if (_mainWindow == null)
        {
            _mainWindow = new MainWindow(
                _settings,
                _registry,
                _locator,
                () => _hooks?.ActiveHotkeyDisplay ?? _settings.FallbackHotkeyDisplay);

            _mainWindow.SettingsChanged += updated =>
            {
                _settings = updated;
                _settingsStore.Save(_settings);
                _jobQueue.UpdateMaxConcurrency(_settings.MaxConcurrentJobs);
                _registry.ApplyTargetSizePresets(_settings.TargetSizePresetsMb);
                _hooks?.UpdateSettings(_settings);
                _tray?.UpdateStartupChecked(_settings.StartWithWindows);
            };
            _mainWindow.TestWheelRequested += ShowDemoWheelAtCursor;
            _mainWindow.UndoLastRequested += OnUndoLatestFromDashboard;
            _mainWindow.RegistryReloadRequested += () =>
            {
                _registryDirty = true;
                ReloadRegistryIfDirty();
            };
            _mainWindow.QuitRequested += ShutdownGracefully;
        }
        else
        {
            _mainWindow.RefreshDynamicState();
        }

        if (!_mainWindow.IsVisible)
            _mainWindow.Show();

        if (_mainWindow.WindowState == WindowState.Minimized)
            _mainWindow.WindowState = WindowState.Normal;

        _mainWindow.Activate();
    }

    private void ShowDemoWheelAtCursor()
    {
        ReloadRegistryIfDirty();
        var demoFiles = new[] { "sample_video.mp4" };
        var actions = _registry.GetActionsForFiles(demoFiles, _settings.DisabledActionIds);
        var slices = BuildWheelSlices(actions, Array.Empty<string>());

        var pos = System.Windows.Forms.Cursor.Position;
        SetWheelOpenState(true);
        _wheelWindow.OpenWheel(
            pos.X,
            pos.Y,
            Array.Empty<string>(),
            slices,
            _settings.WheelDesign,
            _settings.WheelAnimation,
            _settings.WheelScale,
            _settings.ShowHoverPreview,
            "Preview");
    }

    private void SetWheelOpenState(bool open)
    {
        if (_hooks != null)
            _hooks.IsWheelOpen = open;
    }

    private void ShutdownGracefully()
    {
        _mainWindow?.PrepareForRealShutdown();
        Shutdown();
    }

    private static void OpenInShell(string path)
    {
        try
        {
            if (Directory.Exists(path) || File.Exists(path))
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppLogger.Instance.Warn($"Could not open {path}: {ex.Message}");
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        AppLogger.Instance.Info("SliceRing shutting down.");
        _ipcCts?.Cancel();
        _showWindowEvent?.Dispose();
        _pluginsWatcher?.Dispose();
        _userConfigWatcher?.Dispose();
        _profilesWatcher?.Dispose();
        _hooks?.Dispose();
        _jobQueue?.Dispose();
        _tray?.Dispose();
        _messageWindow?.Dispose();
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
