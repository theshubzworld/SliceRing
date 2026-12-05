using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using SliceRing.App.Themes;
using SliceRing.Core.Design;
using SliceRing.Core.Execution;
using SliceRing.Native;

using MediaBrush = System.Windows.Media.Brush;

namespace SliceRing.App.UI;

public partial class ToastWindow : Window
{
    private enum ToastKind { Working, Info, Done, Cancelled, Failed }

    private readonly DispatcherTimer _autoCloseTimer;
    private string? _batchId;
    private string? _primaryOutputPath;
    private bool _spinning;
    private int _dismissToken;

    public event Action<string>? CancelRequested;
    public event Action<string>? DeleteLastResultRequested;

    public ToastWindow()
    {
        InitializeComponent();

        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            MonitorDpiHelper.ApplyNonActivatingStyle(hwnd);
        };

        _autoCloseTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(7) };
        _autoCloseTimer.Tick += (_, _) =>
        {
            DismissAnimated();
        };
    }

    public void ShowBatchProgress(JobBatch batch)
    {
        _autoCloseTimer.Stop();
        _batchId = batch.BatchId;
        _primaryOutputPath = null;

        TitleText.Text = $"SliceRing — {batch.ActionLabel}";
        MessageText.Text = $"{batch.StatusMessage} ({batch.ProgressPercent:0}%)";

        ApplyState(ToastKind.Working, batch.ProgressPercent);
        ProgressPanel.Visibility = Visibility.Visible;
        ActionButtonsPanel.Visibility = Visibility.Collapsed;

        Present();
    }

    public void ShowBatchCompleted(JobBatch batch)
    {
        _batchId = batch.BatchId;
        _primaryOutputPath = batch.OutputPaths.FirstOrDefault();

        ProgressPanel.Visibility = Visibility.Collapsed;

        if (batch.Status == JobStatus.Completed)
        {
            TitleText.Text = $"Done — {batch.ActionLabel}";
            MessageText.Text = _primaryOutputPath != null
                ? $"{Path.GetFileName(_primaryOutputPath)}" + (batch.OutputPaths.Count > 1 ? $" (+{batch.OutputPaths.Count - 1} more)" : "")
                : batch.StatusMessage;
            ApplyState(ToastKind.Done);

            bool hasOutput = !string.IsNullOrEmpty(_primaryOutputPath);
            OpenFileButton.Visibility = hasOutput ? Visibility.Visible : Visibility.Collapsed;
            ShowFolderButton.Visibility = hasOutput ? Visibility.Visible : Visibility.Collapsed;
            DeleteLastButton.Visibility = hasOutput ? Visibility.Visible : Visibility.Collapsed;
            ActionButtonsPanel.Visibility = hasOutput ? Visibility.Visible : Visibility.Collapsed;
        }
        else if (batch.Status == JobStatus.Cancelled)
        {
            TitleText.Text = $"Cancelled — {batch.ActionLabel}";
            MessageText.Text = "Job was cancelled. Originals are untouched.";
            ApplyState(ToastKind.Cancelled);
            ActionButtonsPanel.Visibility = Visibility.Collapsed;
        }
        else
        {
            TitleText.Text = $"Failed — {batch.ActionLabel}";
            MessageText.Text = batch.ErrorMessage ?? batch.StatusMessage;
            ApplyState(ToastKind.Failed);
            ActionButtonsPanel.Visibility = Visibility.Collapsed;
        }

        Present();

        _autoCloseTimer.Stop();
        _autoCloseTimer.Interval = batch.Status == JobStatus.Failed
            ? TimeSpan.FromSeconds(10)
            : TimeSpan.FromSeconds(8);
        _autoCloseTimer.Start();
    }

    public void ShowInfo(string title, string message)
    {
        _batchId = null;
        _primaryOutputPath = null;
        TitleText.Text = title;
        MessageText.Text = message;
        ApplyState(ToastKind.Info);
        ProgressPanel.Visibility = Visibility.Collapsed;
        ActionButtonsPanel.Visibility = Visibility.Collapsed;

        Present();

        _autoCloseTimer.Stop();
        _autoCloseTimer.Interval = TimeSpan.FromSeconds(4);
        _autoCloseTimer.Start();
    }

    /// <summary>
    /// Sets the status edge, ring and glyph. Colour is only ever used for status:
    /// teal = working/info, green = done, amber = cancelled, red = failed.
    /// </summary>
    private void ApplyState(ToastKind kind, double progressPercent = 0)
    {
        MediaBrush brush = kind switch
        {
            ToastKind.Done => (MediaBrush)FindResource("SuccessBrush"),
            ToastKind.Cancelled => (MediaBrush)FindResource("WarningBrush"),
            ToastKind.Failed => (MediaBrush)FindResource("DangerTextBrush"),
            _ => (MediaBrush)FindResource("AccentBrush")
        };

        StateBar.Background = brush;
        RingArc.Stroke = brush;
        BadgeGlyph.Foreground = brush;
        BadgeGlyph.Text = kind switch
        {
            ToastKind.Done => "",       // check
            ToastKind.Cancelled => "",  // warning
            ToastKind.Failed => "",     // error
            ToastKind.Info => "",       // info
            _ => string.Empty
        };

        if (kind == ToastKind.Working)
        {
            if (progressPercent <= 0.1)
            {
                // Unknown progress: a quarter ring that spins.
                RingArc.Data = WheelGeometry.Arc(17, 17, 15, -90, 0);
                StartSpin();
            }
            else
            {
                StopSpin();
                double sweep = Math.Clamp(progressPercent, 1.0, 99.9) / 100.0 * 360.0;
                RingArc.Data = WheelGeometry.Arc(17, 17, 15, -90, -90 + sweep);
            }
        }
        else
        {
            StopSpin();
            RingArc.Data = WheelGeometry.Arc(17, 17, 15, -90, 269.9);   // complete ring
        }
    }

    private void StartSpin()
    {
        if (_spinning || !Motion.Enabled) return;
        _spinning = true;
        var spin = new DoubleAnimation(0, 360, new Duration(TimeSpan.FromMilliseconds(MotionSpec.SpinMs))) { RepeatBehavior = RepeatBehavior.Forever };
        RingSpin.BeginAnimation(RotateTransform.AngleProperty, spin);
    }

    private void StopSpin()
    {
        if (!_spinning) { RingSpin.Angle = 0; return; }
        _spinning = false;
        RingSpin.BeginAnimation(RotateTransform.AngleProperty, null);
        RingSpin.Angle = 0;
    }

    /// <summary>Positions the card and, if it was hidden, fades and slides it up into place.</summary>
    private void Present()
    {
        _dismissToken++;                       // cancels a dismiss that is still fading out
        bool wasHidden = !IsVisible;
        CardBorder.BeginAnimation(OpacityProperty, null);
        CardShift.BeginAnimation(TranslateTransform.YProperty, null);

        if (wasHidden && Motion.Enabled)
        {
            CardBorder.Opacity = 0;
            CardShift.Y = 14;
        }
        else
        {
            CardBorder.Opacity = 1;
            CardShift.Y = 0;
        }

        PositionBottomRight();
        if (wasHidden)
        {
            Show();
            if (Motion.Enabled)
            {
                CardBorder.BeginAnimation(OpacityProperty, Motion.To(0, 1, MotionSpec.SlowMs));
                CardShift.BeginAnimation(TranslateTransform.YProperty, Motion.To(14, 0, MotionSpec.SlowMs));
            }
        }
    }

    /// <summary>Quick fade and slight drop, then hide. A new toast arriving mid-exit cancels it (see <see cref="_dismissToken"/>).</summary>
    private void DismissAnimated()
    {
        _autoCloseTimer.Stop();
        if (!IsVisible) return;
        if (!Motion.Enabled)
        {
            Hide();
            return;
        }

        int token = ++_dismissToken;
        var fade = Motion.To(CardBorder.Opacity, 0, MotionSpec.FastMs, Motion.EaseIn);
        fade.Completed += (_, _) =>
        {
            if (token == _dismissToken) Hide();
        };
        CardBorder.BeginAnimation(OpacityProperty, fade);
        CardShift.BeginAnimation(TranslateTransform.YProperty, Motion.To(CardShift.Y, 8, MotionSpec.FastMs, Motion.EaseIn));
    }

    private void PositionBottomRight()
    {
        var workArea = SystemParameters.WorkArea;
        UpdateLayout();
        Left = workArea.Right - Width - 14;
        Top = workArea.Bottom - ActualHeight - 14;
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => DismissAnimated();

    private void OnCancelJobClick(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_batchId))
            CancelRequested?.Invoke(_batchId);
    }

    private void OnOpenFileClick(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_primaryOutputPath) && (File.Exists(_primaryOutputPath) || Directory.Exists(_primaryOutputPath)))
        {
            Process.Start(new ProcessStartInfo(_primaryOutputPath) { UseShellExecute = true });
        }
        DismissAnimated();
    }

    private void OnShowFolderClick(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_primaryOutputPath))
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{_primaryOutputPath}\"") { UseShellExecute = true });
        }
        DismissAnimated();
    }

    private void OnDeleteLastClick(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_batchId))
            DeleteLastResultRequested?.Invoke(_batchId);
        DismissAnimated();
    }
}
