using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SliceRing.Core.Configuration;
using SliceRing.Core.Execution;
using SliceRing.Native;

namespace SliceRing.App.UI;

public partial class TrimDialog : Window
{
    private enum DragMode
    {
        None,
        Start,
        End,
        Window
    }

    private static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".wav", ".flac", ".m4a", ".ogg", ".aac", ".wma", ".opus"
    };

    private const double ThumbWidth = 16.0;
    private const double ThumbHalf = ThumbWidth / 2.0;

    private readonly string _filePath;
    private readonly double _durationSeconds;
    private readonly string? _ffmpegPath;
    private readonly bool _isAudio;

    private double _currentStart;
    private double _currentEnd;
    private bool _updatingFromSlider;
    private bool _previewingEnd;

    private DragMode _dragMode = DragMode.None;
    private double _dragAnchorSeconds;
    private double _dragOrigStart;
    private double _dragOrigEnd;

    private CancellationTokenSource? _previewCts;
    private double _lastRequestedPreviewSec = -1;

    // Audio playback preview state
    private MediaPlayer? _audioPlayer;
    private DispatcherTimer? _audioPlayTimer;
    private bool _isPlayingAudio;

    public string TrimStart => StartBox.Text.Trim();
    public string TrimEnd => EndBox.Text.Trim();

    public TrimDialog(string filePath, double durationSeconds, string? ffmpegPath = null)
    {
        InitializeComponent();
        _filePath = filePath;
        _durationSeconds = durationSeconds;
        _ffmpegPath = ffmpegPath ?? new BackendLocator(new SettingsStore().Load()).Resolve("ffmpeg");
        _isAudio = AudioExtensions.Contains(Path.GetExtension(filePath));

        FileNameText.Text = Path.GetFileName(filePath);

        if (_isAudio)
        {
            Title = "Trim audio";
            ConfirmButton.Content = "Trim audio";
            PreviewPlaceholderIcon.Text = "\uE8D6"; // Music note glyph
            PreviewStatusText.Text = "Rendering audio waveform...";
            PreviewFrameImage.Stretch = Stretch.Fill;
            PreviewStage.Height = 164;
            VideoPeekButtons.Visibility = Visibility.Collapsed;
            AudioPlayButton.Visibility = File.Exists(_filePath) ? Visibility.Visible : Visibility.Collapsed;
            WaveformOverlayCanvas.Visibility = Visibility.Visible;
        }

        SourceInitialized += (_, _) =>
            WindowChromeHelper.ApplyDarkTitleBar(new WindowInteropHelper(this).Handle,
                caption: (0x08, 0x09, 0x0B), text: (0xB7, 0xBF, 0xCB), border: (0x22, 0x28, 0x31));

        if (durationSeconds > 0)
        {
            _currentStart = 0;
            _currentEnd = durationSeconds;
            DurationText.Text = $"Total length {FormatTime(durationSeconds)}. Your original is never modified.";
            TotalLabel.Text = FormatTime(durationSeconds);
            StartBox.Text = FormatInputTimestamp(0);
            EndBox.Text = FormatInputTimestamp(durationSeconds);
        }
        else
        {
            DurationText.Text = "Enter start and end times. Your original is never modified.";
            RangePanel.Visibility = Visibility.Collapsed;
        }

        if (!File.Exists(_filePath) || string.IsNullOrEmpty(_ffmpegPath))
        {
            PreviewStatusText.Text = !File.Exists(_filePath)
                ? (_isAudio ? "Audio waveform ready when trimming a local file" : "Video preview ready when trimming a local file")
                : "Install FFmpeg to enable live preview";
        }

        StartBox.TextChanged += (_, _) =>
        {
            if (!_updatingFromSlider)
            {
                _previewingEnd = false;
                Validate(requestPreview: true);
            }
        };
        EndBox.TextChanged += (_, _) =>
        {
            if (!_updatingFromSlider)
            {
                _previewingEnd = true;
                Validate(requestPreview: true);
            }
        };

        Validate(requestPreview: false);

        Loaded += (_, _) =>
        {
            UpdateSliderVisuals();
            if (_isAudio)
            {
                UpdateAudioBadge();
                LoadAudioWaveformAsync();
            }
            else
            {
                RequestFramePreview(_currentStart, isEnd: false, debounceMs: 0);
            }
            StartBox.Focus();
            StartBox.SelectAll();
        };

        Closed += (_, _) =>
        {
            StopAudioPlayback();
            CancelPendingPreview();
        };
    }

    public static bool TryParseTime(string? text, out double seconds) => TimeInput.TryParseSeconds(text, out seconds);

    private static string FormatTime(double seconds) => TimeInput.FormatClock(seconds);

    private string FormatInputTimestamp(double seconds)
    {
        double clamped = Math.Max(0, seconds);
        bool useTenths = _durationSeconds > 0 && _durationSeconds <= 60.0;
        if (useTenths)
        {
            double rounded = Math.Round(clamped, 1);
            var ts = TimeSpan.FromSeconds(rounded);
            bool hasFraction = Math.Abs(rounded - Math.Truncate(rounded)) > 0.01;
            return hasFraction
                ? ts.ToString(@"hh\:mm\:ss\.f", CultureInfo.InvariantCulture)
                : ts.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);
        }

        return TimeSpan.FromSeconds(Math.Round(clamped)).ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture);
    }

    private void Validate(bool requestPreview = false)
    {
        bool okStart = TryParseTime(StartBox.Text, out double start);
        bool okEnd = TryParseTime(EndBox.Text, out double end);

        string? error = null;
        if (!okStart) error = "Start isn't a valid time. Use HH:MM:SS, MM:SS or seconds.";
        else if (!okEnd) error = "End isn't a valid time. Use HH:MM:SS, MM:SS or seconds.";
        else if (end <= start) error = "End must be after start.";
        else if (_durationSeconds > 0 && end > _durationSeconds + 0.5)
            error = $"End is past the end of the {(_isAudio ? "audio" : "video")} ({FormatTime(_durationSeconds)}).";

        MarkInvalid(StartBox, !okStart || (okEnd && end <= start));
        MarkInvalid(EndBox, !okEnd || (okStart && end <= start) || (_durationSeconds > 0 && okEnd && end > _durationSeconds + 0.5));

        ConfirmButton.IsEnabled = error == null;
        if (error != null)
        {
            ClipInfoText.Text = error;
            ClipInfoText.Foreground = (System.Windows.Media.Brush)FindResource("DangerTextBrush");
        }
        else
        {
            double kept = end - start;
            string keptText = (_durationSeconds > 0 && _durationSeconds <= 60.0 && Math.Abs(kept - Math.Round(kept)) > 0.05)
                ? $"{kept:0.0}s"
                : FormatTime(kept);
            ClipInfoText.Text = $"Keeping {keptText}";
            ClipInfoText.Foreground = (System.Windows.Media.Brush)FindResource("TextMutedBrush");

            _currentStart = Math.Clamp(start, 0, _durationSeconds > 0 ? _durationSeconds : start);
            _currentEnd = Math.Clamp(end, _currentStart, _durationSeconds > 0 ? _durationSeconds : end);
            UpdateSliderVisuals();

            if (_isAudio)
            {
                UpdateAudioBadge();
            }
            else if (requestPreview)
            {
                double target = _previewingEnd ? _currentEnd : _currentStart;
                RequestFramePreview(target, _previewingEnd, debounceMs: 90);
            }
        }
    }

    #region Audio Waveform & Playback Preview

    private void UpdateAudioBadge()
    {
        PreviewBadgeText.Text = $"Range  •  {FormatInputTimestamp(_currentStart)} – {FormatInputTimestamp(_currentEnd)}";
    }

    private void LoadAudioWaveformAsync()
    {
        if (!File.Exists(_filePath) || string.IsNullOrEmpty(_ffmpegPath))
            return;

        CancelPendingPreview();
        var cts = new CancellationTokenSource();
        _previewCts = cts;
        var token = cts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                var bytes = await RenderWaveformPngAsync(_ffmpegPath!, _filePath, token);
                if (bytes == null || bytes.Length == 0 || token.IsCancellationRequested)
                    return;

                var bmp = new BitmapImage();
                using (var ms = new MemoryStream(bytes))
                {
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = ms;
                    bmp.EndInit();
                }
                bmp.Freeze();

                await Dispatcher.InvokeAsync(() =>
                {
                    if (!token.IsCancellationRequested)
                    {
                        PreviewFrameImage.Source = bmp;
                        PreviewPlaceholder.Visibility = Visibility.Collapsed;
                        UpdateWaveformOverlay();
                    }
                });
            }
            catch (OperationCanceledException) { }
            catch
            {
                await Dispatcher.InvokeAsync(() =>
                {
                    if (!token.IsCancellationRequested)
                        PreviewStatusText.Text = "Waveform unavailable (trim still works)";
                });
            }
        }, token);
    }

    private static async Task<byte[]?> RenderWaveformPngAsync(string ffmpegExe, string audioPath, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = ffmpegExe,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        psi.ArgumentList.Add("-hide_banner");
        psi.ArgumentList.Add("-loglevel");
        psi.ArgumentList.Add("error");
        psi.ArgumentList.Add("-i");
        psi.ArgumentList.Add(audioPath);
        psi.ArgumentList.Add("-filter_complex");
        psi.ArgumentList.Add("aformat=channel_layouts=mono,showwavespic=s=560x180:colors=#2DD4BF");
        psi.ArgumentList.Add("-frames:v");
        psi.ArgumentList.Add("1");
        psi.ArgumentList.Add("-f");
        psi.ArgumentList.Add("image2pipe");
        psi.ArgumentList.Add("-vcodec");
        psi.ArgumentList.Add("png");
        psi.ArgumentList.Add("pipe:1");

        using var proc = Process.Start(psi);
        if (proc == null) return null;

        using var reg = ct.Register(() =>
        {
            try { if (!proc.HasExited) proc.Kill(true); } catch { }
        });

        using var ms = new MemoryStream();
        var copyTask = proc.StandardOutput.BaseStream.CopyToAsync(ms, ct);
        var errTask = proc.StandardError.ReadToEndAsync(ct);

        await Task.WhenAll(copyTask, errTask);
        await proc.WaitForExitAsync(ct);

        return proc.ExitCode == 0 && ms.Length > 0 ? ms.ToArray() : null;
    }

    private void UpdateWaveformOverlay()
    {
        if (!_isAudio || _durationSeconds <= 0) return;

        double w = WaveformOverlayCanvas.ActualWidth;
        double h = WaveformOverlayCanvas.ActualHeight;
        if (w <= 1 || h <= 1) return;

        double startRatio = Math.Clamp(_currentStart / _durationSeconds, 0.0, 1.0);
        double endRatio = Math.Clamp(_currentEnd / _durationSeconds, startRatio, 1.0);

        double startX = startRatio * w;
        double endX = endRatio * w;

        Canvas.SetLeft(WaveDimLeft, 0);
        WaveDimLeft.Width = Math.Max(0, startX);
        WaveDimLeft.Height = h;

        Canvas.SetLeft(WaveDimRight, endX);
        WaveDimRight.Width = Math.Max(0, w - endX);
        WaveDimRight.Height = h;

        Canvas.SetLeft(WaveStartLine, Math.Max(0, startX - 1));
        WaveStartLine.Height = h;

        Canvas.SetLeft(WaveEndLine, Math.Min(w - 2, Math.Max(0, endX - 1)));
        WaveEndLine.Height = h;

        WavePlayhead.Height = h;
    }

    private void OnWaveformOverlaySizeChanged(object sender, SizeChangedEventArgs e) => UpdateWaveformOverlay();

    private void OnAudioPlayToggleClick(object sender, RoutedEventArgs e)
    {
        if (_isPlayingAudio)
        {
            StopAudioPlayback();
            return;
        }

        if (!File.Exists(_filePath) || _durationSeconds <= 0)
            return;

        try
        {
            StopAudioPlayback();

            var player = new MediaPlayer();
            double startSec = _currentStart;
            player.MediaOpened += (_, _) =>
            {
                if (_audioPlayer != player || !_isPlayingAudio) return;
                try
                {
                    player.Position = TimeSpan.FromSeconds(startSec);
                    player.Play();
                }
                catch
                {
                    StopAudioPlayback();
                }
            };
            player.MediaFailed += (_, _) => Dispatcher.BeginInvoke(() =>
            {
                StopAudioPlayback();
                PreviewStatusText.Text = "Audio preview unavailable for this format (trim still works)";
            });
            player.MediaEnded += (_, _) => Dispatcher.BeginInvoke(StopAudioPlayback);

            _audioPlayer = player;
            _isPlayingAudio = true;
            AudioPlayButton.Content = "Stop";
            WavePlayhead.Visibility = Visibility.Visible;

            player.Open(new Uri(_filePath));

            _audioPlayTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
            _audioPlayTimer.Tick += (_, _) =>
            {
                if (_audioPlayer == null || !_isPlayingAudio) return;
                double pos = _audioPlayer.Position.TotalSeconds;
                if (pos >= _currentEnd && _audioPlayer.NaturalDuration.HasTimeSpan)
                {
                    StopAudioPlayback();
                    return;
                }

                double w = WaveformOverlayCanvas.ActualWidth;
                if (w > 1 && _durationSeconds > 0)
                {
                    Canvas.SetLeft(WavePlayhead, Math.Clamp(pos / _durationSeconds, 0, 1) * w);
                }
            };
            _audioPlayTimer.Start();
        }
        catch
        {
            StopAudioPlayback();
        }
    }

    private void StopAudioPlayback()
    {
        _isPlayingAudio = false;
        _audioPlayTimer?.Stop();
        _audioPlayTimer = null;

        if (_audioPlayer != null)
        {
            try
            {
                _audioPlayer.Stop();
                _audioPlayer.Close();
            }
            catch { }
            _audioPlayer = null;
        }

        if (AudioPlayButton != null)
            AudioPlayButton.Content = "Play selection";
        if (WavePlayhead != null)
            WavePlayhead.Visibility = Visibility.Collapsed;
    }

    #endregion

    #region Video Frame Preview

    private void RequestFramePreview(double seconds, bool isEnd, int debounceMs)
    {
        if (_isAudio) return;

        _previewingEnd = isEnd;

        double safeSec = (_durationSeconds > 0.25 && seconds >= _durationSeconds - 0.15)
            ? Math.Max(0, _durationSeconds - 0.15)
            : Math.Max(0, seconds);

        PreviewBadgeText.Text = $"{(isEnd ? "End" : "Start")} frame  •  {FormatInputTimestamp(seconds)}";

        if (!File.Exists(_filePath) || string.IsNullOrEmpty(_ffmpegPath))
            return;

        if (Math.Abs(safeSec - _lastRequestedPreviewSec) < 0.04 && PreviewFrameImage.Source != null)
            return;

        _lastRequestedPreviewSec = safeSec;
        CancelPendingPreview();

        var cts = new CancellationTokenSource();
        _previewCts = cts;
        var token = cts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                if (debounceMs > 0)
                    await Task.Delay(debounceMs, token);

                var bytes = await ExtractFrameJpegAsync(_ffmpegPath!, _filePath, safeSec, token);
                if (bytes == null || bytes.Length == 0 || token.IsCancellationRequested)
                    return;

                var bmp = new BitmapImage();
                using (var ms = new MemoryStream(bytes))
                {
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = ms;
                    bmp.EndInit();
                }
                bmp.Freeze();

                await Dispatcher.InvokeAsync(() =>
                {
                    if (!token.IsCancellationRequested)
                    {
                        PreviewFrameImage.Source = bmp;
                        PreviewPlaceholder.Visibility = Visibility.Collapsed;
                    }
                });
            }
            catch (OperationCanceledException) { }
            catch
            {
                await Dispatcher.InvokeAsync(() =>
                {
                    if (!token.IsCancellationRequested && PreviewFrameImage.Source == null)
                        PreviewStatusText.Text = "Preview unavailable for this codec";
                });
            }
        }, token);
    }

    private static async Task<byte[]?> ExtractFrameJpegAsync(string ffmpegExe, string videoPath, double seconds, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = ffmpegExe,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        psi.ArgumentList.Add("-hide_banner");
        psi.ArgumentList.Add("-loglevel");
        psi.ArgumentList.Add("error");
        psi.ArgumentList.Add("-ss");
        psi.ArgumentList.Add(seconds.ToString("0.###", CultureInfo.InvariantCulture));
        psi.ArgumentList.Add("-i");
        psi.ArgumentList.Add(videoPath);
        psi.ArgumentList.Add("-frames:v");
        psi.ArgumentList.Add("1");
        psi.ArgumentList.Add("-vf");
        psi.ArgumentList.Add("scale=520:-2:flags=fast_bilinear");
        psi.ArgumentList.Add("-q:v");
        psi.ArgumentList.Add("4");
        psi.ArgumentList.Add("-f");
        psi.ArgumentList.Add("image2pipe");
        psi.ArgumentList.Add("-vcodec");
        psi.ArgumentList.Add("mjpeg");
        psi.ArgumentList.Add("pipe:1");

        using var proc = Process.Start(psi);
        if (proc == null) return null;

        using var reg = ct.Register(() =>
        {
            try { if (!proc.HasExited) proc.Kill(true); } catch { }
        });

        using var ms = new MemoryStream();
        var copyTask = proc.StandardOutput.BaseStream.CopyToAsync(ms, ct);
        var errTask = proc.StandardError.ReadToEndAsync(ct);

        await Task.WhenAll(copyTask, errTask);
        await proc.WaitForExitAsync(ct);

        return proc.ExitCode == 0 && ms.Length > 0 ? ms.ToArray() : null;
    }

    #endregion

    private void CancelPendingPreview()
    {
        var old = Interlocked.Exchange(ref _previewCts, null);
        if (old != null)
        {
            try { old.Cancel(); } catch { }
            old.Dispose();
        }
    }

    private void MarkInvalid(System.Windows.Controls.TextBox box, bool invalid)
    {
        if (invalid) box.BorderBrush = (System.Windows.Media.Brush)FindResource("DangerTextBrush");
        else box.ClearValue(System.Windows.Controls.Control.BorderBrushProperty);
    }

    private double UsableTrackWidth => Math.Max(1.0, RangeTrackCanvas.ActualWidth - ThumbWidth);

    private double SecondsToTrackX(double seconds)
    {
        if (_durationSeconds <= 0) return ThumbHalf;
        double ratio = Math.Clamp(seconds / _durationSeconds, 0.0, 1.0);
        return ThumbHalf + (ratio * UsableTrackWidth);
    }

    private double TrackXToSeconds(double x)
    {
        if (_durationSeconds <= 0) return 0;
        double ratio = Math.Clamp((x - ThumbHalf) / UsableTrackWidth, 0.0, 1.0);
        double raw = ratio * _durationSeconds;
        return _durationSeconds <= 60.0 ? Math.Round(raw, 1) : Math.Round(raw);
    }

    private double MinimumGapSeconds => _durationSeconds <= 60.0
        ? Math.Min(0.2, _durationSeconds * 0.05)
        : 1.0;

    private void UpdateSliderVisuals()
    {
        if (_durationSeconds <= 0 || RangeTrackCanvas.ActualWidth <= ThumbWidth) return;

        double trackW = UsableTrackWidth;
        TrackRail.Width = trackW;
        Canvas.SetLeft(TrackRail, ThumbHalf);

        double startX = SecondsToTrackX(_currentStart);
        double endX = SecondsToTrackX(_currentEnd);

        Canvas.SetLeft(RangeFillBar, startX);
        RangeFillBar.Width = Math.Max(4.0, endX - startX);

        Canvas.SetLeft(StartThumb, startX - ThumbHalf);
        Canvas.SetLeft(EndThumb, endX - ThumbHalf);

        if (_isAudio)
            UpdateWaveformOverlay();
    }

    private void ApplySliderTimes(double newStart, double newEnd, bool previewEnd)
    {
        if (_isPlayingAudio)
            StopAudioPlayback();

        _currentStart = Math.Clamp(newStart, 0, _durationSeconds);
        _currentEnd = Math.Clamp(newEnd, _currentStart, _durationSeconds);

        _updatingFromSlider = true;
        try
        {
            StartBox.Text = FormatInputTimestamp(_currentStart);
            EndBox.Text = FormatInputTimestamp(_currentEnd);
        }
        finally
        {
            _updatingFromSlider = false;
        }

        Validate(requestPreview: false);
        if (!_isAudio)
            RequestFramePreview(previewEnd ? _currentEnd : _currentStart, isEnd: previewEnd, debounceMs: 55);
    }

    private void OnPeekStartClick(object sender, RoutedEventArgs e) =>
        RequestFramePreview(_currentStart, isEnd: false, debounceMs: 0);

    private void OnPeekEndClick(object sender, RoutedEventArgs e) =>
        RequestFramePreview(_currentEnd, isEnd: true, debounceMs: 0);

    private void OnTrackSizeChanged(object sender, SizeChangedEventArgs e) => UpdateSliderVisuals();

    private void OnTrackMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_durationSeconds <= 0) return;

        var pt = e.GetPosition(RangeTrackCanvas);
        double startX = SecondsToTrackX(_currentStart);
        double endX = SecondsToTrackX(_currentEnd);

        double distStart = Math.Abs(pt.X - startX);
        double distEnd = Math.Abs(pt.X - endX);

        if (e.OriginalSource == StartThumb || (distStart <= 14 && distStart <= distEnd))
        {
            _dragMode = DragMode.Start;
            if (!_isAudio) RequestFramePreview(_currentStart, isEnd: false, debounceMs: 0);
        }
        else if (e.OriginalSource == EndThumb || distEnd <= 14)
        {
            _dragMode = DragMode.End;
            if (!_isAudio) RequestFramePreview(_currentEnd, isEnd: true, debounceMs: 0);
        }
        else if (pt.X > startX + 10 && pt.X < endX - 10)
        {
            _dragMode = DragMode.Window;
            _dragAnchorSeconds = TrackXToSeconds(pt.X);
            _dragOrigStart = _currentStart;
            _dragOrigEnd = _currentEnd;
        }
        else
        {
            double clickedSec = TrackXToSeconds(pt.X);
            if (distStart <= distEnd)
            {
                _dragMode = DragMode.Start;
                ApplySliderTimes(Math.Min(clickedSec, _currentEnd - MinimumGapSeconds), _currentEnd, previewEnd: false);
            }
            else
            {
                _dragMode = DragMode.End;
                ApplySliderTimes(_currentStart, Math.Max(clickedSec, _currentStart + MinimumGapSeconds), previewEnd: true);
            }
        }

        RangeTrackCanvas.CaptureMouse();
        e.Handled = true;
    }

    private void OnTrackMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_dragMode == DragMode.None || _durationSeconds <= 0) return;

        var pt = e.GetPosition(RangeTrackCanvas);
        double sec = TrackXToSeconds(pt.X);
        double minGap = MinimumGapSeconds;

        switch (_dragMode)
        {
            case DragMode.Start:
                ApplySliderTimes(Math.Clamp(sec, 0, Math.Max(0, _currentEnd - minGap)), _currentEnd, previewEnd: false);
                break;

            case DragMode.End:
                ApplySliderTimes(_currentStart, Math.Clamp(sec, Math.Min(_durationSeconds, _currentStart + minGap), _durationSeconds), previewEnd: true);
                break;

            case DragMode.Window:
                double span = _dragOrigEnd - _dragOrigStart;
                double delta = sec - _dragAnchorSeconds;
                double shiftedStart = Math.Clamp(_dragOrigStart + delta, 0, Math.Max(0, _durationSeconds - span));
                ApplySliderTimes(shiftedStart, shiftedStart + span, previewEnd: false);
                break;
        }
    }

    private void OnTrackMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragMode != DragMode.None)
        {
            bool wasEnd = _dragMode == DragMode.End;
            _dragMode = DragMode.None;
            RangeTrackCanvas.ReleaseMouseCapture();
            if (!_isAudio)
                RequestFramePreview(wasEnd ? _currentEnd : _currentStart, isEnd: wasEnd, debounceMs: 0);
            e.Handled = true;
        }
    }

    private void OnTrackLostCapture(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _dragMode = DragMode.None;
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        StopAudioPlayback();
        CancelPendingPreview();
        DialogResult = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        StopAudioPlayback();
        CancelPendingPreview();
        DialogResult = false;
        Close();
    }
}
