namespace ParadisCapture.Core.Util;

/// <summary>A visible top-level window whose title matches the picked capture item.</summary>
public readonly record struct WindowCandidate(uint ProcessId, int Width, int Height);

/// <summary>
/// Windows' capture picker hands back a capture item, not a window handle, so the process behind
/// a picked window is found by its title (and, if several windows share it, its size). Anything
/// ambiguous returns 0: recording the wrong app's sound would be worse than recording all of it.
/// </summary>
public static class WindowProcessMatcher
{
    /// <summary>Size difference (in physical pixels) still considered the same window.</summary>
    public const int SizeTolerance = 2;

    public static uint Choose(IReadOnlyList<WindowCandidate> candidates, int itemWidth, int itemHeight)
    {
        var real = candidates.Where(c => c.ProcessId != 0).ToList();
        if (real.Count == 0) return 0;

        var pids = real.Select(c => c.ProcessId).Distinct().ToList();
        if (pids.Count == 1) return pids[0];

        var sized = real
            .Where(c => Math.Abs(c.Width - itemWidth) <= SizeTolerance && Math.Abs(c.Height - itemHeight) <= SizeTolerance)
            .Select(c => c.ProcessId)
            .Distinct()
            .ToList();
        return sized.Count == 1 ? sized[0] : 0;
    }
}
