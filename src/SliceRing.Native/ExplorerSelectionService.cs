using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using SliceRing.Core.Logging;

namespace SliceRing.Native;

public sealed class SelectionContext
{
    public IReadOnlyList<string> SelectedPaths { get; init; } = Array.Empty<string>();
    public string? ActiveFolderPath { get; init; }
    public string ForegroundProcessName { get; init; } = string.Empty;
    public string ForegroundWindowClass { get; init; } = string.Empty;
    public bool IsExplorerOrDesktop { get; init; }
}

/// <summary>
/// Queries File Explorer and Windows Desktop selected files via official Shell COM APIs
/// (IShellWindows, IShellBrowser for Win11 visible active-tab resolution, and SWC_DESKTOP).
/// </summary>
public sealed class ExplorerSelectionService
{
    private static readonly Guid CLSID_ShellWindows = new("9BA05972-F6A8-11CF-A442-00A0C90A8F39");
    private static readonly Guid SID_STopLevelBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837");
    private static readonly Guid IID_IShellBrowser = new("000214E2-0000-0000-C000-000000000046");

    private const int CSIDL_DESKTOP = 0x0000;
    private const int SWC_DESKTOP = 0x00000008;
    private const int SWFO_NEEDDISPATCH = 0x00000001;

    public bool IsExplorerOrDesktopForeground()
    {
        var fgHwnd = GetRootForegroundWindow();
        if (fgHwnd == IntPtr.Zero) return false;
        var cls = Win32Interop.GetWindowClassName(fgHwnd);
        return IsExplorerClass(cls) || IsDesktopClass(fgHwnd, cls);
    }

    public SelectionContext GetCurrentSelection()
    {
        var fgHwnd = GetRootForegroundWindow();
        var cls = Win32Interop.GetWindowClassName(fgHwnd);
        var procName = GetProcessName(fgHwnd);

        bool isExplorer = IsExplorerClass(cls);
        bool isDesktop = !isExplorer && IsDesktopClass(fgHwnd, cls);

        if (!isExplorer && !isDesktop)
        {
            return new SelectionContext
            {
                ForegroundProcessName = procName,
                ForegroundWindowClass = cls,
                IsExplorerOrDesktop = false
            };
        }

        // Retry once quickly if Explorer Shell COM is momentarily busy (e.g., mid-click RPC_E_CALL_REJECTED)
        for (int attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                if (isDesktop)
                {
                    var (paths, folder) = GetDesktopSelectedPaths();
                    return new SelectionContext
                    {
                        SelectedPaths = paths,
                        ActiveFolderPath = folder ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                        ForegroundProcessName = procName,
                        ForegroundWindowClass = cls,
                        IsExplorerOrDesktop = true
                    };
                }
                else
                {
                    var (paths, folder) = GetExplorerWindowSelectedPaths(fgHwnd);
                    return new SelectionContext
                    {
                        SelectedPaths = paths,
                        ActiveFolderPath = folder,
                        ForegroundProcessName = procName,
                        ForegroundWindowClass = cls,
                        IsExplorerOrDesktop = true
                    };
                }
            }
            catch (COMException) when (attempt == 0)
            {
                Thread.Sleep(15);
            }
            catch (Exception ex)
            {
                AppLogger.Instance.Error("ExplorerSelectionService failed to query Shell COM selection", ex);
                break;
            }
        }

        return new SelectionContext
        {
            ForegroundProcessName = procName,
            ForegroundWindowClass = cls,
            IsExplorerOrDesktop = true
        };
    }

    private static IntPtr GetRootForegroundWindow()
    {
        var hwnd = Win32Interop.GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return IntPtr.Zero;
        var root = Win32Interop.GetAncestor(hwnd, Win32Interop.GA_ROOT);
        return root != IntPtr.Zero ? root : hwnd;
    }

    private static bool IsExplorerClass(string cls) =>
        cls.Equals("CabinetWClass", StringComparison.OrdinalIgnoreCase) ||
        cls.Equals("ExploreWClass", StringComparison.OrdinalIgnoreCase);

    private static bool IsDesktopClass(IntPtr hwnd, string cls)
    {
        if (cls.Equals("Progman", StringComparison.OrdinalIgnoreCase))
            return true;

        if (cls.Equals("WorkerW", StringComparison.OrdinalIgnoreCase))
        {
            var defView = Win32Interop.FindWindowEx(hwnd, IntPtr.Zero, "SHELLDLL_DefView", null);
            return defView != IntPtr.Zero;
        }

        return false;
    }

    private static string GetProcessName(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return string.Empty;
        try
        {
            Win32Interop.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0) return string.Empty;
            using var proc = Process.GetProcessById((int)pid);
            return proc.ProcessName;
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// Finds the currently VISIBLE ShellTabWindowClass child in Windows 11 multi-tab Explorer.
    /// </summary>
    private static IntPtr FindVisibleExplorerTabHwnd(IntPtr explorerHwnd)
    {
        IntPtr visibleTab = IntPtr.Zero;
        IntPtr child = IntPtr.Zero;

        while (true)
        {
            child = Win32Interop.FindWindowEx(explorerHwnd, child, "ShellTabWindowClass", null);
            if (child == IntPtr.Zero) break;

            if (Win32Interop.IsWindowVisible(child))
            {
                visibleTab = child;
                break;
            }
        }

        return visibleTab;
    }

    private static (List<string> Paths, string? Folder) GetExplorerWindowSelectedPaths(IntPtr foregroundHwnd)
    {
        var paths = new List<string>();
        string? activeFolder = null;

        IntPtr activeTabHwnd = FindVisibleExplorerTabHwnd(foregroundHwnd);

        var shellType = Type.GetTypeFromProgID("Shell.Application");
        if (shellType == null) return (paths, activeFolder);

        dynamic? shell = Activator.CreateInstance(shellType);
        if (shell == null) return (paths, activeFolder);

        try
        {
            dynamic windows = shell.Windows();
            int count = windows.Count;

            object? exactMatch = null;
            object? fallbackMatch = null;

            for (int i = 0; i < count; i++)
            {
                dynamic? win = null;
                try
                {
                    win = windows.Item(i);
                    if (win == null) continue;

                    long winHwnd = (long)win.HWND;
                    if (new IntPtr(winHwnd) != foregroundHwnd)
                        continue;

                    fallbackMatch ??= win;

                    if (activeTabHwnd != IntPtr.Zero)
                    {
                        var tabHwnd = TryGetShellBrowserWindow(win);
                        if (tabHwnd == activeTabHwnd)
                        {
                            exactMatch = win;
                            break;
                        }
                    }
                    else
                    {
                        exactMatch = win;
                        break;
                    }
                }
                catch
                {
                    // Skip busy or non-Explorer shell windows
                }
            }

            var chosen = exactMatch ?? fallbackMatch;
            if (chosen != null)
            {
                ExtractItemsFromShellWindow(chosen, paths, out activeFolder);
            }
        }
        finally
        {
            if (Marshal.IsComObject(shell))
                Marshal.ReleaseComObject(shell);
        }

        return (paths, activeFolder);
    }

    private static (List<string> Paths, string? Folder) GetDesktopSelectedPaths()
    {
        var paths = new List<string>();
        string? activeFolder = null;

        var shellWindowsType = Type.GetTypeFromCLSID(CLSID_ShellWindows);
        if (shellWindowsType == null) return (paths, activeFolder);

        object? shellWindowsObj = Activator.CreateInstance(shellWindowsType);
        if (shellWindowsObj is not IShellWindows shellWindows)
            return (paths, activeFolder);

        try
        {
            object loc = CSIDL_DESKTOP;
            object empty = Type.Missing;
            var dispatch = shellWindows.FindWindowSW(ref loc, ref empty, SWC_DESKTOP, out _, SWFO_NEEDDISPATCH);
            if (dispatch != null)
            {
                ExtractItemsFromShellWindow(dispatch, paths, out activeFolder);
            }
        }
        finally
        {
            if (Marshal.IsComObject(shellWindowsObj))
                Marshal.ReleaseComObject(shellWindowsObj);
        }

        return (paths, activeFolder);
    }

    private static void ExtractItemsFromShellWindow(dynamic shellWindow, List<string> paths, out string? activeFolder)
    {
        activeFolder = null;
        try
        {
            dynamic? doc = shellWindow.Document;
            if (doc == null) return;

            try
            {
                dynamic? folder = doc.Folder;
                if (folder != null)
                {
                    dynamic? self = folder.Self;
                    if (self != null)
                        activeFolder = (string?)self.Path;
                }
            }
            catch { }

            dynamic? selected = doc.SelectedItems();
            if (selected == null) return;

            int count = selected.Count;
            for (int i = 0; i < count; i++)
            {
                try
                {
                    dynamic? item = selected.Item(i);
                    string? path = item?.Path;
                    if (!string.IsNullOrWhiteSpace(path) && (File.Exists(path) || Directory.Exists(path)))
                    {
                        paths.Add(path);
                    }
                }
                catch { }
            }
        }
        catch (Exception ex)
        {
            AppLogger.Instance.Debug($"ExtractItemsFromShellWindow: {ex.Message}");
        }
    }

    private static IntPtr TryGetShellBrowserWindow(object shellWindow)
    {
        try
        {
            if (shellWindow is IServiceProvider sp)
            {
                Guid sid = SID_STopLevelBrowser;
                Guid iid = IID_IShellBrowser;
                int hr = sp.QueryService(ref sid, ref iid, out object? browserObj);
                if (hr == 0 && browserObj is IShellBrowser browser)
                {
                    if (browser.GetWindow(out IntPtr hwnd) == 0)
                        return hwnd;
                }
            }
        }
        catch { }
        return IntPtr.Zero;
    }

    #region Shell COM Interfaces

    [ComImport]
    [Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85")]
    [InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface IShellWindows
    {
        int Count { get; }
        [return: MarshalAs(UnmanagedType.IDispatch)]
        object Item([In, MarshalAs(UnmanagedType.Struct)] object index);
        [return: MarshalAs(UnmanagedType.IUnknown)]
        object _NewEnum();
        void Register([In, MarshalAs(UnmanagedType.IDispatch)] object pid, [In] int hwnd, [In] int swClass, out int plCookie);
        void RegisterPending([In] int lThreadId, [In, MarshalAs(UnmanagedType.Struct)] ref object pvarloc, [In, MarshalAs(UnmanagedType.Struct)] ref object pvarlocRoot, [In] int swClass, out int plCookie);
        void Revoke([In] int lCookie);
        void OnNavigate([In] int lCookie, [In, MarshalAs(UnmanagedType.Struct)] ref object pvarloc);
        void OnActivated([In] int lCookie, [In] bool fActive);
        [return: MarshalAs(UnmanagedType.IDispatch)]
        object? FindWindowSW(
            [In, MarshalAs(UnmanagedType.Struct)] ref object pvarloc,
            [In, MarshalAs(UnmanagedType.Struct)] ref object pvarlocRoot,
            [In] int swClass,
            out int pHWND,
            [In] int swfwOptions);
    }

    [ComImport]
    [Guid("6D5140C1-7436-11CE-8034-00AA006009FA")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IServiceProvider
    {
        [PreserveSig]
        int QueryService(ref Guid guidService, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object? ppvObject);
    }

    [ComImport]
    [Guid("000214E2-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellBrowser
    {
        [PreserveSig]
        int GetWindow(out IntPtr phwnd);
        [PreserveSig]
        int ContextSensitiveHelp(bool fEnterMode);
    }

    #endregion
}
