namespace BgfxNet;

/// <summary>
/// Receives bgfx's callbacks. Every method defaults to bgfx's own behaviour; override what you need. Spans are
/// valid only during the call. An exception thrown here is rethrown by the next <see cref="Bgfx.Frame"/>,
/// <see cref="Bgfx.Init(in Init, BgfxCallback?, in BgfxNetLimits)"/> or <see cref="Bgfx.Shutdown"/>.
/// Calls that take bgfx's locks (creating, updating, destroying or querying resources, reading stats, setting view
/// state, beginning an encoder) throw when made from these methods, since bgfx may hold those locks; so do
/// <see cref="Bgfx.Frame"/>, <see cref="Bgfx.Shutdown"/> and <see cref="Bgfx.Reset(ResetFlags)"/>. Reading caps
/// and the renderer type, <see cref="Bgfx.IsTextureValid"/>, <see cref="Bgfx.IsVideoCodecValid"/> and creating or
/// destroying host buffers work, during <see cref="Bgfx.Init(in Init, BgfxCallback?, in BgfxNetLimits)"/> and
/// <see cref="Bgfx.Shutdown"/> too.
/// </summary>
public unsafe class BgfxCallback
{
    /// <summary>
    /// A fatal error. After this returns the process aborts, unless <paramref name="code"/> is
    /// <see cref="BgfxNet.Fatal.DebugCheck"/>, or <see cref="BgfxNet.Fatal.DeviceLost"/>, which the next
    /// <see cref="Bgfx.Frame"/> reports as <see cref="BgfxDeviceLostException"/>.
    /// </summary>
    public virtual void Fatal(
        ReadOnlySpan<byte> filePath,
        ushort line,
        Fatal code,
        ReadOnlySpan<byte> message
    )
    {
        Span<byte> pathStack = stackalloc byte[Utf8Buffer.StackBytes];
        using var path = Utf8Buffer.Terminate(filePath, pathStack);
        Span<byte> textStack = stackalloc byte[Utf8Buffer.StackBytes];
        using var text = Utf8Buffer.Terminate(message, textStack);
        fixed (byte* p = path)
        fixed (byte* t = text)
        {
            Native.bgfx_net_default_fatal(p, line, (int)code, t);
        }
    }

    /// <summary>A debug message, UTF-8, already formatted.</summary>
    public virtual void Trace(ReadOnlySpan<byte> filePath, ushort line, ReadOnlySpan<byte> message)
    {
        Span<byte> pathStack = stackalloc byte[Utf8Buffer.StackBytes];
        using var path = Utf8Buffer.Terminate(filePath, pathStack);
        Span<byte> textStack = stackalloc byte[Utf8Buffer.StackBytes];
        using var text = Utf8Buffer.Terminate(message, textStack);
        fixed (byte* p = path)
        fixed (byte* t = text)
        {
            Native.bgfx_net_default_trace(p, line, t);
        }
    }

    /// <summary>A profiler scope begins.</summary>
    public virtual void ProfilerBegin(
        ReadOnlySpan<byte> name,
        uint abgr,
        ReadOnlySpan<byte> filePath,
        ushort line,
        bool literal
    ) { }

    /// <summary>The innermost profiler scope ends.</summary>
    public virtual void ProfilerEnd() { }

    /// <summary>Size of the cached item <paramref name="id"/>, or 0 when there is none.</summary>
    public virtual uint CacheReadSize(ulong id) => 0;

    /// <summary>Fills <paramref name="data"/> with cached item <paramref name="id"/>; returns false on a miss.</summary>
    public virtual bool CacheRead(ulong id, Span<byte> data) => false;

    /// <summary>Stores <paramref name="data"/> as cached item <paramref name="id"/>.</summary>
    public virtual void CacheWrite(ulong id, ReadOnlySpan<byte> data) { }

    /// <summary>A screenshot; by default written next to <paramref name="filePath"/> as TGA.</summary>
    public virtual void ScreenShot(
        ReadOnlySpan<byte> filePath,
        uint width,
        uint height,
        uint pitch,
        TextureFormat format,
        ReadOnlySpan<byte> data,
        bool yflip
    )
    {
        Span<byte> stack = stackalloc byte[Utf8Buffer.StackBytes];
        using var path = Utf8Buffer.Terminate(filePath, stack);
        fixed (byte* p = path)
        fixed (byte* d = data)
        {
            Native.bgfx_net_default_screen_shot(
                p,
                width,
                height,
                pitch,
                (int)format,
                d,
                (uint)data.Length,
                (byte)(yflip ? 1 : 0)
            );
        }
    }

    /// <summary>Video capture begins.</summary>
    public virtual void CaptureBegin(
        uint width,
        uint height,
        uint pitch,
        TextureFormat format,
        bool yflip
    ) { }

    /// <summary>Video capture ends.</summary>
    public virtual void CaptureEnd() { }

    /// <summary>One captured frame.</summary>
    public virtual void CaptureFrame(ReadOnlySpan<byte> data) { }

    /// <summary>Whether <see cref="ParallelFor"/> replaces bgfx's own job splitting. Default false.</summary>
    public virtual bool HandlesParallelFor => false;

    /// <summary>
    /// Runs <paramref name="job"/> over [0, <paramref name="count"/>) in ranges of at most <paramref name="grain"/>,
    /// possibly on other threads, running every element exactly once, and returns once every range has run. When no
    /// range runs, Bgfx.Net runs the whole job itself; when only part of it runs, even before a throw, the process
    /// fails fast, and a range overlapping one already run throws from <see cref="ParallelJob.Run"/>. Used only when
    /// <see cref="HandlesParallelFor"/> is true.
    /// </summary>
    public virtual void ParallelFor(uint count, uint grain, ParallelJob job) => job.Run(0, count);
}

/// <summary>Work bgfx hands to <see cref="BgfxCallback.ParallelFor"/>; usable only until that call returns.</summary>
public readonly unsafe struct ParallelJob
{
    private readonly void* _fn;
    private readonly void* _userData;
    private readonly uint _count;
    private readonly uint _token;

    internal ParallelJob(void* fn, void* userData, uint count, uint token)
    {
        _fn = fn;
        _userData = userData;
        _count = count;
        _token = token;
    }

    /// <summary>
    /// Runs the range [<paramref name="begin"/>, <paramref name="end"/>), which must lie within the job's
    /// [0, count) and overlap no range already run; an overlapping range throws without running.
    /// </summary>
    public void Run(uint begin, uint end)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(begin, end);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(end, _count);
        if (!Callbacks.TryEnterJob(_token))
        {
            throw new InvalidOperationException("This job's ParallelFor call has returned.");
        }

        try
        {
            if (!Callbacks.TryClaimJob(begin, end))
            {
                throw new InvalidOperationException(
                    $"The range [{begin}, {end}) overlaps one this job already ran; each element runs exactly once."
                );
            }

            ((delegate* unmanaged[Cdecl]<uint, uint, void*, void>)_fn)(begin, end, _userData);
        }
        finally
        {
            Callbacks.ExitJob();
        }
    }
}
