using System;
using System.Collections.Generic;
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
using SliceRing.Core.Execution;
using SliceRing.Native;

using MediaBrush = System.Windows.Media.Brush;

namespace SliceRing.App.UI;

public partial class ImageCompressDialog : Window
{
    private static readonly string[] FormatValues = { "same", "webp", "jpg", "png" };
    private static readonly string[] FormatLabels = { "Keep format", "WebP", "JPG", "PNG" };

    private readonly string _primaryFilePath;
    private readonly int _totalFiles;
    private readonly string? _magickPath;
    private readonly long _originalBytes;

    private int _origWidth;
    private int _origHeight;
    private bool _ready;
    private bool _showingOriginal;
    private int _encodeSeq;

    private CancellationTokenSource? _encodeCts;
    private BitmapImage? _originalBitmap;
    private BitmapImage? _compressedBitmap;

    public ImageCompressSettings ResultSettings { get; private set; } = new();
    public byte[]? LastEncodedBytes { get; private set; }

    public ImageCompressDialog(IReadOnlyList<string> filePaths, string? magickPath)
    {
        InitializeComponent();

        _primaryFilePath = filePaths[0];
        _totalFiles = filePaths.Count;
        _magickPath = magickPath;
        _originalBytes = File.Exists(_primaryFilePath) ? new FileInfo(_primaryFilePath).Length : 0;

        SourceInitialized += (_, _) =>
            WindowChromeHelper.ApplyDarkTitleBar(new WindowInteropHelper(this).Handle,
                caption: (0x08, 0x09, 0x0B), text: (0xB7, 0xBF, 0xCB), border: (0x22, 0x28, 0x31));

        FileNameText.Text = _totalFiles == 1
            ? Path.GetFileName(_primaryFilePath)
            : $"{Path.GetFileName(_primaryFilePath)} (+{_totalFiles - 1} more)";

        SourceMetaText.Text = _totalFiles == 1
            ? $"Original: {ImageCompressHelper.FormatExactKb(_originalBytes)}  •  Originals are never modified."
            : $"Previewing first of {_totalFiles} images ({ImageCompressHelper.FormatExactKb(_originalBytes)}). Same settings apply to all.";

        FormatList.ItemsSource = FormatLabels;
        FormatList.SelectedIndex = 0;

        _ready = true;
        UpdateLabels();

        Loaded += (_, _) =>
        {
            LoadOriginalPreviewBitmap();
            _ = ProbeDimensionsAndRunInitialPreviewAsync();
        };

        Closed += (_, _) => CancelPendingEncode();
    }

    private ImageCompressSettings BuildCurrentSettings() => new()
    {
        Quality = (int)Math.Round(QualitySlider.Value),
        ScalePercent = (int)Math.Round(ScaleSlider.Value),
        OutputFormat = FormatValues[Math.Clamp(FormatList.SelectedIndex, 0, FormatValues.Length - 1)],
        StripMetadata = StripMetadataCheck.IsChecked == true
    };

    private void LoadOriginalPreviewBitmap()
    {
        if (!File.Exists(_primaryFilePath)) return;
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(_primaryFilePath);
            bmp.DecodePixelWidth = 640;
            bmp.EndInit();
            bmp.Freeze();
            _originalBitmap = bmp;
            PreviewImage.Source = bmp;
            PreviewPlaceholder.Visibility = Visibility.Collapsed;
        }
        catch { }
    }

    private async Task ProbeDimensionsAndRunInitialPreviewAsync()
    {
        if (!string.IsNullOrEmpty(_magickPath) && File.Exists(_primaryFilePath))
        {
            var (w, h) = await ImageCompressHelper.ProbeDimensionsAsync(_magickPath, _primaryFilePath, CancellationToken.None);
            _origWidth = w;
            _origHeight = h;
            if (w > 0 && h > 0)
            {
                SourceMetaText.Text = _totalFiles == 1
                    ? $"Original: {ImageCompressHelper.FormatExactKb(_originalBytes)}  •  {w} × {h} px  •  Originals are never modified."
                    : $"Previewing first of {_totalFiles} images ({ImageCompressHelper.FormatExactKb(_originalBytes)}, {w} × {h} px).";
                UpdateLabels();
            }
        }

        ScheduleLiveEncode(debounceMs: 0);
    }

    private void UpdateLabels()
    {
        var cfg = BuildCurrentSettings();
        ResultSettings = cfg;

        string ext = ImageCompressHelper.ResolveOutputExtension(_primaryFilePath, cfg.OutputFormat);
        FormatPillText.Text = ext.TrimStart('.').ToUpperInvariant();

        QualityLabel.Text = ext == ".png" && cfg.Quality < 95
            ? $"Quality: {cfg.Quality}% ({ImageCompressHelper.MapQualityToPngColors(cfg.Quality)} palette colors)"
            : $"Quality: {cfg.Quality}%";

        if (_origWidth > 0 && _origHeight > 0)
        {
            int nw = Math.Max(1, (int)Math.Round(_origWidth * (cfg.ScalePercent / 100.0)));
            int nh = Math.Max(1, (int)Math.Round(_origHeight * (cfg.ScalePercent / 100.0)));
            ScaleLabel.Text = cfg.ScalePercent == 100
                ? $"Scale: 100% ({_origWidth} × {_origHeight} px)"
                : $"Scale: {cfg.ScalePercent}% ({nw} × {nh} px)";
            DimensionsText.Text = $"{nw} × {nh} px  •  Exact output size measured live";
        }
        else
        {
            ScaleLabel.Text = $"Scale: {cfg.ScalePercent}%";
        }
    }

    private void ScheduleLiveEncode(int debounceMs)
    {
        if (!_ready) return;
        UpdateLabels();

        if (string.IsNullOrEmpty(_magickPath) || !File.Exists(_primaryFilePath))
        {
            ExactSizeText.Text = "ImageMagick required";
            ExactSizeText.Foreground = (MediaBrush)FindResource("WarningBrush");
            ConfirmButton.IsEnabled = false;
            return;
        }

        var cfg = BuildCurrentSettings();
        int seq = Interlocked.Increment(ref _encodeSeq);
        CancelPendingEncode();

        var cts = new CancellationTokenSource();
        _encodeCts = cts;
        var token = cts.Token;

        SavingsText.Text = "measuring exact KB...";
        SavingsText.Foreground = (MediaBrush)FindResource("TextSubtleBrush");

        _ = Task.Run(async () =>
        {
            try
            {
                if (debounceMs > 0)
                    await Task.Delay(debounceMs, token);

                byte[] bytes = await ImageCompressHelper.EncodeToMemoryAsync(_magickPath, _primaryFilePath, cfg, token);
                if (token.IsCancellationRequested || seq != _encodeSeq) return;

                BitmapImage? decoded = TryDecodeBitmap(bytes) ?? await TryDecodeViaMagickPngAsync(_magickPath, _primaryFilePath, bytes, cfg, token);

                await Dispatcher.InvokeAsync(() =>
                {
                    if (token.IsCancellationRequested || seq != _encodeSeq) return;
                    ApplyEncodedResult(bytes, decoded, cfg);
                });
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                await Dispatcher.InvokeAsync(() =>
                {
                    if (token.IsCancellationRequested || seq != _encodeSeq) return;
                    ExactSizeText.Text = "Preview failed";
                    ExactSizeText.Foreground = (MediaBrush)FindResource("DangerTextBrush");
                    SavingsText.Text = ex.Message;
                });
            }
        }, token);
    }

    private void ApplyEncodedResult(byte[] bytes, BitmapImage? decoded, ImageCompressSettings cfg)
    {
        LastEncodedBytes = bytes;
        ResultSettings = cfg;

        if (decoded != null)
        {
            _compressedBitmap = decoded;
            if (!_showingOriginal)
            {
                PreviewImage.Source = decoded;
                PreviewPlaceholder.Visibility = Visibility.Collapsed;
            }
        }

        string exactStr = ImageCompressHelper.FormatExactKb(bytes.Length);
        ExactSizeText.Text = exactStr;

        if (_originalBytes > 0)
        {
            long diff = _originalBytes - bytes.Length;
            double pct = (diff / (double)_originalBytes) * 100.0;

            if (diff >= 0)
            {
                ExactSizeText.Foreground = (MediaBrush)FindResource("SuccessBrush");
                SavingsText.Text = $"-{pct:0.1}%  (saved {ImageCompressHelper.FormatExactKb(diff)})";
                SavingsText.Foreground = (MediaBrush)FindResource("SuccessBrush");
            }
            else
            {
                ExactSizeText.Foreground = (MediaBrush)FindResource("WarningBrush");
                SavingsText.Text = $"+{Math.Abs(pct):0.1}% larger — try WebP or JPG";
                SavingsText.Foreground = (MediaBrush)FindResource("WarningBrush");
            }
        }
        else
        {
            ExactSizeText.Foreground = (MediaBrush)FindResource("SuccessBrush");
            SavingsText.Text = string.Empty;
        }

        UpdatePreviewBadge();
        ConfirmButton.IsEnabled = true;
        ConfirmButton.Content = _totalFiles == 1
            ? $"Save ({exactStr})"
            : $"Compress {_totalFiles} images";
    }

    private void UpdatePreviewBadge()
    {
        if (_showingOriginal)
        {
            PreviewBadgeText.Text = $"Original  •  {ImageCompressHelper.FormatExactKb(_originalBytes)}";
        }
        else if (LastEncodedBytes != null)
        {
            PreviewBadgeText.Text = $"Compressed  •  {ImageCompressHelper.FormatExactKb(LastEncodedBytes.Length)}";
        }
        else
        {
            PreviewBadgeText.Text = "Compressed preview";
        }
    }

    private static BitmapImage? TryDecodeBitmap(byte[] bytes)
    {
        try
        {
            var bmp = new BitmapImage();
            using var ms = new MemoryStream(bytes);
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            // Some formats (e.g. WebP on older Windows builds without WebP codec) may not decode via WIC,
            // while the exact encoded byte size & file save still work 100% accurately via ImageMagick.
            return null;
        }
    }

    private static async Task<BitmapImage?> TryDecodeViaMagickPngAsync(
        string magickExe,
        string sourcePath,
        byte[] encodedBytes,
        ImageCompressSettings cfg,
        CancellationToken ct)
    {
        try
        {
            string ext = ImageCompressHelper.ResolveOutputExtension(sourcePath, cfg.OutputFormat);
            string inPrefix = ImageCompressHelper.ResolveMagickFormatPrefix(ext);
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = magickExe,
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add($"{inPrefix}:-");
            psi.ArgumentList.Add("-resize");
            psi.ArgumentList.Add("640x480>");
            psi.ArgumentList.Add("png:-");

            using var proc = System.Diagnostics.Process.Start(psi);
            if (proc == null) return null;

            using var reg = ct.Register(() =>
            {
                try { if (!proc.HasExited) proc.Kill(true); } catch { }
            });

            var writeTask = Task.Run(async () =>
            {
                await proc.StandardInput.BaseStream.WriteAsync(encodedBytes, ct);
                proc.StandardInput.Close();
            }, ct);

            using var ms = new MemoryStream();
            var readTask = proc.StandardOutput.BaseStream.CopyToAsync(ms, ct);
            var errTask = proc.StandardError.ReadToEndAsync(ct);

            await Task.WhenAll(writeTask, readTask, errTask);
            await proc.WaitForExitAsync(ct);

            return proc.ExitCode == 0 && ms.Length > 0 ? TryDecodeBitmap(ms.ToArray()) : null;
        }
        catch
        {
            return null;
        }
    }

    private async Task RunTargetAutoFitAsync(int targetKb)
    {
        if (string.IsNullOrEmpty(_magickPath) || !File.Exists(_primaryFilePath)) return;

        int seq = Interlocked.Increment(ref _encodeSeq);
        CancelPendingEncode();

        var cts = new CancellationTokenSource();
        _encodeCts = cts;
        var token = cts.Token;

        var baseCfg = BuildCurrentSettings();
        AutoFitButton.IsEnabled = false;
        TargetStatusText.Text = $"Searching for best quality under {targetKb} KB...";
        TargetStatusText.Foreground = (MediaBrush)FindResource("AccentBrush");

        try
        {
            var fit = await Task.Run(
                () => ImageCompressHelper.FindQualityForTargetKbAsync(_magickPath, _primaryFilePath, targetKb, baseCfg, token),
                token);

            if (token.IsCancellationRequested || seq != _encodeSeq) return;

            var finalCfg = new ImageCompressSettings
            {
                Quality = fit.Quality,
                ScalePercent = baseCfg.ScalePercent,
                OutputFormat = baseCfg.OutputFormat,
                StripMetadata = baseCfg.StripMetadata
            };

            _ready = false;
            QualitySlider.Value = fit.Quality;
            _ready = true;
            UpdateLabels();

            var decoded = TryDecodeBitmap(fit.Bytes) ?? await TryDecodeViaMagickPngAsync(_magickPath, _primaryFilePath, fit.Bytes, finalCfg, token);
            ApplyEncodedResult(fit.Bytes, decoded, finalCfg);

            if (fit.MetTarget)
            {
                TargetStatusText.Text = $"Matched {ImageCompressHelper.FormatExactKb(fit.Bytes.Length)} at Quality {fit.Quality}% (under {targetKb} KB).";
                TargetStatusText.Foreground = (MediaBrush)FindResource("SuccessBrush");
            }
            else
            {
                TargetStatusText.Text = $"Lowest at current scale is {ImageCompressHelper.FormatExactKb(fit.Bytes.Length)} (Q={fit.Quality}%). Lower Scale or pick WebP/JPG.";
                TargetStatusText.Foreground = (MediaBrush)FindResource("WarningBrush");
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            TargetStatusText.Text = $"Auto-fit failed: {ex.Message}";
            TargetStatusText.Foreground = (MediaBrush)FindResource("DangerTextBrush");
        }
        finally
        {
            AutoFitButton.IsEnabled = true;
        }
    }

    private void CancelPendingEncode()
    {
        var old = Interlocked.Exchange(ref _encodeCts, null);
        if (old != null)
        {
            try { old.Cancel(); } catch { }
            old.Dispose();
        }
    }

    private void OnFormatChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_ready) ScheduleLiveEncode(debounceMs: 20);
    }

    private void OnSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_ready) ScheduleLiveEncode(debounceMs: 110);
    }

    private void OnOptionToggled(object sender, RoutedEventArgs e)
    {
        if (_ready) ScheduleLiveEncode(debounceMs: 20);
    }

    private void OnQualityPresetClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && int.TryParse(btn.Tag?.ToString(), out int q))
        {
            QualitySlider.Value = q;
        }
    }

    private void OnAutoFitClick(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(TargetKbBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int kb) || kb < 4 || kb > 50000)
        {
            TargetStatusText.Text = "Enter a target size between 4 and 50000 KB.";
            TargetStatusText.Foreground = (MediaBrush)FindResource("DangerTextBrush");
            return;
        }
        _ = RunTargetAutoFitAsync(kb);
    }

    private void OnTargetPresetClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && int.TryParse(btn.Tag?.ToString(), out int kb))
        {
            TargetKbBox.Text = kb.ToString(CultureInfo.InvariantCulture);
            _ = RunTargetAutoFitAsync(kb);
        }
    }

    private void OnCompareDown(object sender, MouseButtonEventArgs e)
    {
        _showingOriginal = true;
        if (_originalBitmap != null)
            PreviewImage.Source = _originalBitmap;
        UpdatePreviewBadge();
    }

    private void OnCompareUp(object sender, MouseButtonEventArgs e) => RestoreCompressedPreview();

    private void OnCompareLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_showingOriginal) RestoreCompressedPreview();
    }

    private void RestoreCompressedPreview()
    {
        _showingOriginal = false;
        if (_compressedBitmap != null)
            PreviewImage.Source = _compressedBitmap;
        UpdatePreviewBadge();
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        ResultSettings = BuildCurrentSettings();
        CancelPendingEncode();
        DialogResult = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        CancelPendingEncode();
        DialogResult = false;
        Close();
    }
}
