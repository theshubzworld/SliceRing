using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using SliceRing.Core.Execution;
using SliceRing.Native;

namespace SliceRing.App.UI;

public partial class PartitionDialog : Window
{
    private readonly double _durationSeconds;
    private bool _ready;

    public PartitionSettings ResultSettings { get; private set; } = new() { ChunkDurationSeconds = 10, OverlapSeconds = 0 };

    public PartitionDialog(string filePath, double durationSeconds)
    {
        InitializeComponent();
        _durationSeconds = durationSeconds;
        FileNameText.Text = Path.GetFileName(filePath);
        DurationText.Text = durationSeconds > 0
            ? $"Total length {TimeInput.FormatClock(durationSeconds)}. Originals are never modified."
            : "Choose chunk duration. Originals are never modified.";

        SourceInitialized += (_, _) =>
            WindowChromeHelper.ApplyDarkTitleBar(new WindowInteropHelper(this).Handle,
                caption: (0x08, 0x09, 0x0B), text: (0xB7, 0xBF, 0xCB), border: (0x22, 0x28, 0x31));

        ModeCombo.ItemsSource = new[]
        {
            "Fixed length (seconds per clip)",
            "Split into N equal parts"
        };
        ModeCombo.SelectedIndex = 0;

        _ready = true;
        Recalculate();

        Loaded += (_, _) =>
        {
            ValueBox.Focus();
            ValueBox.SelectAll();
        };
    }

    private void OnInputChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready) return;
        bool equalParts = ModeCombo.SelectedIndex == 1;
        ValueLabel.Text = equalParts ? "Number of equal parts" : "Seconds per clip";
        if (equalParts && ValueBox.Text == "10") ValueBox.Text = "4";
        else if (!equalParts && ValueBox.Text == "4") ValueBox.Text = "10";
        Recalculate();
    }

    private void OnTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_ready) Recalculate();
    }

    private void Recalculate()
    {
        bool equalParts = ModeCombo.SelectedIndex == 1;
        bool okVal = double.TryParse(ValueBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double val) && val > 0;
        bool okOv = double.TryParse(OverlapBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double ov) && ov >= 0;

        if (!okVal || !okOv)
        {
            SetError("Enter positive numbers (e.g. 10 for seconds, 0 or 1 for overlap).");
            return;
        }

        double chunkSec;
        if (equalParts)
        {
            int parts = (int)Math.Round(val);
            if (parts < 2 || parts > 200)
            {
                SetError("Choose between 2 and 200 equal parts.");
                return;
            }
            if (_durationSeconds <= 0.2)
            {
                SetError("Could not read file duration for equal-parts mode. Use fixed seconds instead.");
                return;
            }
            chunkSec = Math.Round(_durationSeconds / parts, 2);
        }
        else
        {
            if (val < 0.5)
            {
                SetError("Minimum clip length is 0.5 seconds.");
                return;
            }
            chunkSec = val;
        }

        if (ov >= chunkSec * 0.75)
        {
            SetError($"Overlap must be less than {chunkSec * 0.75:0.#}s.");
            return;
        }

        ResultSettings = new PartitionSettings
        {
            ChunkDurationSeconds = chunkSec,
            OverlapSeconds = ov
        };

        ConfirmButton.IsEnabled = true;
        SummaryText.Foreground = (System.Windows.Media.Brush)FindResource("TextMutedBrush");

        if (_durationSeconds > 0)
        {
            var ranges = MediaWorkflowHelper.ComputePartitionRanges(_durationSeconds, chunkSec, ov);
            string ovText = ov > 0 ? $" with {ov:0.#}s overlap" : string.Empty;
            SummaryText.Text = $"Will create {ranges.Count} clip(s) of ~{chunkSec:0.#}s each{ovText}.";
        }
        else
        {
            SummaryText.Text = $"Will partition into {chunkSec:0.#}s clips.";
        }
    }

    private void SetError(string msg)
    {
        ConfirmButton.IsEnabled = false;
        SummaryText.Text = msg;
        SummaryText.Foreground = (System.Windows.Media.Brush)FindResource("DangerTextBrush");
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
