using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using SliceRing.Core.Configuration;
using SliceRing.Core.Logging;

namespace SliceRing.Native;

public enum TriggerSource
{
    KeyboardHold,
    DragTrigger,
    FallbackHotkey
}

public sealed class TriggerEventArgs : EventArgs
{
    public TriggerSource Source { get; init; }
    public int CursorX { get; init; }
    public int CursorY { get; init; }
}

/// <summary>
/// Non-blocking low-level keyboard and mouse hooks + fallback global hotkey.
/// Hook callbacks stay strictly O(1) and dispatch all work asynchronously.
/// </summary>
public sealed class InputHookService : IDisposable
{
    private const int HotkeyId = 0x4653; // "FS"
    private const int DragThresholdPx = 8;

    private AppSettings _settings;
    private IntPtr _kbHook = IntPtr.Zero;
    private IntPtr _mouseHook = IntPtr.Zero;
    private IntPtr _hotkeyHwnd = IntPtr.Zero;
    private bool _hotkeyRegistered;
    private uint _registeredHotkeyMods;
    private uint _registeredHotkeyVk;
    private string _registeredHotkeyLabel = string.Empty;
    private string _activeHotkeyDisplay = string.Empty;

    // Keep delegates rooted so GC never collects them while hooked
    private readonly Win32Interop.LowLevelHookProc _kbProc;
    private readonly Win32Interop.LowLevelHookProc _mouseProc;

    // Tap-then-hold state machine
    private bool _triggerKeyDown;
    private long _triggerDownTick;
    private long _lastTapUpTick;
    private bool _triggeredDuringCurrentPress;
    private Timer? _holdTimer;
    private volatile bool _wheelOpen;

    // Drag detection state
    private bool _mouseButtonDown;
    private Win32Interop.POINT _mouseDownPoint;
    private volatile bool _isDragging;

    public event EventHandler<TriggerEventArgs>? TriggerActivated;
    public event EventHandler<TriggerEventArgs>? TriggerReleased;
    public event EventHandler? CancelRequested;
    public event EventHandler<TriggerEventArgs>? MouseClickWhileWheelOpen;

    public string ActiveHotkeyDisplay => _activeHotkeyDisplay;

    public bool IsWheelOpen
    {
        get => _wheelOpen;
        set => _wheelOpen = value;
    }

    public InputHookService(AppSettings settings)
    {
        _settings = settings;
        _kbProc = KeyboardHookCallback;
        _mouseProc = MouseHookCallback;
    }

    public void UpdateSettings(AppSettings settings)
    {
        bool hotkeyChanged = !_hotkeyRegistered ||
                             _registeredHotkeyMods != settings.FallbackHotkeyModifiers ||
                             _registeredHotkeyVk != settings.FallbackHotkeyVirtualKey ||
                             !string.Equals(_registeredHotkeyLabel, settings.FallbackHotkeyDisplay, StringComparison.OrdinalIgnoreCase);

        bool triggerKeyChanged = _settings.TriggerVirtualKey != settings.TriggerVirtualKey ||
                                 _settings.TriggerMode != settings.TriggerMode;

        _settings = settings;

        if (triggerKeyChanged)
        {
            _triggerKeyDown = false;
            _lastTapUpTick = 0;
            CancelHoldTimer();
        }

        if (_hotkeyHwnd != IntPtr.Zero && hotkeyChanged)
        {
            UnregisterFallbackHotkey();
            RegisterFallbackHotkey(_hotkeyHwnd);
        }
    }

    public void Start(IntPtr hotkeyHwnd)
    {
        _hotkeyHwnd = hotkeyHwnd;
        IntPtr moduleHandle = GetCurrentModuleHandle();

        _kbHook = Win32Interop.SetWindowsHookEx(Win32Interop.WH_KEYBOARD_LL, _kbProc, moduleHandle, 0);
        if (_kbHook == IntPtr.Zero)
            AppLogger.Instance.Error($"Failed to install WH_KEYBOARD_LL (Win32 error {Marshal.GetLastWin32Error()})");
        else
            AppLogger.Instance.Info("Installed low-level keyboard hook (WH_KEYBOARD_LL).");

        _mouseHook = Win32Interop.SetWindowsHookEx(Win32Interop.WH_MOUSE_LL, _mouseProc, moduleHandle, 0);
        if (_mouseHook == IntPtr.Zero)
            AppLogger.Instance.Error($"Failed to install WH_MOUSE_LL (Win32 error {Marshal.GetLastWin32Error()})");
        else
            AppLogger.Instance.Info("Installed low-level mouse hook (WH_MOUSE_LL).");

        RegisterFallbackHotkey(hotkeyHwnd);
    }

    public bool HandleWindowMessage(int msg, IntPtr wParam)
    {
        if (msg == Win32Interop.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            Win32Interop.GetCursorPos(out var pt);
            TriggerActivated?.Invoke(this, new TriggerEventArgs
            {
                Source = TriggerSource.FallbackHotkey,
                CursorX = pt.X,
                CursorY = pt.Y
            });
            return true;
        }
        return false;
    }

    private void RegisterFallbackHotkey(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;

        // Try user's configured hotkey first, then clean automatic fallbacks if another app owns it
        var candidates = new (uint Mods, uint Vk, string Label)[]
        {
            (_settings.FallbackHotkeyModifiers, _settings.FallbackHotkeyVirtualKey, _settings.FallbackHotkeyDisplay),
            (0x0006, 0x20, "Ctrl+Shift+Space"), // MOD_CONTROL | MOD_SHIFT
            (0x0003, 0x46, "Ctrl+Alt+F")        // MOD_CONTROL | MOD_ALT + F
        };

        const uint MOD_NOREPEAT = 0x4000;
        _registeredHotkeyMods = _settings.FallbackHotkeyModifiers;
        _registeredHotkeyVk = _settings.FallbackHotkeyVirtualKey;
        _registeredHotkeyLabel = _settings.FallbackHotkeyDisplay;

        foreach (var c in candidates)
        {
            if (Win32Interop.RegisterHotKey(hwnd, HotkeyId, c.Mods | MOD_NOREPEAT, c.Vk))
            {
                _hotkeyRegistered = true;
                _activeHotkeyDisplay = c.Label;
                AppLogger.Instance.Info($"Registered fallback hotkey ({c.Label}).");
                return;
            }
            AppLogger.Instance.Warn($"Fallback hotkey ({c.Label}) already in use by another app; trying next...");
        }

        _hotkeyRegistered = false;
        _activeHotkeyDisplay = "Unavailable";
    }

    private void UnregisterFallbackHotkey()
    {
        if (_hotkeyRegistered && _hotkeyHwnd != IntPtr.Zero)
        {
            Win32Interop.UnregisterHotKey(_hotkeyHwnd, HotkeyId);
            _hotkeyRegistered = false;
        }
    }

    private IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            int msg = wParam.ToInt32();
            var kb = Marshal.PtrToStructure<Win32Interop.KBDLLHOOKSTRUCT>(lParam);
            int vk = (int)kb.vkCode;

            bool isKeyDown = msg == Win32Interop.WM_KEYDOWN || msg == Win32Interop.WM_SYSKEYDOWN;
            bool isKeyUp = msg == Win32Interop.WM_KEYUP || msg == Win32Interop.WM_SYSKEYUP;

            // Escape cancels the open wheel immediately
            if (_wheelOpen && isKeyDown && vk == Win32Interop.VK_ESCAPE)
            {
                ThreadPool.QueueUserWorkItem(_ => CancelRequested?.Invoke(this, EventArgs.Empty));
                return new IntPtr(1);
            }

            if (vk == _settings.TriggerVirtualKey)
            {
                if (isKeyDown)
                {
                    if (!_triggerKeyDown)
                    {
                        _triggerKeyDown = true;
                        _triggerDownTick = Environment.TickCount64;
                        _triggeredDuringCurrentPress = false;

                        // Trigger B: tapping trigger key while dragging files with mouse
                        if (_settings.EnableDragTrigger && _isDragging && !_wheelOpen)
                        {
                            _triggeredDuringCurrentPress = true;
                            Win32Interop.GetCursorPos(out var pt);
                            ThreadPool.QueueUserWorkItem(_ => TriggerActivated?.Invoke(this, new TriggerEventArgs
                            {
                                Source = TriggerSource.DragTrigger,
                                CursorX = pt.X,
                                CursorY = pt.Y
                            }));
                            return new IntPtr(1);
                        }

                        // Trigger A: Tap-then-hold OR Hold-only
                        long elapsedSinceLastTap = _triggerDownTick - _lastTapUpTick;
                        bool shouldArmHold = _settings.TriggerMode == TriggerMode.HoldOnly ||
                                             (_lastTapUpTick > 0 && elapsedSinceLastTap <= _settings.TapWindowMs);

                        if (shouldArmHold && !_wheelOpen)
                        {
                            ArmHoldTimer();
                        }
                    }

                    // Suppress key-repeat spam while the wheel is open
                    if (_wheelOpen)
                        return new IntPtr(1);
                }
                else if (isKeyUp)
                {
                    bool wasTriggered = _triggeredDuringCurrentPress;
                    _triggerKeyDown = false;
                    _triggeredDuringCurrentPress = false;
                    CancelHoldTimer();

                    if (_wheelOpen)
                    {
                        _lastTapUpTick = 0;
                        Win32Interop.GetCursorPos(out var pt);
                        ThreadPool.QueueUserWorkItem(_ => TriggerReleased?.Invoke(this, new TriggerEventArgs
                        {
                            Source = TriggerSource.KeyboardHold,
                            CursorX = pt.X,
                            CursorY = pt.Y
                        }));
                        return new IntPtr(1);
                    }

                    // ALWAYS record quick tap release (unless this press already opened the wheel),
                    // so releasing early never desynchronizes the tap-then-hold window!
                    long heldMs = Environment.TickCount64 - _triggerDownTick;
                    if (!wasTriggered && heldMs <= 450)
                    {
                        _lastTapUpTick = Environment.TickCount64;
                    }
                    else
                    {
                        _lastTapUpTick = 0;
                    }
                }
            }
            else if (isKeyDown && !_wheelOpen)
            {
                // Normal typing resets tap-then-hold window so regular typing is unaffected
                _lastTapUpTick = 0;
            }
        }

        return Win32Interop.CallNextHookEx(_kbHook, nCode, wParam, lParam);
    }

    private IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            int msg = wParam.ToInt32();
            var ms = Marshal.PtrToStructure<Win32Interop.MSLLHOOKSTRUCT>(lParam);

            switch (msg)
            {
                case Win32Interop.WM_LBUTTONDOWN:
                case Win32Interop.WM_RBUTTONDOWN:
                    _mouseButtonDown = true;
                    _mouseDownPoint = ms.pt;
                    _isDragging = false;

                    // If wheel is open (e.g. via hotkey or preview), let app check if click is outside wheel
                    if (_wheelOpen)
                    {
                        var clickPt = ms.pt;
                        ThreadPool.QueueUserWorkItem(_ => MouseClickWhileWheelOpen?.Invoke(this, new TriggerEventArgs
                        {
                            Source = TriggerSource.FallbackHotkey,
                            CursorX = clickPt.X,
                            CursorY = clickPt.Y
                        }));
                    }
                    break;

                case Win32Interop.WM_MOUSEMOVE:
                    if (_mouseButtonDown && !_isDragging)
                    {
                        int dx = Math.Abs(ms.pt.X - _mouseDownPoint.X);
                        int dy = Math.Abs(ms.pt.Y - _mouseDownPoint.Y);
                        if (dx >= DragThresholdPx || dy >= DragThresholdPx)
                            _isDragging = true;
                    }
                    break;

                case Win32Interop.WM_LBUTTONUP:
                case Win32Interop.WM_RBUTTONUP:
                    _mouseButtonDown = false;
                    _isDragging = false;
                    break;
            }
        }

        return Win32Interop.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    private void ArmHoldTimer()
    {
        CancelHoldTimer();
        int delay = Math.Max(60, _settings.HoldDelayMs);
        _holdTimer = new Timer(_ =>
        {
            // Verify physical key is still held down (guards against missed KeyUp across elevated windows)
            bool stillPhysicallyDown = (Win32Interop.GetAsyncKeyState(_settings.TriggerVirtualKey) & 0x8000) != 0;
            if (!stillPhysicallyDown)
            {
                _triggerKeyDown = false;
                return;
            }

            if (_triggerKeyDown && !_wheelOpen)
            {
                _triggeredDuringCurrentPress = true;
                Win32Interop.GetCursorPos(out var pt);
                TriggerActivated?.Invoke(this, new TriggerEventArgs
                {
                    Source = TriggerSource.KeyboardHold,
                    CursorX = pt.X,
                    CursorY = pt.Y
                });
            }
        }, null, delay, Timeout.Infinite);
    }

    private void CancelHoldTimer()
    {
        var timer = Interlocked.Exchange(ref _holdTimer, null);
        timer?.Dispose();
    }

    private static IntPtr GetCurrentModuleHandle()
    {
        using var curProcess = Process.GetCurrentProcess();
        using var curModule = curProcess.MainModule;
        return Win32Interop.GetModuleHandle(curModule?.ModuleName);
    }

    public void Dispose()
    {
        CancelHoldTimer();
        UnregisterFallbackHotkey();

        if (_kbHook != IntPtr.Zero)
        {
            Win32Interop.UnhookWindowsHookEx(_kbHook);
            _kbHook = IntPtr.Zero;
        }

        if (_mouseHook != IntPtr.Zero)
        {
            Win32Interop.UnhookWindowsHookEx(_mouseHook);
            _mouseHook = IntPtr.Zero;
        }
    }
}
