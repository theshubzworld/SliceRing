using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using SliceRing.Core.Design;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Shapes;
using SliceRing.App.Themes;
using SliceRing.Core.Configuration;
using SliceRing.Core.Execution;
using SliceRing.Core.Features;
using SliceRing.Core.Registry;
using SliceRing.Native;

using WpfPoint = System.Windows.Point;
using WpfPath = System.Windows.Shapes.Path;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;
using MediaSolidColorBrush = System.Windows.Media.SolidColorBrush;

namespace SliceRing.App.UI;

public partial class MainWindow : Window
{
    private readonly AppSettings _settings;
    private readonly ActionRegistry _registry;
    private readonly BackendLocator _locator;
    private readonly Func<string> _getActiveHotkeyDisplay;

    private bool _isInitializing = true;
    private bool _recordingTriggerKey;
    private bool _recordingGlobalHotkey;
    private string _selectedCategory = "All";
    private bool _allowRealClose;

    // Live wheel on the Overview hero, plus page-motion and count-up state
    private readonly MiniWheel _heroWheel;
    private WheelPalette? _heroPalette;
    private string _currentPage = "";
    private DispatcherTimer? _countTimer;
    private int _statEnabled, _statTotal, _statReady, _statToolTotal;
    private readonly HashSet<string> _collapsedCategories = new(StringComparer.OrdinalIgnoreCase);

    public event Action<AppSettings>? SettingsChanged;
    public event Action? TestWheelRequested;
    public event Action? UndoLastRequested;
    public event Action? RegistryReloadRequested;
    public event Action? QuitRequested;

    public MainWindow(
        AppSettings settings,
        ActionRegistry registry,
        BackendLocator locator,
        Func<string> getActiveHotkeyDisplay)
    {
        InitializeComponent();
        _heroWheel = new MiniWheel(HeroWheelCanvas);
        _heroWheel.HoverChanged += OnHeroHover;
        Loaded += (_, _) => { PlayCountUp(); _heroWheel.PlayIntro(); };

        // Title bar in the sidebar's near-black, so the chrome and the sidebar read as one surface.
        SourceInitialized += (_, _) =>
            WindowChromeHelper.ApplyDarkTitleBar(new System.Windows.Interop.WindowInteropHelper(this).Handle,
                caption: (0x08, 0x09, 0x0B), text: (0xB7, 0xBF, 0xCB), border: (0x22, 0x28, 0x31));
        _settings = settings;
        _registry = registry;
        _locator = locator;
        _getActiveHotkeyDisplay = getActiveHotkeyDisplay;

        PopulateAllPages();
        NavigateTo("Overview");
        _isInitializing = false;
    }

    public void PrepareForRealShutdown() => _allowRealClose = true;

    public void RefreshDynamicState()
    {
        bool prevInit = _isInitializing;
        _isInitializing = true;
        try
        {
            StartupCheck.IsChecked = StartupManager.IsEnabled();
        }
        finally
        {
            _isInitializing = prevInit;
        }
        UpdateOverviewStats();
        UpdateHotkeyDisplay();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowRealClose)
        {
            // Keep running smoothly in the system tray when user closes the dashboard window
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }

    private void PopulateAllPages()
    {
        // Designs page
        BuildDesignCards();
        WheelScaleSlider.Value = WheelSize.Clamp(_settings.WheelScale);
        WheelScaleLabel.Text = $"Wheel Size: {(int)Math.Round(WheelScaleSlider.Value * 100)}%";
        AnimStyleCombo.ItemsSource = new[] { "Snappy", "Smooth", "Bouncy" };
        AnimStyleCombo.SelectedIndex = _settings.WheelAnimation switch
        {
            WheelAnimationStyle.Snappy => 0,
            WheelAnimationStyle.Bouncy => 2,
            _ => 1
        };

        // Shortcuts page
        CurrentTriggerKeyText.Text = _settings.TriggerKeyName;
        TriggerModeCombo.ItemsSource = new[] { "Tap then hold", "Hold only" };
        TriggerModeCombo.SelectedIndex = _settings.TriggerMode == TriggerMode.TapThenHold ? 0 : 1;
        HoldDelaySlider.Value = Math.Clamp(_settings.HoldDelayMs, 60, 500);
        TapWindowSlider.Value = Math.Clamp(_settings.TapWindowMs, 200, 800);
        HoldDelayLabel.Text = $"Hold Delay: {(int)HoldDelaySlider.Value} ms";
        TapWindowLabel.Text = $"Tap-Then-Hold Window: {(int)TapWindowSlider.Value} ms";
        DragTriggerCheck.IsChecked = _settings.EnableDragTrigger;
        StartupCheck.IsChecked = StartupManager.IsEnabled();
        UpdateHotkeyDisplay();

        // Actions page
        CustomBackendCombo.ItemsSource = new[] { "ffmpeg", "magick", "7z", "gs", "script" };
        CustomBackendCombo.SelectedIndex = 0;
        BuildCategoryFilters();
        RebuildActionsList();

        // Output & Backends page
        OutputModeCombo.ItemsSource = new[] { "Next to original", "Custom folder" };
        OutputModeCombo.SelectedIndex = _settings.OutputMode == OutputLocationMode.NextToOriginal ? 0 : 1;
        CustomFolderBox.Text = _settings.CustomOutputFolder;
        CustomFolderPanel.Visibility = _settings.OutputMode == OutputLocationMode.CustomFolder ? Visibility.Visible : Visibility.Collapsed;
        ConcurrencySlider.Value = Math.Clamp(_settings.MaxConcurrentJobs, 1, 6);
        ConcurrencyLabel.Text = $"Max Concurrent Background Jobs: {(int)ConcurrencySlider.Value}";
        SmartOrderCheck.IsChecked = _settings.SmartOrderingEnabled;
        HoverPreviewCheck.IsChecked = _settings.ShowHoverPreview;
        ShowToastsCheck.IsChecked = _settings.ShowToasts;
        RebuildBackendsPanel();

        UpdateOverviewStats();
    }

    private void UpdateOverviewStats()
    {
        var palette = WheelTheme.Resolve(_settings.WheelDesign);
        StatDesignText.Text = palette.DisplayName;
        RenderHero(palette);
        StatAnimText.Text = $"{_settings.WheelAnimation} • {(int)Math.Round(_settings.WheelScale * 100)}%";

        int totalActions = _registry.AllActions.Count;
        int enabledActions = _registry.AllActions.Count(a => !_settings.DisabledActionIds.Contains(a.Id));
        _countTimer?.Stop();
        _statEnabled = enabledActions;
        _statTotal = totalActions;
        StatActionsText.Text = $"{enabledActions} / {totalActions}";

        var statuses = _locator.GetAllStatuses();
        int readyBackends = statuses.Values.Count(v => !string.IsNullOrEmpty(v));
        _statReady = readyBackends;
        _statToolTotal = statuses.Count;
        StatBackendsText.Text = $"{readyBackends} / {statuses.Count}";

        var missing = statuses.Where(kv => string.IsNullOrEmpty(kv.Value)).Select(kv => kv.Key).ToList();
        bool allReady = missing.Count == 0;
        StatBackendsText.Foreground = Res(allReady ? "SuccessBrush" : "WarningBrush");
        StatBackendsSub.Text = allReady
            ? "FFmpeg, 7-Zip, ImageMagick, Ghostscript"
            : "Missing: " + string.Join(", ", missing.Select(k => BackendInfo.Find(k)?.DisplayName ?? k));

        // Banner: tell people which actions are dead and why, instead of letting them find out on click.
        var blocked = _registry.AllActions
            .Where(a => !_settings.DisabledActionIds.Contains(a.Id) && !_locator.IsActionBackendReady(a))
            .ToList();
        if (blocked.Count == 0)
        {
            MissingBackendsBanner.Visibility = Visibility.Collapsed;
        }
        else
        {
            var tools = blocked.Select(BackendLocator.GetEffectiveBackend).Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(k => BackendInfo.Find(k)?.DisplayName ?? k).ToList();
            MissingBackendsTitle.Text = $"{blocked.Count} action{(blocked.Count == 1 ? "" : "s")} can't run yet";
            MissingBackendsText.Text = $"Missing {string.Join(" and ", tools)}. These slices are dimmed on the wheel until the tool is installed or linked.";
            MissingBackendsBanner.Visibility = Visibility.Visible;
        }

        string activeHotkey = _getActiveHotkeyDisplay();
        string modeDesc = _settings.TriggerMode == TriggerMode.TapThenHold
            ? $"Tap then hold [{_settings.TriggerKeyName}]"
            : $"Hold [{_settings.TriggerKeyName}]";

        HeroTriggerSummary.Text = $"{modeDesc}  •  Drag + tap [{_settings.TriggerKeyName}]  •  Shortcut: {activeHotkey}";
        SidebarShortcutHint.Text = $"{_settings.TriggerKeyName} • {activeHotkey}";

        GuideLine1.Text = $"Select files in Explorer or on the Desktop, then {modeDesc.ToLowerInvariant()} ({_settings.HoldDelayMs} ms). Hover a slice and release.";
        GuideLine2.Text = $"Or start dragging files and tap [{_settings.TriggerKeyName}] — the wheel opens under your cursor. Drop onto any slice.";
        GuideLine3.Text = $"Or select files and press [{activeHotkey}], then click a slice. Esc or a click outside cancels.";
    }

    private void UpdateHotkeyDisplay()
    {
        string active = _getActiveHotkeyDisplay();
        CurrentHotkeyText.Text = string.IsNullOrWhiteSpace(active) || active == "Unavailable"
            ? _settings.FallbackHotkeyDisplay
            : active;

        if (active == "Unavailable")
        {
            HotkeyStatusText.Text = "Conflict with another app — click Record Shortcut to pick a free combo.";
            HotkeyStatusText.Foreground = new MediaSolidColorBrush(MediaColor.FromRgb(251, 146, 60));
        }
        else if (!active.Equals(_settings.FallbackHotkeyDisplay, StringComparison.OrdinalIgnoreCase))
        {
            HotkeyStatusText.Text = $"Registered automatically as {active} ({_settings.FallbackHotkeyDisplay} was in use by another app).";
            HotkeyStatusText.Foreground = new MediaSolidColorBrush(MediaColor.FromRgb(56, 189, 248));
        }
        else
        {
            HotkeyStatusText.Text = $"Registered and active ({active})";
            HotkeyStatusText.Foreground = new MediaSolidColorBrush(MediaColor.FromRgb(34, 197, 94));
        }
    }

    #region Navigation

    private void OnNavClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is string page)
            NavigateTo(page);
    }

    private void NavigateTo(string page)
    {
        _recordingTriggerKey = false;
        _recordingGlobalHotkey = false;
        ResetRecorderButtons();

        PageOverview.Visibility = page == "Overview" ? Visibility.Visible : Visibility.Collapsed;
        PageDesigns.Visibility = page == "Designs" ? Visibility.Visible : Visibility.Collapsed;
        PageShortcuts.Visibility = page == "Shortcuts" ? Visibility.Visible : Visibility.Collapsed;
        PageActions.Visibility = page == "Actions" ? Visibility.Visible : Visibility.Collapsed;
        PageOutput.Visibility = page == "Output" ? Visibility.Visible : Visibility.Collapsed;

        HighlightNav(NavOverview, page == "Overview");
        HighlightNav(NavDesigns, page == "Designs");
        HighlightNav(NavShortcuts, page == "Shortcuts");
        HighlightNav(NavActions, page == "Actions");
        HighlightNav(NavOutput, page == "Output");

        if (page == "Overview") UpdateOverviewStats();

        // Short fade + slide into the new page (skipped on first load and when Windows animations are off).
        if (!_isInitializing && page != _currentPage)
        {
            AnimatePageIn(page switch
            {
                "Designs" => PageDesigns,
                "Shortcuts" => PageShortcuts,
                "Actions" => (FrameworkElement)PageActions,
                "Output" => PageOutput,
                _ => PageOverview
            });
            if (page == "Overview")
            {
                PlayCountUp();
                _heroWheel.PlayIntro();
            }
        }
        _currentPage = page;
    }

    private void AnimatePageIn(FrameworkElement page)
    {
        if (!Motion.Enabled) return;

        if (page.RenderTransform is not TranslateTransform shift)
        {
            shift = new TranslateTransform();
            page.RenderTransform = shift;
        }
        page.BeginAnimation(OpacityProperty, Motion.To(0, 1, MotionSpec.SlowMs));
        shift.BeginAnimation(TranslateTransform.YProperty, Motion.To(10, 0, MotionSpec.SlowMs));
    }

    /// <summary>Counts the two headline figures up from zero when the Overview appears.</summary>
    private void PlayCountUp()
    {
        _countTimer?.Stop();
        if (!Motion.Enabled) return;

        var start = DateTime.UtcNow;
        double durationMs = MotionSpec.CountUpMs;
        StatActionsText.Text = $"0 / {_statTotal}";
        StatBackendsText.Text = $"0 / {_statToolTotal}";

        _countTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        _countTimer.Tick += (_, _) =>
        {
            double t = Math.Min(1.0, (DateTime.UtcNow - start).TotalMilliseconds / durationMs);
            double eased = 1 - Math.Pow(1 - t, 3);
            StatActionsText.Text = $"{(int)Math.Round(_statEnabled * eased)} / {_statTotal}";
            StatBackendsText.Text = $"{(int)Math.Round(_statReady * eased)} / {_statToolTotal}";
            if (t >= 1.0) _countTimer?.Stop();
        };
        _countTimer.Start();
    }

    private void RenderHero(WheelPalette palette)
    {
        if (ReferenceEquals(_heroPalette, palette)) return;
        _heroPalette = palette;
        _heroWheel.Render(palette);

        // The glow behind the wheel takes the active theme's accent, so the stage always matches the wheel.
        var accent = ((MediaSolidColorBrush)palette.AccentBrush).Color;
        var glow = new RadialGradientBrush
        {
            GradientOrigin = new WpfPoint(0.5, 0.5),
            Center = new WpfPoint(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5
        };
        glow.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0x3A, accent.R, accent.G, accent.B), 0.0));
        glow.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0x14, accent.R, accent.G, accent.B), 0.55));
        glow.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0x00, accent.R, accent.G, accent.B), 1.0));
        glow.Freeze();
        HeroGlow.Fill = glow;
    }

    private void OnHeroHover(int idx) =>
        HeroHoverCaption.Text = idx >= 0
            ? $"{MiniWheel.Samples[idx].Label}  ·  {MiniWheel.Samples[idx].Category}"
            : "Hover a slice — this is the real wheel";

    private void HighlightNav(System.Windows.Controls.Button btn, bool active)
    {
        // Selected page: raised background, accent text and a 3 px accent bar on the left edge.
        btn.Background = active ? Res("AccentSubtleBrush") : System.Windows.Media.Brushes.Transparent;
        btn.Foreground = active ? Res("AccentBrush") : Res("TextMutedBrush");
        btn.BorderBrush = active ? Res("AccentBrush") : System.Windows.Media.Brushes.Transparent;
    }

    private MediaBrush Res(string key) => (MediaBrush)FindResource(key);

    private void OnFixBackendsClick(object sender, RoutedEventArgs e) => NavigateTo("Output");

    #endregion

    #region Designs & Live Preview

    private void BuildDesignCards()
    {
        DesignCardsGrid.Children.Clear();

        foreach (WheelDesignStyle style in Enum.GetValues<WheelDesignStyle>())
        {
            var palette = WheelTheme.Resolve(style);
            bool selected = _settings.WheelDesign == style;

            var card = new Border
            {
                Background = selected ? Res("SurfaceRaisedBrush") : Res("SurfaceBrush"),
                BorderBrush = selected ? palette.AccentBrush : Res("BorderBrushSubtle"),
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(14, 12, 14, 14),
                Margin = new Thickness(0, 0, 10, 10),
                Cursor = System.Windows.Input.Cursors.Hand
            };

            var stack = new StackPanel();

            // The wheel itself, in this theme (icons only at thumbnail size). Hover lights a slice.
            var canvas = new Canvas();
            new MiniWheel(canvas, compact: true).Render(palette);
            stack.Children.Add(new Viewbox
            {
                MaxWidth = 150,
                MaxHeight = 150,
                Child = canvas,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center
            });

            var nameRow = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            nameRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            nameRow.Children.Add(new TextBlock
            {
                Text = palette.DisplayName,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = Res("TextPrimaryBrush")
            });
            if (selected)
            {
                var check = new TextBlock
                {
                    Text = "\uE73E",
                    FontFamily = new System.Windows.Media.FontFamily(ActionIcons.FontFamilyName),
                    FontSize = 14,
                    Foreground = palette.AccentBrush,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(check, 1);
                nameRow.Children.Add(check);
            }
            stack.Children.Add(nameRow);
            stack.Children.Add(new TextBlock
            {
                Text = palette.Tagline,
                FontSize = 12,
                Foreground = Res("TextMutedBrush"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0)
            });

            card.Child = stack;
            var captured = style;
            card.MouseLeftButtonUp += (_, _) =>
            {
                _settings.WheelDesign = captured;
                _settings.Theme = captured == WheelDesignStyle.FrostedGlass ? ThemeMode.Light : ThemeMode.Dark;
                BuildDesignCards();
                CommitSettings();
            };

            DesignCardsGrid.Children.Add(card);
        }
    }

    private void OnWheelScaleChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializing) return;
        _settings.WheelScale = Math.Round(e.NewValue, 2);
        WheelScaleLabel.Text = $"Wheel Size: {(int)Math.Round(_settings.WheelScale * 100)}%";
        CommitSettings();
    }

    private void OnAnimStyleChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        _settings.WheelAnimation = AnimStyleCombo.SelectedIndex switch
        {
            0 => WheelAnimationStyle.Snappy,
            2 => WheelAnimationStyle.Bouncy,
            _ => WheelAnimationStyle.Smooth
        };
        CommitSettings();
    }

    #endregion

    #region Shortcuts & Interactive Key Recorder

    private void OnRecordTriggerKeyClick(object sender, RoutedEventArgs e)
    {
        _recordingGlobalHotkey = false;
        _recordingTriggerKey = !_recordingTriggerKey;
        ResetRecorderButtons();
        if (_recordingTriggerKey)
        {
            RecordTriggerKeyBtn.Content = "Press any key now...";
            RecordTriggerKeyBtn.Background = new MediaSolidColorBrush(MediaColor.FromRgb(234, 88, 12));
        }
    }

    private void OnRecordHotkeyClick(object sender, RoutedEventArgs e)
    {
        _recordingTriggerKey = false;
        _recordingGlobalHotkey = !_recordingGlobalHotkey;
        ResetRecorderButtons();
        if (_recordingGlobalHotkey)
        {
            RecordHotkeyBtn.Content = "Press Ctrl/Alt/Shift + Key...";
            RecordHotkeyBtn.Background = new MediaSolidColorBrush(MediaColor.FromRgb(147, 51, 234));
        }
    }

    private void ResetRecorderButtons()
    {
        RecordTriggerKeyBtn.Content = "Record New Key...";
        RecordTriggerKeyBtn.ClearValue(System.Windows.Controls.Control.BackgroundProperty);
        RecordHotkeyBtn.Content = "Record Shortcut...";
        RecordHotkeyBtn.ClearValue(System.Windows.Controls.Control.BackgroundProperty);
    }

    private void OnWindowKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            NavigateTo("Actions");
            ActionSearchBox.Focus();
            ActionSearchBox.SelectAll();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && ActionSearchBox.IsKeyboardFocused && ActionSearchBox.Text.Length > 0)
        {
            ActionSearchBox.Clear();
            e.Handled = true;
            return;
        }

        if (!_recordingTriggerKey && !_recordingGlobalHotkey) return;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape)
        {
            _recordingTriggerKey = false;
            _recordingGlobalHotkey = false;
            ResetRecorderButtons();
            e.Handled = true;
            return;
        }

        // Ignore lone modifier keys
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
            return;

        int vk = KeyInterop.VirtualKeyFromKey(key);
        if (vk <= 0) return;

        if (_recordingTriggerKey)
        {
            _settings.TriggerVirtualKey = vk;
            _settings.TriggerKeyName = FormatKeyName(key);
            CurrentTriggerKeyText.Text = _settings.TriggerKeyName;
            _recordingTriggerKey = false;
            ResetRecorderButtons();
            CommitSettings();
            e.Handled = true;
        }
        else if (_recordingGlobalHotkey)
        {
            var mods = Keyboard.Modifiers;
            uint winMods = 0;
            var parts = new List<string>();
            if (mods.HasFlag(ModifierKeys.Control)) { winMods |= 0x0002; parts.Add("Ctrl"); }
            if (mods.HasFlag(ModifierKeys.Alt)) { winMods |= 0x0001; parts.Add("Alt"); }
            if (mods.HasFlag(ModifierKeys.Shift)) { winMods |= 0x0004; parts.Add("Shift"); }

            if (winMods == 0)
            {
                HotkeyStatusText.Text = "Include at least one modifier (Ctrl, Alt, or Shift) with your key.";
                HotkeyStatusText.Foreground = new MediaSolidColorBrush(MediaColor.FromRgb(251, 146, 60));
                e.Handled = true;
                return;
            }

            parts.Add(FormatKeyName(key));
            _settings.FallbackHotkeyModifiers = winMods;
            _settings.FallbackHotkeyVirtualKey = (uint)vk;
            _settings.FallbackHotkeyDisplay = string.Join("+", parts);
            _recordingGlobalHotkey = false;
            ResetRecorderButtons();
            CommitSettings();
            UpdateHotkeyDisplay();
            e.Handled = true;
        }
    }

    private void OnQuickPickKeyClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is string tag)
        {
            var parts = tag.Split(':');
            if (parts.Length == 2 && int.TryParse(parts[1], out int vk))
            {
                _settings.TriggerKeyName = parts[0];
                _settings.TriggerVirtualKey = vk;
                CurrentTriggerKeyText.Text = parts[0];
                CommitSettings();
            }
        }
    }

    private void OnTriggerSettingsChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        _settings.TriggerMode = TriggerModeCombo.SelectedIndex == 0 ? TriggerMode.TapThenHold : TriggerMode.HoldOnly;
        CommitSettings();
    }

    private void OnTriggerSlidersChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializing) return;
        _settings.HoldDelayMs = (int)HoldDelaySlider.Value;
        _settings.TapWindowMs = (int)TapWindowSlider.Value;
        HoldDelayLabel.Text = $"Hold Delay: {_settings.HoldDelayMs} ms";
        TapWindowLabel.Text = $"Tap-Then-Hold Window: {_settings.TapWindowMs} ms";
        CommitSettings();
    }

    private void OnTriggerCheckChanged(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _settings.EnableDragTrigger = DragTriggerCheck.IsChecked == true;
        CommitSettings();
    }

    private void OnStartupCheckChanged(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        bool enabled = StartupCheck.IsChecked == true;
        _settings.StartWithWindows = enabled;
        StartupManager.SetEnabled(enabled);
        CommitSettings();
    }

    private static string FormatKeyName(Key key) => key switch
    {
        Key.Oem3 => "Backquote",
        Key.Capital => "CapsLock",
        _ => key.ToString()
    };

    #endregion

    #region Keep / Hide Actions + Custom Action Builder

    private void BuildCategoryFilters()
    {
        CategoryFilterPanel.Children.Clear();
        var categories = new List<string> { "All" };
        categories.AddRange(_registry.AllActions.Select(a => a.Category).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c));

        foreach (var cat in categories)
        {
            bool active = cat.Equals(_selectedCategory, StringComparison.OrdinalIgnoreCase);
            var btn = new System.Windows.Controls.Button
            {
                Content = cat,
                Style = (Style)FindResource(active ? "PrimaryButtonStyle" : "SecondaryButtonStyle"),
                Padding = new Thickness(11, 5, 11, 5),
                Margin = new Thickness(0, 0, 6, 4),
                Tag = cat
            };
            btn.Click += (_, _) =>
            {
                _selectedCategory = cat;
                BuildCategoryFilters();
                RebuildActionsList();
            };
            CategoryFilterPanel.Children.Add(btn);
        }
    }

    private IEnumerable<ActionDefinition> GetFilteredActions()
    {
        string q = ActionSearchBox?.Text?.Trim() ?? string.Empty;
        return _registry.AllActions
            .Where(a => _selectedCategory == "All" || a.Category.Equals(_selectedCategory, StringComparison.OrdinalIgnoreCase))
            .Where(a => string.IsNullOrEmpty(q) ||
                        a.Label.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                        a.Description.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                        a.Extensions.Any(ext => ext.Contains(q, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(a => a.Category)
            .ThenBy(a => a.Label);
    }

    private void RebuildActionsList()
    {
        ActionsListPanel.Children.Clear();
        var statuses = _locator.GetAllStatuses();
        var filtered = GetFilteredActions().ToList();
        bool searching = !string.IsNullOrWhiteSpace(ActionSearchBox?.Text);

        if (filtered.Count == 0)
        {
            ActionsListPanel.Children.Add(BuildEmptyActionsState());
            return;
        }

        foreach (var group in filtered.GroupBy(a => a.Category, StringComparer.OrdinalIgnoreCase))
        {
            // While searching, every group stays open so a match can never hide inside a collapsed section.
            var groupItems = group.ToList();
            bool collapsed = !searching && _collapsedCategories.Contains(group.Key);
            int onCount = groupItems.Count(a => !_settings.DisabledActionIds.Contains(a.Id));
            var (header, countBlock) = BuildCategoryHeader(group.Key, groupItems.Count, onCount, collapsed, searching);
            ActionsListPanel.Children.Add(header);
            if (collapsed) continue;

            Action updateCategoryCount = () =>
            {
                int curOn = groupItems.Count(a => !_settings.DisabledActionIds.Contains(a.Id));
                countBlock.Text = curOn == groupItems.Count ? $"{groupItems.Count} on" : $"{curOn} of {groupItems.Count} on";
            };

            foreach (var action in groupItems)
                ActionsListPanel.Children.Add(BuildActionRow(action, statuses, updateCategoryCount));
        }
    }

    private (Border Header, TextBlock CountBlock) BuildCategoryHeader(string category, int total, int enabled, bool collapsed, bool locked)
    {
        var header = new Border
        {
            Background = System.Windows.Media.Brushes.Transparent,   // transparent but hit-testable
            Padding = new Thickness(4, 10, 4, 6),
            Margin = new Thickness(0, 6, 0, 0),
            Cursor = locked ? System.Windows.Input.Cursors.Arrow : System.Windows.Input.Cursors.Hand
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        grid.Children.Add(new TextBlock
        {
            Text = collapsed ? "\uE76C" : "\uE70D",
            FontFamily = new System.Windows.Media.FontFamily(ActionIcons.FontFamilyName),
            FontSize = 11,
            Foreground = Res("TextSubtleBrush"),
            VerticalAlignment = VerticalAlignment.Center
        });

        var name = new TextBlock
        {
            Text = category.ToUpperInvariant(),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = Res("TextMutedBrush"),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(name, 1);
        grid.Children.Add(name);

        var count = new TextBlock
        {
            Text = enabled == total ? $"{total} on" : $"{enabled} of {total} on",
            FontSize = 12,
            Foreground = Res("TextSubtleBrush"),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(count, 2);
        grid.Children.Add(count);

        header.Child = grid;
        if (!locked)
        {
            header.MouseLeftButtonUp += (_, _) =>
            {
                if (!_collapsedCategories.Remove(category)) _collapsedCategories.Add(category);
                RebuildActionsList();
            };
        }
        return (header, count);
    }

    private UIElement BuildEmptyActionsState()
    {
        var panel = new StackPanel
        {
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            Margin = new Thickness(0, 48, 0, 0)
        };
        panel.Children.Add(new TextBlock
        {
            Text = "\uE721",
            FontFamily = new System.Windows.Media.FontFamily(ActionIcons.FontFamilyName),
            FontSize = 30,
            Foreground = Res("TextSubtleBrush"),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center
        });
        panel.Children.Add(new TextBlock
        {
            Text = "No matching actions",
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Foreground = Res("TextPrimaryBrush"),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            Margin = new Thickness(0, 12, 0, 0)
        });
        panel.Children.Add(new TextBlock
        {
            Text = "Try a different word, or clear the search and category filter.",
            FontSize = 12,
            Foreground = Res("TextMutedBrush"),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 14)
        });
        var clear = new System.Windows.Controls.Button
        {
            Content = "Clear filters",
            Style = (Style)FindResource("SecondaryButtonStyle"),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center
        };
        clear.Click += (_, _) =>
        {
            ActionSearchBox.Clear();
            _selectedCategory = "All";
            BuildCategoryFilters();
            RebuildActionsList();
        };
        panel.Children.Add(clear);
        return new Border { Child = panel };
    }

    private Border BuildActionRow(ActionDefinition action, Dictionary<string, string?> backendStatuses, Action? onToggle = null)
    {
        {
            bool isEnabled = !_settings.DisabledActionIds.Contains(action.Id);
            string effectiveBackend = BackendLocator.GetEffectiveBackend(action);
            bool backendReady = effectiveBackend.Equals("builtin", StringComparison.OrdinalIgnoreCase) ||
                                effectiveBackend.Equals("script", StringComparison.OrdinalIgnoreCase) ||
                                (backendStatuses.TryGetValue(effectiveBackend, out var p) && !string.IsNullOrEmpty(p));

            var row = new Border
            {
                Background = Res("SurfaceBrush"),
                BorderBrush = Res("BorderBrushSubtle"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 0, 0, 6),
                Opacity = backendReady ? 1.0 : 0.8
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var cb = new System.Windows.Controls.CheckBox
            {
                IsChecked = isEnabled,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0)
            };
            var capturedId = action.Id;
            cb.Checked += (_, _) => { _settings.DisabledActionIds.Remove(capturedId); onToggle?.Invoke(); CommitSettings(); };
            cb.Unchecked += (_, _) => { _settings.DisabledActionIds.Add(capturedId); onToggle?.Invoke(); CommitSettings(); };
            Grid.SetColumn(cb, 0);
            grid.Children.Add(cb);

            var info = new StackPanel();
            var titleRow = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            titleRow.Children.Add(new TextBlock
            {
                Text = ActionIcons.For(action.Id, action.Category),
                FontFamily = new System.Windows.Media.FontFamily(ActionIcons.FontFamilyName),
                FontSize = 15,
                Foreground = Res("AccentBrush"),
                Width = 26,
                VerticalAlignment = VerticalAlignment.Center
            });
            titleRow.Children.Add(new TextBlock
            {
                Text = action.Label,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Res("TextPrimaryBrush")
            });
            titleRow.Children.Add(new TextBlock
            {
                Text = $"   {action.Category}  •  {string.Join(", ", action.Extensions.Take(5))}",
                FontSize = 12,
                Foreground = Res("TextSubtleBrush"),
                VerticalAlignment = VerticalAlignment.Center
            });
            info.Children.Add(titleRow);
            info.Children.Add(new TextBlock
            {
                Text = action.Description,
                FontSize = 12,
                Foreground = Res("TextMutedBrush"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 12, 0)
            });
            Grid.SetColumn(info, 1);
            grid.Children.Add(info);

            // Colour means something: a ready tool is just quiet text, a missing one gets the amber chip.
            FrameworkElement badge;
            if (backendReady)
            {
                badge = new TextBlock
                {
                    Text = effectiveBackend,
                    FontSize = 12,
                    Foreground = Res("TextSubtleBrush"),
                    VerticalAlignment = VerticalAlignment.Center
                };
            }
            else
            {
                badge = new Border
                {
                    Background = new MediaSolidColorBrush(MediaColor.FromArgb(40, 251, 191, 36)),
                    BorderBrush = Res("WarningBrush"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(7),
                    Padding = new Thickness(8, 3, 8, 3),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = $"needs {BackendInfo.Find(effectiveBackend)?.DisplayName ?? effectiveBackend}",
                        FontSize = 12,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = Res("WarningBrush")
                    }
                };
            }
            Grid.SetColumn(badge, 2);
            grid.Children.Add(badge);

            row.Child = grid;
            return row;
        }
    }

    private void OnActionSearchChanged(object sender, TextChangedEventArgs e)
    {
        if (!_isInitializing) RebuildActionsList();
    }

    private void OnEnableAllShownClick(object sender, RoutedEventArgs e)
    {
        foreach (var a in GetFilteredActions())
            _settings.DisabledActionIds.Remove(a.Id);
        RebuildActionsList();
        CommitSettings();
    }

    private void OnDisableAllShownClick(object sender, RoutedEventArgs e)
    {
        foreach (var a in GetFilteredActions())
            _settings.DisabledActionIds.Add(a.Id);
        RebuildActionsList();
        CommitSettings();
    }

    private void OnToggleCustomBuilderClick(object sender, RoutedEventArgs e)
    {
        CustomActionForm.Visibility = CustomActionForm.Visibility == Visibility.Visible
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    private void OnSaveCustomActionClick(object sender, RoutedEventArgs e)
    {
        string label = CustomLabelBox.Text.Trim();
        var exts = CustomExtBox.Text.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Trim().TrimStart('.').ToLowerInvariant())
            .Where(x => !string.IsNullOrEmpty(x))
            .ToList();
        string backend = CustomBackendCombo.SelectedItem?.ToString() ?? "ffmpeg";
        string suffix = CustomSuffixBox.Text.Trim();
        string outExt = CustomOutExtBox.Text.Trim();
        var args = CommandBuilder.SplitCommandTemplate(CustomArgsBox.Text.Trim());

        if (string.IsNullOrWhiteSpace(label) || exts.Count == 0 || args.Count == 0)
        {
            System.Windows.MessageBox.Show("Please fill in Label, Extensions, and Command Arguments.", "SliceRing", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        string safeId = "custom_" + new string(label.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
        var def = new ActionDefinition
        {
            Id = safeId,
            Label = label,
            Icon = ActionIcons.Tools,
            Category = "Custom",
            Description = $"Custom {backend} action ({string.Join(", ", exts)})",
            Extensions = exts,
            Backend = backend,
            OutputSuffix = suffix,
            OutputExtension = outExt,
            Args = args
        };

        SliceRingPaths.EnsureDirectoriesExist();
        var pluginFile = System.IO.Path.Combine(SliceRingPaths.PluginsDir, $"{safeId}.json");
        File.WriteAllText(pluginFile, JsonSerializer.Serialize(def, new JsonSerializerOptions { WriteIndented = true }));

        RegistryReloadRequested?.Invoke();
        BuildCategoryFilters();
        RebuildActionsList();
        CustomActionForm.Visibility = Visibility.Collapsed;
        System.Windows.MessageBox.Show($"Saved custom action '{label}' to:\n{pluginFile}\n\nIt is live on your wheel right now!", "SliceRing", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    #endregion

    #region Output & Backends

    private void RebuildBackendsPanel()
    {
        BackendsPanel.Children.Clear();
        var statuses = _locator.GetAllStatuses();

        foreach (var kv in statuses)
        {
            bool found = !string.IsNullOrEmpty(kv.Value);
            var info = BackendInfo.Find(kv.Key);
            string displayName = info?.DisplayName ?? kv.Key;
            int unlocks = _registry.AllActions.Count(a => BackendLocator.GetEffectiveBackend(a).Equals(kv.Key, StringComparison.OrdinalIgnoreCase));

            var card = new Border
            {
                Background = Res("BgAppBrush"),
                BorderBrush = found ? Res("BorderBrushSubtle") : Res("WarningBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 11, 14, 11),
                Margin = new Thickness(0, 0, 0, 8)
            };
            var body = new StackPanel();

            // Header: name + what it unlocks, and a status chip
            var header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var titleStack = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            titleStack.Children.Add(new TextBlock
            {
                Text = displayName,
                FontSize = 13.5,
                FontWeight = FontWeights.Bold,
                Foreground = Res("TextPrimaryBrush"),
                VerticalAlignment = VerticalAlignment.Center
            });
            titleStack.Children.Add(new TextBlock
            {
                Text = info == null ? string.Empty : $"   {info.Purpose} · {unlocks} action{(unlocks == 1 ? "" : "s")}",
                FontSize = 12,
                Foreground = Res("TextMutedBrush"),
                VerticalAlignment = VerticalAlignment.Center
            });
            header.Children.Add(titleStack);

            var chip = new Border
            {
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(9, 3, 9, 3),
                Background = new MediaSolidColorBrush(found ? MediaColor.FromArgb(40, 34, 197, 94) : MediaColor.FromArgb(45, 249, 115, 22)),
                Child = new TextBlock
                {
                    Text = found ? "Found" : "Missing",
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = found
                        ? new MediaSolidColorBrush(MediaColor.FromRgb(134, 239, 172))
                        : new MediaSolidColorBrush(MediaColor.FromRgb(253, 186, 116))
                }
            };
            Grid.SetColumn(chip, 1);
            header.Children.Add(chip);
            body.Children.Add(header);

            // Path (found) or install guidance (missing)
            body.Children.Add(new TextBlock
            {
                Text = found ? kv.Value
                    : info == null ? "Not found"
                    : info.InstallCommand != null ? $"Install:  {info.InstallCommand}"
                    : "Not on winget — use the download page, or link it with Browse…",
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                FontSize = 12,
                Foreground = found ? Res("TextBodyBrush") : Res("TextMutedBrush"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 8, 0, 0),
                ToolTip = found ? kv.Value : null
            });

            // Actions
            var buttons = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            var backendKey = kv.Key;

            var browseBtn = new System.Windows.Controls.Button
            {
                Content = found ? "Change…" : "Browse…",
                Style = (Style)FindResource("SecondaryButtonStyle"),
                Padding = new Thickness(10, 4, 10, 4),
                Margin = new Thickness(0, 0, 6, 0)
            };
            browseBtn.Click += (_, _) =>
            {
                var dlg = new Microsoft.Win32.OpenFileDialog
                {
                    Title = $"Locate {displayName} executable",
                    Filter = "Executable (*.exe)|*.exe|All files (*.*)|*.*"
                };
                if (dlg.ShowDialog() == true)
                {
                    _settings.BackendPaths[backendKey] = dlg.FileName;
                    CommitSettings();
                    RebuildBackendsPanel();
                    RebuildActionsList();
                }
            };
            buttons.Children.Add(browseBtn);

            if (!found && info != null)
            {
                if (info.InstallCommand != null)
                {
                    var copyBtn = new System.Windows.Controls.Button
                    {
                        Content = "Copy install command",
                        Style = (Style)FindResource("PrimaryButtonStyle"),
                        Padding = new Thickness(10, 4, 10, 4),
                        Margin = new Thickness(0, 0, 6, 0),
                        FontSize = 12
                    };
                    copyBtn.Click += (_, _) =>
                    {
                        try { System.Windows.Clipboard.SetText(info.InstallCommand); copyBtn.Content = "Copied"; }
                        catch { copyBtn.Content = "Clipboard busy — try again"; }
                    };
                    buttons.Children.Add(copyBtn);
                }

                var webBtn = new System.Windows.Controls.Button
                {
                    Content = "Download page",
                    // No install command (e.g. Ghostscript) → the download page is the primary action.
                    Style = (Style)FindResource(info.InstallCommand == null ? "PrimaryButtonStyle" : "SecondaryButtonStyle"),
                    Padding = new Thickness(10, 4, 10, 4)
                };
                webBtn.Click += (_, _) => OpenShell(info.HomepageUrl);
                buttons.Children.Add(webBtn);
            }
            else if (found && _settings.BackendPaths.ContainsKey(backendKey))
            {
                var resetBtn = new System.Windows.Controls.Button
                {
                    Content = "Reset to auto-detect",
                    Style = (Style)FindResource("SecondaryButtonStyle"),
                    Padding = new Thickness(10, 4, 10, 4)
                };
                resetBtn.Click += (_, _) =>
                {
                    _settings.BackendPaths.Remove(backendKey);
                    CommitSettings();
                    RebuildBackendsPanel();
                    RebuildActionsList();
                };
                buttons.Children.Add(resetBtn);
            }
            body.Children.Add(buttons);

            card.Child = body;
            BackendsPanel.Children.Add(card);
        }
    }

    private void OnOutputSettingsChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        _settings.OutputMode = OutputModeCombo.SelectedIndex == 0
            ? OutputLocationMode.NextToOriginal
            : OutputLocationMode.CustomFolder;
        CustomFolderPanel.Visibility = _settings.OutputMode == OutputLocationMode.CustomFolder
            ? Visibility.Visible
            : Visibility.Collapsed;
        CommitSettings();
    }

    private void OnCustomFolderTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isInitializing) return;
        string value = CustomFolderBox.Text.Trim();
        if (!string.Equals(_settings.CustomOutputFolder, value, StringComparison.Ordinal))
        {
            _settings.CustomOutputFolder = value;
            CommitSettings();
        }
    }

    private void OnBrowseOutputFolderClick(object sender, RoutedEventArgs e)
    {
        using var dlg = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "Choose default SliceRing output folder"
        };
        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            CustomFolderBox.Text = dlg.SelectedPath;
            _settings.CustomOutputFolder = dlg.SelectedPath;
            CommitSettings();
        }
    }

    private void OnConcurrencyChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitializing) return;
        _settings.MaxConcurrentJobs = (int)e.NewValue;
        ConcurrencyLabel.Text = $"Max Concurrent Background Jobs: {_settings.MaxConcurrentJobs}";
        CommitSettings();
    }

    private void OnBehaviorCheckChanged(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        _settings.SmartOrderingEnabled = SmartOrderCheck.IsChecked == true;
        _settings.ShowHoverPreview = HoverPreviewCheck.IsChecked == true;
        _settings.ShowToasts = ShowToastsCheck.IsChecked == true;
        CommitSettings();
    }

    #endregion

    #region Utility Actions

    private void CommitSettings()
    {
        SettingsChanged?.Invoke(_settings);
        UpdateOverviewStats();
    }

    private void OnTestWheelClick(object sender, RoutedEventArgs e) => TestWheelRequested?.Invoke();
    private void OnUndoLastClick(object sender, RoutedEventArgs e) => UndoLastRequested?.Invoke();
    private void OnHideToTrayClick(object sender, RoutedEventArgs e) => Hide();
    private void OnQuitAppClick(object sender, RoutedEventArgs e)
    {
        _allowRealClose = true;
        QuitRequested?.Invoke();
    }

    private void OnOpenUserActionsClick(object sender, RoutedEventArgs e)
    {
        SliceRingPaths.EnsureDirectoriesExist();
        if (!File.Exists(SliceRingPaths.UserActionsFilePath))
            File.WriteAllText(SliceRingPaths.UserActionsFilePath, "{\n  \"version\": \"1.0\",\n  \"actions\": []\n}\n");
        OpenShell(SliceRingPaths.UserActionsFilePath);
    }

    private void OnOpenPluginsClick(object sender, RoutedEventArgs e)
    {
        SliceRingPaths.EnsureDirectoriesExist();
        OpenShell(SliceRingPaths.PluginsDir);
    }

    private void OnOpenProfilesClick(object sender, RoutedEventArgs e)
    {
        SliceRingPaths.EnsureDirectoriesExist();
        new ProfileManager().EnsureFileExists();
        if (File.Exists(SliceRingPaths.ProfilesFilePath))
            OpenShell(SliceRingPaths.ProfilesFilePath);
    }

    private void OnOpenLogClick(object sender, RoutedEventArgs e)
    {
        if (File.Exists(SliceRingPaths.LogFilePath))
            OpenShell(SliceRingPaths.LogFilePath);
    }

    private static void OpenShell(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
    }

    #endregion
}
