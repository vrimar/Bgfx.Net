namespace BgfxNet;

public static unsafe partial class Bgfx
{
    /// <summary>Performance counters of the last frame, copied.</summary>
    public static Stats GetStats()
    {
        using var session = Session.Enter();
        return Stats.FromNative(*Native.bgfx_get_stats());
    }

    /// <summary>
    /// Copies per-view timings into <paramref name="destination"/>; returns how many were copied. Only on the API
    /// thread, since <see cref="Frame"/> frees the timings.
    /// </summary>
    public static int GetViewStats(Span<ViewStats> destination)
    {
        using var session = Session.Enter();
        Threads.CheckApiThread();
        var stats = Native.bgfx_get_stats();
        var count = Math.Min(stats->NumViewStats, destination.Length);
        new ReadOnlySpan<ViewStats>(stats->ViewStats, count).CopyTo(destination);
        return count;
    }

    /// <summary>
    /// Copies per-encoder timings into <paramref name="destination"/>; returns how many were copied. Only on the API
    /// thread, since <see cref="Frame"/> rewrites the timings.
    /// </summary>
    public static int GetEncoderStats(Span<EncoderStats> destination)
    {
        using var session = Session.Enter();
        Threads.CheckApiThread();
        var stats = Native.bgfx_get_stats();
        var count = Math.Min(stats->NumEncoders, destination.Length);
        new ReadOnlySpan<EncoderStats>(stats->EncoderStats, count).CopyTo(destination);
        return count;
    }

    /// <summary>Backend handles bgfx created or was given.</summary>
    public static InternalData GetInternalData()
    {
        using var session = Session.Enter();
        var data = Native.bgfx_get_internal_data();
        return new InternalData((nint)data->Context, (nint)data->Queue);
    }
}

/// <summary>Native backend objects, for interop with other libraries.</summary>
/// <param name="Context">Graphics device or context.</param>
/// <param name="Queue">Command queue, where the backend has one.</param>
public readonly record struct InternalData(nint Context, nint Queue);
