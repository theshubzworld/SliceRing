using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using SliceRing.App.Themes;
using SliceRing.Core.Configuration;
using SliceRing.Core.UI;
using SliceRing.Native;

using WpfPoint = System.Windows.Point;
using WpfPath = System.Windows.Shapes.Path;
using WpfDragEventArgs = System.Windows.DragEventArgs;
using WpfDataFormats = System.Windows.DataFormats;
using WpfDragDropEffects = System.Windows.DragDropEffects;
using MediaColor = System.Windows.Media.Color;
using MediaSolidColorBrush = System.Windows.Media.SolidColorBrush;

namespace SliceRing.App.UI;

public partial class RadialWheelWindow : Window
{
    private const string MorePageSliceId = "__slicering_more_page__";
    private const string BackPageSliceId = "__slicering_back_page__";

    private static readonly IEasingFunction OpenEase = FreezeEase(new CubicEase { EasingMode = EasingMode.EaseOut });
    private static readonly IEasingFunction BouncyOpenEase = FreezeBackEase(new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.20 });
    private static readonly IEasingFunction CloseEase = FreezeEase(new CubicEase { EasingMode = EasingMode.EaseIn });
    private static readonly BitmapCache SharedWheelCache = new() { EnableClearType = true, RenderAtScale = 1.0 };

    private WheelPalette _palette = WheelTheme.NeonOrbit;
    private WheelAnimationStyle _animStyle = WheelAnimationStyle.Smooth;
    private WheelLayoutSpec _layout = null!;
    private MonitorWorkAreaDip _activeViewport;
    private double _activeUserScale = 1.0;

    private List<WheelSliceItem> _allSlices = new();
    private List<WheelSliceItem> _visiblePageSlices = new();
    private int _currentPageIndex;
    private int _totalPages = 1;

    private WheelSliceItem? _activeSubmenuParent;
    private IReadOnlyList<string> _currentFiles = Array.Empty<string>();
    private string _centerTitle = "Drop File";
    private string _centerSubtitle = "PREVIEW";
    private bool _showHoverPreview = true;
    private bool _isOpen;
    private double _currentDpiScale = 1.0;
    private int _animToken;

    private int _hoveredSliceIndex = -1;
    private bool _hoveringHub;

    private readonly List<WpfPath> _slicePaths = new();
    private readonly List<TextBlock> _sliceIcons = new();
    private readonly List<TextBlock> _sliceLabels = new();
    private Ellipse? _hubEllipse;

    public event EventHandler<WheelSelectionResult>? SliceExecuted;
    public event EventHandler? WheelCancelled;

    public bool IsWheelOpen => _isOpen;
    public bool IsSubmenuOpen => _activeSubmenuParent != null;

    public RadialWheelWindow()
    {
        InitializeComponent();

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            MonitorDpiHelper.ApplyNonActivatingStyle(hwnd);
        };

        WheelCanvas.MouseMove += OnWheelMouseMove;
        WheelCanvas.MouseLeftButtonUp += OnWheelMouseClick;
        RootGrid.MouseRightButtonUp += (_, _) => HandleSecondaryClick();
        DragOver += OnWheelDragOver;
        Drop += OnWheelDrop;
    }

    public void PreWarm()
    {
        try
        {
            Left = -20000;
            Top = -20000;
            RootGrid.Opacity = 0;
            Show();
            UpdateLayout();
            Hide();
        }
        catch { }
    }

    public bool ContainsPhysicalPoint(int physicalX, int physicalY)
    {
        if (!_isOpen) return false;
        double dipX = physicalX / _currentDpiScale;
        double dipY = physicalY / _currentDpiScale;
        return dipX >= Left && dipX <= Left + Width &&
               dipY >= Top && dipY <= Top + Height;
    }

    public void OpenWheel(
        int cursorPhysicalX,
        int cursorPhysicalY,
        IReadOnlyList<string> filePaths,
        IReadOnlyList<WheelSliceItem> slices,
        WheelDesignStyle designStyle,
        WheelAnimationStyle animStyle,
        double wheelScale,
        bool showHoverPreview,
        string? profileBadge = null)
    {
        var workArea = MonitorDpiHelper.GetMonitorWorkAreaDip(cursorPhysicalX, cursorPhysicalY);
        OpenWheelInViewport(
            workArea,
            filePaths,
            slices,
            designStyle,
            animStyle,
            wheelScale,
            showHoverPreview,
            profileBadge);
    }

    /// <summary>
    /// Opens the wheel computed strictly for the supplied viewport work area (also used by Resolution QA preview).
    /// </summary>
    public void OpenWheelInViewport(
        MonitorWorkAreaDip viewport,
        IReadOnlyList<string> filePaths,
        IReadOnlyList<WheelSliceItem> slices,
        WheelDesignStyle designStyle,
        WheelAnimationStyle animStyle,
        double wheelScale,
        bool showHoverPreview,
        string? profileBadge = null)
    {
        int token = ++_animToken;
        _currentFiles = filePaths;
        _allSlices = slices.ToList();
        _currentPageIndex = 0;
        _activeSubmenuParent = null;
        _palette = WheelTheme.Resolve(designStyle);
        _animStyle = animStyle;
        _showHoverPreview = showHoverPreview;
        _activeViewport = viewport;
        _activeUserScale = wheelScale;
        _currentDpiScale = viewport.DpiScale > 0 ? viewport.DpiScale : 1.0;
        _hoveredSliceIndex = -1;
        _hoveringHub = false;

        BuildCenterLabels(filePaths, profileBadge);
        BuildCurrentPageSlices();

        _layout = WheelLayoutCalculator.Compute(
            viewport.WorkLeft,
            viewport.WorkTop,
            viewport.WorkWidth,
            viewport.WorkHeight,
            viewport.CursorX,
            viewport.CursorY,
            _layoutCountForCurrentMode(_allSlices.Count, _visiblePageSlices.Count),
            wheelScale);

        // Cancel any in-flight animations before repositioning
        RootGrid.BeginAnimation(OpacityProperty, null);
        WheelScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        WheelScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);

        Width = _layout.WindowWidth;
        Height = _layout.WindowHeight;
        Left = _layout.WindowLeft;
        Top = _layout.WindowTop;

        WheelScale.CenterX = _layout.CenterX;
        WheelScale.CenterY = _layout.CenterY;

        PositionDescriptionPanel();
        RenderActiveMode();
        UpdateDescriptionPanel(null);

        RootGrid.Opacity = Motion.Enabled ? 0 : 1;
        WheelScale.ScaleX = Motion.Enabled ? 0.88 : 1.0;
        WheelScale.ScaleY = Motion.Enabled ? 0.88 : 1.0;
        RootGrid.CacheMode = Motion.Enabled ? SharedWheelCache : null;

        _isOpen = true;
        if (!IsVisible) Show();
        UpdateLayout();

        if (Motion.Enabled)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
            {
                if (token == _animToken && _isOpen)
                    AnimateOpen(token);
            });
        }
    }

    /// <summary>
    /// Called when the trigger key is released in Trigger A (hold-and-release).
    /// - If hovering a direct action: executes immediately.
    /// - If hovering an action with presets (e.g. Compress / Target Size): opens its dedicated submenu panel.
    /// - If hovering More / Back: switches wheel page without closing.
    /// - If hovering hub or outside: cancels cleanly.
    /// </summary>
    public void CompleteOnKeyRelease()
    {
        if (!_isOpen) return;
        if (_activeSubmenuParent != null) return; // User is interacting with contextual submenu panel

        if (_layout.Mode == WheelPresentationMode.CompactGrid)
            return; // Grid uses click/drop

        if (_hoveringHub && _currentPageIndex > 0)
        {
            SwitchToPage(_currentPageIndex - 1);
            return;
        }

        if (_hoveredSliceIndex >= 0 && _hoveredSliceIndex < _visiblePageSlices.Count)
        {
            ActivateSlice(_visiblePageSlices[_hoveredSliceIndex], _currentFiles);
        }
        else
        {
            CancelAndClose();
        }
    }

    public void CancelAndClose()
    {
        if (!_isOpen) return;
        _activeSubmenuParent = null;
        CloseAnimated();
        WheelCancelled?.Invoke(this, EventArgs.Empty);
    }

    private static int _layoutCountForCurrentMode(int totalActions, int pageCount) =>
        Math.Max(pageCount, Math.Min(totalActions, WheelLayoutCalculator.MaxSlicesPerRadialPage));

    private void BuildCurrentPageSlices()
    {
        int maxPerPage = WheelLayoutCalculator.MaxSlicesPerRadialPage;
        if (_allSlices.Count <= maxPerPage)
        {
            _totalPages = 1;
            _currentPageIndex = 0;
            _visiblePageSlices = _allSlices.ToList();
            return;
        }

        // Paginate into pages of 7 real actions + 1 navigation slice (More / Back) so ZERO actions are ever hidden
        const int pageCapacity = 7;
        _totalPages = (int)Math.Ceiling(_allSlices.Count / (double)pageCapacity);
        _currentPageIndex = Math.Clamp(_currentPageIndex, 0, _totalPages - 1);

        int skip = _currentPageIndex * pageCapacity;
        var pageItems = _allSlices.Skip(skip).Take(pageCapacity).ToList();

        if (_currentPageIndex < _totalPages - 1)
        {
            int remaining = _allSlices.Count - (skip + pageItems.Count);
            pageItems.Add(new WheelSliceItem
            {
                Id = MorePageSliceId,
                Label = "More",
                Icon = "\uE712", // Segoe Fluent Icons More (...)
                Description = $"Show {remaining} more action(s) (Page {_currentPageIndex + 2} of {_totalPages})"
            });
        }
        else
        {
            pageItems.Add(new WheelSliceItem
            {
                Id = BackPageSliceId,
                Label = "Back",
                Icon = "\uE72B", // Segoe Fluent Icons Back arrow
                Description = $"Return to primary actions (Page 1 of {_totalPages})"
            });
        }

        _visiblePageSlices = pageItems;
    }

    private void SwitchToPage(int pageIndex)
    {
        _currentPageIndex = Math.Clamp(pageIndex, 0, Math.Max(0, _totalPages - 1));
        _hoveredSliceIndex = -1;
        _hoveringHub = false;
        BuildCurrentPageSlices();

        // Recompute slice slots cleanly within the exact same viewport bounds
        _layout = WheelLayoutCalculator.Compute(
            _activeViewport.WorkLeft,
            _activeViewport.WorkTop,
            _activeViewport.WorkWidth,
            _activeViewport.WorkHeight,
            _activeViewport.CursorX,
            _activeViewport.CursorY,
            _visiblePageSlices.Count,
            _activeUserScale);

        if (_layout.Mode == WheelPresentationMode.RadialWheel)
            RenderRadialWheel();
        else
            RenderCompactGrid();
        UpdateDescriptionPanel(null);
    }

    private void RenderActiveMode()
    {
        if (_activeSubmenuParent != null)
        {
            WheelCanvas.Visibility = Visibility.Collapsed;
            CompactGridPanel.Visibility = Visibility.Collapsed;
            SubmenuPanel.Visibility = Visibility.Visible;
            RenderSubmenuPanel(_activeSubmenuParent);
            return;
        }

        SubmenuPanel.Visibility = Visibility.Collapsed;

        if (_layout.Mode == WheelPresentationMode.RadialWheel)
        {
            CompactGridPanel.Visibility = Visibility.Collapsed;
            WheelCanvas.Visibility = Visibility.Visible;
            RenderRadialWheel();
        }
        else
        {
            WheelCanvas.Visibility = Visibility.Collapsed;
            CompactGridPanel.Visibility = Visibility.Visible;
            RenderCompactGrid();
        }
    }

    private void RenderRadialWheel()
    {
        WheelCanvas.Width = _layout.WheelCanvasWidth;
        WheelCanvas.Height = _layout.WheelCanvasHeight;
        WheelCanvas.Children.Clear();
        _slicePaths.Clear();
        _sliceIcons.Clear();
        _sliceLabels.Clear();
        _hubEllipse = null;

        double cx = _layout.CenterX;
        double cy = _layout.CenterY;

        // 1. Solid opaque backing ring plate (prevents underlying UI text showing through gaps & blocks accidental click-through)
        double plateR = _layout.OuterRadius + 4.0;
        var backingPlate = new Ellipse
        {
            Width = plateR * 2.0,
            Height = plateR * 2.0,
            Fill = _palette.RingBackdropFill,
            Stroke = _palette.SliceStroke,
            StrokeThickness = 1.5
        };
        Canvas.SetLeft(backingPlate, cx - plateR);
        Canvas.SetTop(backingPlate, cy - plateR);
        WheelCanvas.Children.Add(backingPlate);

        // 2. Render each segment strictly within its calculated slot
        int count = Math.Min(_visiblePageSlices.Count, _layout.SliceSlots.Count);
        for (int i = 0; i < count; i++)
        {
            var slice = _visiblePageSlices[i];
            var slot = _layout.SliceSlots[i];

            var path = new WpfPath
            {
                Data = WheelGeometry.RoundedSector(cx, cy, _layout.InnerRadius, _layout.OuterRadius, slot.StartDeg, slot.EndDeg, 10),
                Fill = _palette.SliceFill,
                Stroke = _palette.SliceStroke,
                StrokeThickness = 1.2,
                Cursor = slice.IsUnavailable ? System.Windows.Input.Cursors.Arrow : System.Windows.Input.Cursors.Hand
            };
            WheelCanvas.Children.Add(path);
            _slicePaths.Add(path);

            // Category accent arc near the outer rim (matches SliceRing's visual identity)
            double sweepSpan = slot.EndDeg - slot.StartDeg;
            double tabHalf = Math.Min(sweepSpan * 0.20, 12.0);
            WheelCanvas.Children.Add(new WpfPath
            {
                Data = WheelGeometry.Arc(cx, cy, _layout.OuterRadius - 6.0, slot.MidDeg - tabHalf, slot.MidDeg + tabHalf),
                Stroke = _palette.CategoryBrush(slice.Category),
                StrokeThickness = 2.6,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Opacity = slice.IsUnavailable ? 0.35 : 0.90,
                IsHitTestVisible = false
            });

            // Clipped vertical stack centered strictly inside the segment's safe inscribed chord width
            var contentBox = new Border
            {
                Width = slot.SafeWidth,
                ClipToBounds = true,
                Opacity = slice.IsUnavailable ? 0.48 : 1.0,
                IsHitTestVisible = false
            };

            var stack = new StackPanel
            {
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            var iconTb = new TextBlock
            {
                Text = slice.Icon,
                FontFamily = new System.Windows.Media.FontFamily(ActionIcons.FontFamilyName),
                FontSize = _layout.IconFontSize,
                Foreground = _palette.PrimaryText,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 4)
            };
            stack.Children.Add(iconTb);
            _sliceIcons.Add(iconTb);

            string shortLabel = WheelLabelFormatter.FormatSegmentLabel(slice.Label, maxChars: 11);
            if (slice.HasSubOptions && shortLabel.Length <= 9)
                shortLabel += " ▸";

            var labelTb = new TextBlock
            {
                Text = shortLabel,
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
                FontSize = _layout.LabelFontSize,
                FontWeight = FontWeights.SemiBold,
                Foreground = _palette.PrimaryText,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.NoWrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = slot.SafeWidth
            };
            stack.Children.Add(labelTb);
            _sliceLabels.Add(labelTb);

            contentBox.Child = stack;

            double stackH = slot.IconBounds.Height + 3.0 + slot.LabelBounds.Height;
            Canvas.SetLeft(contentBox, slot.CenterX - (slot.SafeWidth / 2.0));
            Canvas.SetTop(contentBox, slot.CenterY - (stackH / 2.0));
            WheelCanvas.Children.Add(contentBox);
        }

        // 3. Independent Centre Element (strict 16px clearance gap inside InnerRadius)
        double hubR = _layout.HubRadius;
        _hubEllipse = new Ellipse
        {
            Width = hubR * 2.0,
            Height = hubR * 2.0,
            Fill = _palette.HubFill,
            Stroke = _palette.HubStroke,
            StrokeThickness = 2.4,
            Cursor = _currentPageIndex > 0 ? System.Windows.Input.Cursors.Hand : System.Windows.Input.Cursors.Arrow
        };
        Canvas.SetLeft(_hubEllipse, cx - hubR);
        Canvas.SetTop(_hubEllipse, cy - hubR);
        WheelCanvas.Children.Add(_hubEllipse);

        double hubContentW = (hubR * 2.0) - 18.0;
        var hubPanel = new StackPanel
        {
            Width = hubContentW,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            IsHitTestVisible = false
        };

        // Top badge pill for clear visual hierarchy
        var badgeBorder = new Border
        {
            Background = _palette.SliceFill,
            BorderBrush = _palette.AccentBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(7, 1.5, 7, 1.5),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 5)
        };
        badgeBorder.Child = new TextBlock
        {
            Text = _currentPageIndex > 0 ? $"PAGE {_currentPageIndex + 1}/{_totalPages}" : _centerSubtitle,
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
            FontSize = 11.5,
            FontWeight = FontWeights.Bold,
            Foreground = _palette.AccentBrush,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        hubPanel.Children.Add(badgeBorder);

        hubPanel.Children.Add(new TextBlock
        {
            Text = _currentPageIndex > 0 ? "← Back" : _centerTitle,
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
            FontSize = 14,
            FontWeight = FontWeights.Bold,
            Foreground = _palette.PrimaryText,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.NoWrap,
            TextTrimming = TextTrimming.CharacterEllipsis
        });

        hubPanel.Children.Add(new TextBlock
        {
            Text = _currentPageIndex > 0 ? "Primary" : "Esc to cancel",
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
            FontSize = 11.5,
            Foreground = _palette.SecondaryText,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 2, 0, 0)
        });

        Canvas.SetLeft(hubPanel, cx - (hubContentW / 2.0));
        Canvas.SetTop(hubPanel, cy - 33);
        WheelCanvas.Children.Add(hubPanel);
    }

    private void RenderCompactGrid()
    {
        CompactGridPanel.Width = _layout.WheelCanvasWidth;
        CompactGridPanel.Height = _layout.WheelCanvasHeight;
        CompactGridPanel.Background = _palette.RingBackdropFill;
        CompactGridPanel.BorderBrush = _palette.AccentBrush;

        GridHeaderBorder.Background = _palette.HubFill;
        GridHeaderBorder.BorderBrush = _palette.HubStroke;
        GridHeaderTitle.Text = _centerTitle;
        GridHeaderTitle.Foreground = _palette.PrimaryText;
        GridHeaderSubtitle.Text = _centerSubtitle;
        GridHeaderSubtitle.Foreground = _palette.AccentBrush;

        CompactActionGrid.Columns = Math.Max(2, _layout.GridColumns);
        CompactActionGrid.Children.Clear();

        foreach (var slice in _visiblePageSlices)
        {
            var tile = new Border
            {
                Background = _palette.SliceFill,
                BorderBrush = _palette.SliceStroke,
                BorderThickness = new Thickness(1.2),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(8, 10, 8, 10),
                Margin = new Thickness(4),
                MinHeight = _layout.GridCellHeight - 8,
                Cursor = System.Windows.Input.Cursors.Hand,
                AllowDrop = true
            };

            var stack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center
            };

            var iconTb = new TextBlock
            {
                Text = slice.Icon,
                FontFamily = new System.Windows.Media.FontFamily(ActionIcons.FontFamilyName),
                FontSize = 24,
                Foreground = _palette.PrimaryText,
                TextAlignment = TextAlignment.Center,
                Opacity = slice.IsUnavailable ? 0.48 : 1.0,
                Margin = new Thickness(0, 0, 0, 4)
            };
            stack.Children.Add(iconTb);

            string label = WheelLabelFormatter.FormatSegmentLabel(slice.Label, maxChars: 13);
            if (slice.HasSubOptions) label += " ▸";

            var labelTb = new TextBlock
            {
                Text = label,
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = _palette.PrimaryText,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.NoWrap,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            stack.Children.Add(labelTb);

            tile.Child = stack;

            var captured = slice;
            Action highlightTile = () =>
            {
                tile.Background = _palette.SliceHoverFill;
                tile.BorderBrush = _palette.AccentBrush;
                iconTb.Foreground = _palette.HoverText;
                labelTb.Foreground = _palette.HoverText;
                UpdateDescriptionPanel(captured);
            };
            Action unhighlightTile = () =>
            {
                tile.Background = _palette.SliceFill;
                tile.BorderBrush = _palette.SliceStroke;
                iconTb.Foreground = _palette.PrimaryText;
                labelTb.Foreground = _palette.PrimaryText;
                UpdateDescriptionPanel(null);
            };

            tile.MouseEnter += (_, _) => highlightTile();
            tile.MouseLeave += (_, _) => unhighlightTile();
            tile.MouseLeftButtonUp += (_, _) => ActivateSlice(captured, _currentFiles);
            tile.DragEnter += (_, de) =>
            {
                if (de.Data.GetDataPresent(WpfDataFormats.FileDrop))
                {
                    de.Effects = WpfDragDropEffects.Copy;
                    highlightTile();
                }
                else
                {
                    de.Effects = WpfDragDropEffects.None;
                }
                de.Handled = true;
            };
            tile.DragOver += (_, de) =>
            {
                de.Effects = de.Data.GetDataPresent(WpfDataFormats.FileDrop)
                    ? WpfDragDropEffects.Copy
                    : WpfDragDropEffects.None;
                de.Handled = true;
            };
            tile.DragLeave += (_, _) => unhighlightTile();
            tile.Drop += (_, de) =>
            {
                de.Handled = true;
                unhighlightTile();
                if (de.Data.GetDataPresent(WpfDataFormats.FileDrop) &&
                    de.Data.GetData(WpfDataFormats.FileDrop) is string[] droppedPaths &&
                    droppedPaths.Length > 0)
                {
                    ActivateSlice(captured, droppedPaths);
                    return;
                }
                CancelAndClose();
            };

            CompactActionGrid.Children.Add(tile);
        }
    }

    private void RenderSubmenuPanel(WheelSliceItem parent)
    {
        double panelW = Math.Clamp(_layout.WindowWidth - 20, 310, 460);
        double maxPanelH = _layout.WheelCanvasHeight;

        SubmenuPanel.Width = panelW;
        SubmenuPanel.MaxHeight = maxPanelH;
        SubmenuPanel.Background = _palette.RingBackdropFill;
        SubmenuPanel.BorderBrush = _palette.AccentBrush;
        SubmenuPanel.Margin = new Thickness(0, Math.Max(0, (_layout.WheelCanvasHeight - Math.Min(maxPanelH, 360)) / 2.0), 0, 0);

        SubmenuBackButton.Background = _palette.SliceFill;
        SubmenuBackButton.Foreground = _palette.PrimaryText;
        SubmenuBackButton.BorderBrush = _palette.SliceStroke;

        SubmenuTitleText.Text = parent.Label;
        SubmenuTitleText.Foreground = _palette.PrimaryText;
        SubmenuSubtitleText.Text = string.IsNullOrWhiteSpace(parent.Description)
            ? "Choose a preset below"
            : parent.Description;
        SubmenuSubtitleText.Foreground = _palette.SecondaryText;

        SubmenuOptionsPanel.Children.Clear();

        foreach (var opt in parent.SubOptions)
        {
            var card = new Border
            {
                Background = _palette.SliceFill,
                BorderBrush = _palette.SliceStroke,
                BorderThickness = new Thickness(1.2),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(14, 11, 14, 11),
                Margin = new Thickness(0, 0, 0, 8),
                Cursor = System.Windows.Input.Cursors.Hand
            };

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var optTitle = new TextBlock
            {
                Text = opt.Label,
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                Foreground = _palette.PrimaryText
            };
            var optDesc = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(opt.Description) ? parent.Description : opt.Description,
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
                FontSize = 12.5,
                Foreground = _palette.SecondaryText,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0)
            };
            textStack.Children.Add(optTitle);
            textStack.Children.Add(optDesc);
            Grid.SetColumn(textStack, 0);
            row.Children.Add(textStack);

            if (!string.IsNullOrWhiteSpace(opt.EstimatedOutputText))
            {
                var pill = new Border
                {
                    Background = _palette.SliceHoverFill,
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(9, 4, 9, 4),
                    Margin = new Thickness(12, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                pill.Child = new TextBlock
                {
                    Text = opt.EstimatedOutputText,
                    FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
                    FontSize = 12,
                    FontWeight = FontWeights.Bold,
                    Foreground = _palette.HoverText
                };
                Grid.SetColumn(pill, 1);
                row.Children.Add(pill);
            }

            card.Child = row;

            var capturedOpt = opt;
            card.MouseEnter += (_, _) =>
            {
                card.Background = _palette.SliceHoverFill;
                card.BorderBrush = _palette.AccentBrush;
                optTitle.Foreground = _palette.HoverText;
                optDesc.Foreground = _palette.HoverText;
                UpdateDescriptionPanel(capturedOpt, parent.Label);
            };
            card.MouseLeave += (_, _) =>
            {
                card.Background = _palette.SliceFill;
                card.BorderBrush = _palette.SliceStroke;
                optTitle.Foreground = _palette.PrimaryText;
                optDesc.Foreground = _palette.SecondaryText;
                UpdateDescriptionPanel(parent);
            };
            card.MouseLeftButtonUp += (_, _) => ExecuteOption(capturedOpt, parent, _currentFiles);

            SubmenuOptionsPanel.Children.Add(card);
        }

        UpdateDescriptionPanel(parent);
    }

    private void ActivateSlice(WheelSliceItem slice, IReadOnlyList<string> files)
    {
        if (slice.IsUnavailable)
        {
            UpdateDescriptionPanel(slice);
            return;
        }

        if (slice.Id == MorePageSliceId)
        {
            SwitchToPage(_currentPageIndex + 1);
            return;
        }

        if (slice.Id == BackPageSliceId)
        {
            SwitchToPage(0);
            return;
        }

        if (slice.HasSubOptions)
        {
            // Open dedicated contextual submenu panel (never two simultaneous radial wheels!)
            _currentFiles = files;
            _activeSubmenuParent = slice;
            RenderActiveMode();
            return;
        }

        ExecuteOption(slice, null, files);
    }

    private void ExecuteOption(WheelSliceItem selected, WheelSliceItem? parent, IReadOnlyList<string> files)
    {
        var result = new WheelSelectionResult
        {
            SelectedSlice = selected,
            ParentSlice = parent,
            FilePaths = files
        };
        _activeSubmenuParent = null;
        CloseAnimated();
        SliceExecuted?.Invoke(this, result);
    }

    private void PositionDescriptionPanel()
    {
        var d = _layout.DescriptionBounds;
        DescriptionPanel.Width = d.Width;
        DescriptionPanel.Height = d.Height;
        DescriptionPanel.Margin = new Thickness(d.Left, d.Top, 0, 0);
        DescriptionPanel.Background = _palette.TooltipBackground;
        DescriptionPanel.BorderBrush = _palette.TooltipBorder;
        DescriptionTitleText.Foreground = _palette.PrimaryText;
        DescriptionBodyText.Foreground = _palette.SecondaryText;
        EstimateBadge.Background = _palette.SliceHoverFill;
        EstimateText.Foreground = _palette.HoverText;
        DescriptionPanel.Visibility = _showHoverPreview ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateDescriptionPanel(WheelSliceItem? item, string? prefixTitle = null)
    {
        if (!_showHoverPreview) return;

        if (item == null)
        {
            DescriptionTitleText.Text = _activeSubmenuParent != null
                ? _activeSubmenuParent.Label
                : "SliceRing — Ready";
            DescriptionBodyText.Text = _layout.Mode == WheelPresentationMode.CompactGrid
                ? "Click an action tile to run it. Originals are never modified."
                : "Hover an action to see details, or click/release to run. Press Esc to cancel.";
            EstimateBadge.Visibility = Visibility.Collapsed;
            return;
        }

        DescriptionTitleText.Text = string.IsNullOrEmpty(prefixTitle)
            ? item.Label
            : $"{prefixTitle}  •  {item.Label}";

        DescriptionBodyText.Text = item.IsUnavailable
            ? item.MissingBackendHint!
            : item.HasSubOptions
                ? $"{item.Description} — select to choose presets ({string.Join(", ", item.SubOptions.Select(s => s.Label))})."
                : (string.IsNullOrWhiteSpace(item.Description) ? item.Label : item.Description);

        if (!string.IsNullOrWhiteSpace(item.EstimatedOutputText))
        {
            EstimateText.Text = item.EstimatedOutputText;
            EstimateBadge.Visibility = Visibility.Visible;
        }
        else
        {
            EstimateBadge.Visibility = Visibility.Collapsed;
        }
    }

    private void UpdateHoverFromPoint(WpfPoint pt)
    {
        if (_layout.Mode != WheelPresentationMode.RadialWheel || _activeSubmenuParent != null || _visiblePageSlices.Count == 0)
            return;

        double dx = pt.X - _layout.CenterX;
        double dy = pt.Y - _layout.CenterY;
        double dist = Math.Sqrt(dx * dx + dy * dy);

        if (dist <= _layout.HubRadius)
        {
            SetHoveredState(-1, hoveringHub: true);
            return;
        }

        // Ignore narrow moat between hub and segments
        if (dist < _layout.InnerRadius)
        {
            SetHoveredState(-1, hoveringHub: false);
            return;
        }

        if (dist <= _layout.OuterRadius + 4.0)
        {
            double angleDeg = Math.Atan2(dy, dx) * (180.0 / Math.PI);
            int idx = GetSliceIndexFromAngle(angleDeg);
            SetHoveredState(idx, hoveringHub: false);
            return;
        }

        SetHoveredState(-1, hoveringHub: false);
    }

    private int GetSliceIndexFromAngle(double angleDeg)
    {
        int count = _visiblePageSlices.Count;
        if (count <= 0) return -1;
        double sweep = 360.0 / count;
        double baseStart = -90.0 - (sweep / 2.0);
        double rel = NormalizeAngle360(angleDeg - baseStart);
        int idx = (int)Math.Floor(rel / sweep);
        return Math.Clamp(idx, 0, count - 1);
    }

    private void SetHoveredState(int sliceIdx, bool hoveringHub)
    {
        if (sliceIdx == _hoveredSliceIndex && hoveringHub == _hoveringHub)
            return;

        _hoveredSliceIndex = sliceIdx;
        _hoveringHub = hoveringHub;

        for (int i = 0; i < _slicePaths.Count; i++)
        {
            bool active = (i == _hoveredSliceIndex);
            _slicePaths[i].Fill = active ? _palette.SliceHoverFill : _palette.SliceFill;
            _slicePaths[i].Stroke = active ? _palette.AccentBrush : _palette.SliceStroke;
            _slicePaths[i].StrokeThickness = active ? 2.0 : 1.2;
            _sliceIcons[i].Foreground = active ? _palette.HoverText : _palette.PrimaryText;
            _sliceLabels[i].Foreground = active ? _palette.HoverText : _palette.PrimaryText;
        }

        if (_hubEllipse != null)
        {
            _hubEllipse.StrokeThickness = (_hoveringHub && _currentPageIndex > 0) ? 3.2 : 2.4;
        }

        if (_hoveredSliceIndex >= 0 && _hoveredSliceIndex < _visiblePageSlices.Count)
            UpdateDescriptionPanel(_visiblePageSlices[_hoveredSliceIndex]);
        else
            UpdateDescriptionPanel(null);
    }

    private void BuildCenterLabels(IReadOnlyList<string> paths, string? profileBadge)
    {
        if (paths.Count == 0)
        {
            _centerTitle = "Drop File";
            _centerSubtitle = string.IsNullOrEmpty(profileBadge) ? "PREVIEW" : profileBadge.ToUpperInvariant();
            return;
        }

        if (paths.Count == 1)
        {
            var p = paths[0];
            var name = Directory.Exists(p)
                ? new DirectoryInfo(p).Name
                : System.IO.Path.GetFileName(p);
            _centerTitle = name.Length > 12 ? name[..10] + "…" : name;

            if (Directory.Exists(p))
            {
                _centerSubtitle = string.IsNullOrEmpty(profileBadge) ? "FOLDER" : profileBadge.ToUpperInvariant();
            }
            else
            {
                var ext = System.IO.Path.GetExtension(p).TrimStart('.').ToUpperInvariant();
                _centerSubtitle = string.IsNullOrEmpty(profileBadge)
                    ? (string.IsNullOrEmpty(ext) ? "FILE" : ext)
                    : $"{ext} • {profileBadge.ToUpperInvariant()}";
            }
        }
        else
        {
            _centerTitle = $"{paths.Count} items";
            var exts = paths
                .Where(File.Exists)
                .Select(p => System.IO.Path.GetExtension(p).TrimStart('.').ToUpperInvariant())
                .Where(e => !string.IsNullOrEmpty(e))
                .Distinct()
                .ToList();

            string typeTag = exts.Count == 1 ? exts[0] : "MIXED";
            _centerSubtitle = string.IsNullOrEmpty(profileBadge) ? typeTag : $"{typeTag} • {profileBadge.ToUpperInvariant()}";
        }
    }

    private void AnimateOpen(int token)
    {
        int ms = _animStyle switch
        {
            WheelAnimationStyle.Snappy => 95,
            WheelAnimationStyle.Bouncy => 145,
            _ => 125
        };
        var ease = _animStyle == WheelAnimationStyle.Bouncy ? BouncyOpenEase : OpenEase;
        var dur = new Duration(TimeSpan.FromMilliseconds(ms));

        var fade = CreateAnim(0.0, 1.0, new Duration(TimeSpan.FromMilliseconds(Math.Min(ms, 115))), OpenEase);
        var scaleX = CreateAnim(0.88, 1.0, dur, ease);
        var scaleY = CreateAnim(0.88, 1.0, dur, ease);

        fade.Completed += (_, _) =>
        {
            if (token == _animToken && _isOpen)
                RootGrid.CacheMode = null;
        };

        RootGrid.BeginAnimation(OpacityProperty, fade);
        WheelScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleX);
        WheelScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleY);
    }

    private void CloseAnimated()
    {
        int token = ++_animToken;
        _isOpen = false;
        if (!Motion.Enabled)
        {
            RootGrid.CacheMode = null;
            RootGrid.Opacity = 0;
            Hide();
            return;
        }
        RootGrid.CacheMode = SharedWheelCache;

        var dur = new Duration(TimeSpan.FromMilliseconds(85));
        var fade = CreateAnim(RootGrid.Opacity, 0.0, dur, CloseEase);
        var scaleX = CreateAnim(WheelScale.ScaleX, 0.90, dur, CloseEase);
        var scaleY = CreateAnim(WheelScale.ScaleY, 0.90, dur, CloseEase);

        fade.Completed += (_, _) =>
        {
            if (token == _animToken && !_isOpen)
            {
                RootGrid.CacheMode = null;
                Hide();
            }
        };

        RootGrid.BeginAnimation(OpacityProperty, fade);
        WheelScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleX);
        WheelScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleY);
    }

    private void OnWheelMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isOpen) return;
        UpdateHoverFromPoint(e.GetPosition(WheelCanvas));
    }

    private void OnWheelMouseClick(object sender, MouseButtonEventArgs e)
    {
        if (!_isOpen || _activeSubmenuParent != null) return;
        UpdateHoverFromPoint(e.GetPosition(WheelCanvas));

        if (_hoveringHub)
        {
            if (_currentPageIndex > 0)
                SwitchToPage(_currentPageIndex - 1);
            else
                CancelAndClose();
            return;
        }

        if (_hoveredSliceIndex >= 0 && _hoveredSliceIndex < _visiblePageSlices.Count)
        {
            ActivateSlice(_visiblePageSlices[_hoveredSliceIndex], _currentFiles);
        }
        else
        {
            CancelAndClose();
        }
    }

    private void HandleSecondaryClick()
    {
        if (_activeSubmenuParent != null)
        {
            _activeSubmenuParent = null;
            RenderActiveMode();
            UpdateDescriptionPanel(null);
            return;
        }

        if (_currentPageIndex > 0)
        {
            SwitchToPage(_currentPageIndex - 1);
            return;
        }

        CancelAndClose();
    }

    private void OnSubmenuBackClick(object sender, RoutedEventArgs e)
    {
        _activeSubmenuParent = null;
        RenderActiveMode();
        UpdateDescriptionPanel(null);
    }

    private void OnCancelButtonClick(object sender, RoutedEventArgs e) => CancelAndClose();

    private void OnWheelDragOver(object sender, WpfDragEventArgs e)
    {
        if (e.Data.GetDataPresent(WpfDataFormats.FileDrop))
        {
            e.Effects = WpfDragDropEffects.Copy;
            if (_layout.Mode == WheelPresentationMode.RadialWheel && _activeSubmenuParent == null)
                UpdateHoverFromPoint(e.GetPosition(WheelCanvas));
        }
        else
        {
            e.Effects = WpfDragDropEffects.None;
        }
        e.Handled = true;
    }

    private void OnWheelDrop(object sender, WpfDragEventArgs e)
    {
        e.Handled = true;
        if (!e.Data.GetDataPresent(WpfDataFormats.FileDrop))
        {
            CancelAndClose();
            return;
        }

        if (e.Data.GetData(WpfDataFormats.FileDrop) is string[] droppedPaths && droppedPaths.Length > 0)
        {
            if (_layout.Mode == WheelPresentationMode.RadialWheel && _activeSubmenuParent == null)
            {
                UpdateHoverFromPoint(e.GetPosition(WheelCanvas));
                if (_hoveredSliceIndex >= 0 && _hoveredSliceIndex < _visiblePageSlices.Count)
                {
                    ActivateSlice(_visiblePageSlices[_hoveredSliceIndex], droppedPaths);
                    return;
                }
            }
        }

        CancelAndClose();
    }

    private static DoubleAnimation CreateAnim(double from, double to, Duration dur, IEasingFunction ease)
    {
        var anim = new DoubleAnimation(from, to, dur) { EasingFunction = ease };
        Timeline.SetDesiredFrameRate(anim, 120);
        return anim;
    }

    private static IEasingFunction FreezeEase(CubicEase ease)
    {
        ease.Freeze();
        return ease;
    }

    private static IEasingFunction FreezeBackEase(BackEase ease)
    {
        ease.Freeze();
        return ease;
    }

    private static double NormalizeAngle360(double deg)
    {
        double r = deg % 360.0;
        return r < 0 ? r + 360.0 : r;
    }
}
