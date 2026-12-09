using System.Diagnostics;
using ParadisCapture.Core.Util;
using ParadisCapture.Interop;
using ParadisCapture.Services;
using Windows.Graphics.Capture;

namespace ParadisCapture.Capture;

/// <summary>The application behind a picked window, for app-only audio. Id 0 = unknown.</summary>
public sealed record WindowProcess(uint Id, string? Name)
{
    public static readonly WindowProcess Unknown = new(0, null);
    public bool IsKnown => Id != 0;
}

/// <summary>
/// Finds which process owns the window the user picked. The Windows picker returns only a capture
/// item (title and size), so this matches visible top-level windows by title, then by size if
/// several share the title. Store apps are hosted by ApplicationFrameHost; for those the app's own
/// process is found from the frame's child window.
/// </summary>
public static class WindowProcessFinder
{
    public static WindowProcess Find(GraphicsCaptureItem item)
    {
        try
        {
            string title = item.DisplayName ?? "";
            if (title.Length == 0) return WindowProcess.Unknown;

            uint self = (uint)Environment.ProcessId;
            var candidates = new List<WindowCandidate>();
            NativeMethods.EnumWindows((hwnd, _) =>
            {
                if (!NativeMethods.IsWindowVisible(hwnd) || IsCloaked(hwnd)) return true;
                if (GetTitle(hwnd) != title) return true;
                uint pid = ResolveStoreApp(hwnd, OwnerOf(hwnd));
                if (pid == self) return true;
                var size = FrameSize(hwnd);
                candidates.Add(new WindowCandidate(pid, size.Width, size.Height));
                return true;
            }, IntPtr.Zero);

            uint chosen = WindowProcessMatcher.Choose(candidates, item.Size.Width, item.Size.Height);
            if (chosen == 0)
            {
                Log.Info($"Couldn't tell which app owns the picked window ({candidates.Count} title match(es))");
                return WindowProcess.Unknown;
            }

            string? name = null;
            try
            {
                using var p = Process.GetProcessById((int)chosen);
                name = p.ProcessName;
            }
            catch (Exception ex)
            {
                Log.Info($"Process {chosen} name unavailable: {Log.Describe(ex)}");
            }
            Log.Info($"Picked window belongs to {name ?? "?"} (process {chosen})");
            return new WindowProcess(chosen, name);
        }
        catch (Exception ex)
        {
            Log.Warn("Finding the picked window's app failed", ex);
            return WindowProcess.Unknown;
        }
    }

    /// <summary>True if the process is still running.</summary>
    public static bool IsRunning(uint pid)
    {
        try
        {
            using var p = Process.GetProcessById((int)pid);
            return !p.HasExited;
        }
        catch
        {
            return false;
        }
    }

    private static uint OwnerOf(IntPtr hwnd)
    {
        NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
        return pid;
    }

    /// <summary>For a Store app frame, the process of the hosted app window; otherwise the window's own process.</summary>
    private static uint ResolveStoreApp(IntPtr hwnd, uint framePid)
    {
        if (!IsProcessNamed(framePid, "ApplicationFrameHost")) return framePid;
        uint appPid = 0;
        NativeMethods.EnumChildWindows(hwnd, (child, _) =>
        {
            uint pid = OwnerOf(child);
            if (pid != 0 && pid != framePid)
            {
                appPid = pid;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        // A minimised Store app has no child window: unknown, rather than the frame host's (silent) process.
        return appPid;
    }

    private static bool IsProcessNamed(uint pid, string name)
    {
        try
        {
            using var p = Process.GetProcessById((int)pid);
            return string.Equals(p.ProcessName, name, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static string GetTitle(IntPtr hwnd)
    {
        int len = NativeMethods.GetWindowTextLengthW(hwnd);
        if (len <= 0) return "";
        var buffer = new char[len + 1];
        int got = NativeMethods.GetWindowTextW(hwnd, buffer, buffer.Length);
        return new string(buffer, 0, Math.Max(0, got));
    }

    private static bool IsCloaked(IntPtr hwnd) =>
        NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0;

    private static (int Width, int Height) FrameSize(IntPtr hwnd)
    {
        if (NativeMethods.DwmGetWindowAttribute(hwnd, NativeMethods.DWMWA_EXTENDED_FRAME_BOUNDS, out NativeMethods.RECT r,
                System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.RECT>()) == 0)
        {
            return (r.Width, r.Height);
        }
        return NativeMethods.GetWindowRect(hwnd, out var wr) ? (wr.Width, wr.Height) : (0, 0);
    }
}
