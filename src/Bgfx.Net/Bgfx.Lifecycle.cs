using System.Diagnostics.CodeAnalysis;

namespace BgfxNet;

/// <summary>
/// bgfx's API. Handles carry a generation, so a destroyed or forged one throws instead of reaching bgfx; a create
/// bgfx refuses throws <see cref="BgfxRefusedException"/>.
/// </summary>
public static unsafe partial class Bgfx
{
    private static uint s_frameNumber;
    private static int s_initialized;

    /// <summary>bgfx's frame number, as the last <see cref="Frame"/> returned it.</summary>
    public static uint FrameNumber => Volatile.Read(ref s_frameNumber);

    /// <summary>
    /// Whether the calling thread is the API thread, the one that called
    /// <see cref="Init(in Init, BgfxCallback?, in BgfxNetLimits)"/>; false while bgfx is not initialized.
    /// </summary>
    public static bool IsApiThread => Threads.IsApiThread;

    /// <summary>
    /// Initializes bgfx on the calling thread, which becomes the API thread. Every pool Bgfx.Net needs is
    /// allocated here, sized from <see cref="Caps.Limits"/> and <paramref name="limits"/>; nothing allocates after.
    /// </summary>
    /// <param name="init">Initialization parameters.</param>
    /// <param name="callback">
    /// Receives bgfx's callbacks; <c>null</c> keeps bgfx's own behaviour. On browser bgfx can't call into managed
    /// code, so anything but <c>null</c> throws <see cref="PlatformNotSupportedException"/>.
    /// </param>
    /// <param name="limits">Pool sizes for host buffers and pending fences.</param>
    /// <exception cref="BgfxRefusedException">
    /// bgfx did not initialize: <see cref="BgfxRefusal.InitHeadlessSize"/> when it has no window to render to but was
    /// given a back buffer size, <see cref="BgfxRefusal.InitRendererFailed"/> when no renderer started. An exception a
    /// callback threw meanwhile is rethrown instead.
    /// </exception>
    public static void Init(
        in Init init,
        BgfxCallback? callback = null,
        in BgfxNetLimits limits = default
    )
    {
        Callbacks.CheckOutside("initialize");
        if (callback is not null && OperatingSystem.IsBrowser())
        {
            throw new PlatformNotSupportedException(
                "bgfx can't call into managed code on browser; pass a null callback."
            );
        }

        if (Interlocked.CompareExchange(ref s_initialized, 1, 0) != 0)
        {
            throw new InvalidOperationException("bgfx is already initialized.");
        }

        try
        {
            Start(init, callback, limits);
        }
        catch
        {
            Volatile.Write(ref s_initialized, 0);
            throw;
        }

        if (Callbacks.HasPending)
        {
            Shutdown();
        }
    }

    private static void Start(in Init init, BgfxCallback? callback, in BgfxNetLimits limits)
    {
        var hostBuffers = PoolSize(limits.MaxHostBuffers, nameof(BgfxNetLimits.MaxHostBuffers));
        var fences = PoolSize(limits.MaxPendingFences, nameof(BgfxNetLimits.MaxPendingFences));
        Layout.Verify();
        var native = init.ToNative();
        HostBuffers.Allocate(hostBuffers);
        native.Callback = (nint)Callbacks.Install(callback);
        if (Native.bgfx_init(&native) == 0)
        {
            var refusal = Refusals.Take("Init");
            if (refusal.Reason == BgfxRefusal.InitRendererFailed)
            {
                Threads.ReleaseRenderThread();
            }

            Callbacks.Clear();
            HostBuffers.ReleaseAll();
            Callbacks.RethrowPending();
            throw refusal;
        }

        Threads.SetApiThread();
        try
        {
            var caps = *Native.bgfx_get_caps();
            Limits.Set(caps);
            Callbacks.GrowJobClaims(caps.Limits);
            Handles.Allocate(caps.Limits);
            Encoders.Allocate((int)caps.Limits.MaxEncoders, Native.bgfx_encoder_begin(0));
            Fences.Allocate(fences);
        }
        catch
        {
            TearDown();
            Callbacks.RethrowPending();
            throw;
        }

        Transients.Begin();
        Volatile.Write(ref s_frameNumber, 0);
        Session.Open();
    }

    /// <summary>
    /// Waits for the calls other threads have in flight to return and for their encoders to end, then shuts bgfx down;
    /// calls that start meanwhile throw. Every handle and host buffer becomes invalid.
    /// </summary>
    public static void Shutdown()
    {
        CheckFrameBoundary("shut down");
        try
        {
            Session.Close();
            FrameGate.Close();
        }
        catch
        {
            Session.Reopen();
            throw;
        }

        try
        {
            Transients.End();
            TearDown();
            Callbacks.RethrowPending();
        }
        finally
        {
            Volatile.Write(ref s_initialized, 0);
        }
    }

    private static void TearDown()
    {
        Native.bgfx_shutdown();
        try
        {
            HostBuffers.ReleaseAll();
            Fences.ReleaseAll();
        }
        finally
        {
            Handles.Retire();
            Encoders.Retire();
            Limits.Clear();
            Threads.Clear();
            Callbacks.Clear();
        }
    }

    private static void CheckFrameBoundary(string action)
    {
        Threads.CheckApiThread();
        Encoders.CheckNoneOpenOnThisThread();
        FillScope.CheckOutside(action);
        Callbacks.CheckOutside(action);
    }

    private static int PoolSize(int requested, string name)
    {
        if (requested > ushort.MaxValue)
        {
            throw new ArgumentOutOfRangeException(
                name,
                requested,
                $"Must be at most {ushort.MaxValue}."
            );
        }

        if (requested < 0)
        {
            throw new ArgumentOutOfRangeException(name, requested, "Must not be negative.");
        }

        return requested > 0 ? requested : BgfxNetLimits.DefaultSize;
    }

    /// <summary>
    /// Advances to the next frame, first waiting for other threads to end their encoders and for a moment when no
    /// transient-buffer write, and no call that uses a handle, is in flight, so threads that keep writing keep it
    /// waiting; <see cref="TryBegin"/> waits
    /// until it returns, except while a transient-buffer write is in flight. Transient textures and frame buffers
    /// allocated this frame become invalid. Throws
    /// <see cref="BgfxDeviceLostException"/> once after bgfx loses the device and falls back to Noop, and rethrows the
    /// first exception a callback threw since the last call.
    /// </summary>
    /// <param name="flags">Frame flags.</param>
    /// <returns>Current frame number.</returns>
    public static uint Frame(FrameFlags flags = FrameFlags.None)
    {
        CheckFrameBoundary("advance the frame");
        FrameGate.Close();
        var frame = Native.bgfx_frame((byte)flags);
        Volatile.Write(ref s_frameNumber, frame);
        Transients.EndFrame();
        Handles.RetireTransients();
        FrameGate.Open();
        Fences.Sweep(frame);
        if (Native.bgfx_net_take_device_lost() != 0)
        {
            ThrowDeviceLost();
        }

        Callbacks.RethrowPending();
        return frame;
    }

    /// <summary>Resets the back buffer with new flags.</summary>
    /// <param name="flags">Reset flags.</param>
    public static void Reset(ResetFlags flags = ResetFlags.None)
    {
        CheckResettable();
        FlagFields.Check(flags, nameof(flags));
        Native.bgfx_reset((uint)flags, null);
    }

    /// <summary>Resets the back buffer with new flags and swap chain description.</summary>
    /// <param name="flags">Reset flags.</param>
    /// <param name="swapChain">Back buffer size, format and native window.</param>
    /// <exception cref="BgfxRefusedException">
    /// <see cref="BgfxRefusal.Incompatible"/> when <see cref="SwapChain.Depth"/> isn't a depth render target matching
    /// the swap chain; nothing is reset.
    /// </exception>
    public static void Reset(ResetFlags flags, in SwapChain swapChain)
    {
        CheckResettable();
        FlagFields.Check(flags, nameof(flags));
        var native = swapChain.ToNative();
        var depth = Handles.SwapChainDepth(new() { Idx = ushort.MaxValue });
        Refusals.Discard();
        Native.bgfx_reset((uint)flags, &native);
        Handles.RetireReleasedDepth(depth);
        Refusals.ThrowIfRefused();
    }

    private static void CheckResettable()
    {
        Threads.CheckApiThread();
        Callbacks.CheckOutside("reset");
    }

    [DoesNotReturn]
    private static void ThrowDeviceLost() => throw new BgfxDeviceLostException();
}

public unsafe partial struct Init
{
    internal readonly Native.Init ToNative()
    {
        Native.Init defaults;
        Native.bgfx_init_ctor(&defaults);
        var native = ToNative(defaults);
        FlagFields.Check(
            (SwapChainFlags)(
                native.SwapChain.Flags | (native.Reset & (uint)SwapChainFlags.MsaaMask)
            ),
            $"{nameof(Reset)} | {nameof(SwapChain)}.{nameof(SwapChain.Flags)}"
        );
        return native;
    }
}
