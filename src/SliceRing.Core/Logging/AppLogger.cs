using System;
using System.IO;
using System.Text;
using SliceRing.Core.Configuration;

namespace SliceRing.Core.Logging;

public enum LogLevel
{
    Debug,
    Info,
    Warn,
    Error
}

/// <summary>
/// Thread-safe local file logger with simple size-based rotation.
/// </summary>
public sealed class AppLogger
{
    private static readonly Lazy<AppLogger> _instance = new(() => new AppLogger(SliceRingPaths.LogFilePath));
    public static AppLogger Instance => _instance.Value;

    private readonly string _logPath;
    private readonly object _lock = new();
    private const long MaxLogBytes = 5 * 1024 * 1024; // 5 MB

    public event Action<string>? OnLogWritten;

    public AppLogger(string logPath)
    {
        _logPath = logPath;
        var dir = Path.GetDirectoryName(_logPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
    }

    public void Debug(string message) => Write(LogLevel.Debug, message);
    public void Info(string message) => Write(LogLevel.Info, message);
    public void Warn(string message) => Write(LogLevel.Warn, message);
    public void Error(string message, Exception? ex = null) =>
        Write(LogLevel.Error, ex is null ? message : $"{message} | {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");

    public void Write(LogLevel level, string message)
    {
        var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [{level.ToString().ToUpperInvariant(),-5}] {message}";
        lock (_lock)
        {
            try
            {
                RotateIfNeeded();
                File.AppendAllText(_logPath, line + Environment.NewLine, Encoding.UTF8);
            }
            catch
            {
                // Never crash the app due to logging IO errors.
            }
        }

        OnLogWritten?.Invoke(line);
    }

    private void RotateIfNeeded()
    {
        if (!File.Exists(_logPath)) return;
        var info = new FileInfo(_logPath);
        if (info.Length < MaxLogBytes) return;

        var backup = _logPath + ".1";
        if (File.Exists(backup))
            File.Delete(backup);
        File.Move(_logPath, backup);
    }
}
