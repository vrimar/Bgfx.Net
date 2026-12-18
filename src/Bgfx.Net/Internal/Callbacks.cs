using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;

namespace BgfxNet;

internal static unsafe class Callbacks
{
    private const uint DefaultJobClaims = 1u << 16;

    private static BgfxCallback? s_callback;
    private static ExceptionDispatchInfo? s_pending;
    private static DrainGate s_job;
    private static long s_jobRan;
    private static ulong[] s_jobClaims = [];

    [ThreadStatic]
    private static int t_depth;

    internal static void* Install(BgfxCallback? callback)
    {
        s_callback = callback;
        s_jobClaims = callback?.HandlesParallelFor == true ? new ulong[DefaultJobClaims / 64] : [];
        if (callback is null)
        {
            return Native.bgfx_net_callbacks(null);
        }

        var table = new Native.Callbacks
        {
            Fatal = (void*)(delegate* unmanaged<byte*, ushort, int, byte*, void>)&OnFatal,
            Trace = (void*)(delegate* unmanaged<byte*, ushort, byte*, uint, void>)&OnTrace,
            ProfilerBegin = (void*)
                (delegate* unmanaged<byte*, uint, byte*, ushort, byte, void>)&OnProfilerBegin,
            ProfilerEnd = (void*)(delegate* unmanaged<void>)&OnProfilerEnd,
            CacheReadSize = (void*)(delegate* unmanaged<ulong, uint>)&OnCacheReadSize,
            CacheRead = (void*)(delegate* unmanaged<ulong, void*, uint, byte>)&OnCacheRead,
            CacheWrite = (void*)(delegate* unmanaged<ulong, void*, uint, void>)&OnCacheWrite,
            ScreenShot = (void*)
                (delegate* unmanaged<byte*, uint, uint, uint, int, void*, uint, byte, void>)
                    &OnScreenShot,
            CaptureBegin = (void*)
                (delegate* unmanaged<uint, uint, uint, int, byte, void>)&OnCaptureBegin,
            CaptureEnd = (void*)(delegate* unmanaged<void>)&OnCaptureEnd,
            CaptureFrame = (void*)(delegate* unmanaged<void*, uint, void>)&OnCaptureFrame,
            ParallelFor = callback.HandlesParallelFor
                ? (void*)(delegate* unmanaged<uint, uint, void*, void*, void>)&OnParallelFor
                : null,
        };
        return Native.bgfx_net_callbacks(&table);
    }

    internal static void Clear()
    {
        Native.bgfx_net_callbacks(null);
        s_callback = null;
    }

    internal static bool HasPending => Volatile.Read(ref s_pending) != null;

    internal static void RethrowPending() => Interlocked.Exchange(ref s_pending, null)?.Throw();

    internal static bool IsInside => t_depth != 0;

    internal static void CheckOutside(string action)
    {
        if (IsInside)
        {
            throw new InvalidOperationException(
                $"bgfx can't {action} inside a BgfxCallback method."
            );
        }
    }

    internal static void GrowJobClaims(in CapsLimits limits)
    {
        var capacity = Math.Max(
            Math.Max(limits.MaxDrawCalls, limits.MaxTextureSize),
            Math.Max(limits.MaxShaders, 64u)
        );
        if (s_jobClaims.Length != 0 && capacity > (uint)s_jobClaims.Length * 64)
        {
            s_jobClaims = new ulong[(capacity + 63) / 64];
        }
    }

    internal static bool TryEnterJob(uint token) => s_job.TryEnter(token);

    internal static bool TryClaimJob(uint begin, uint end)
    {
        for (var i = begin; i < end; )
        {
            var first = (int)(i % 64);
            var bits = (int)Math.Min(64u - (uint)first, end - i);
            var mask = (bits == 64 ? ulong.MaxValue : (1UL << bits) - 1) << first;
            if ((Interlocked.Or(ref s_jobClaims[i / 64], mask) & mask) != 0)
            {
                return false;
            }

            i += (uint)bits;
        }

        Interlocked.Add(ref s_jobRan, end - begin);
        return true;
    }

    internal static void ExitJob() => s_job.Exit();

    private static void Capture(Exception e) =>
        Interlocked.CompareExchange(ref s_pending, ExceptionDispatchInfo.Capture(e), null);

    private static ReadOnlySpan<byte> Text(byte* p) =>
        p == null ? default : MemoryMarshal.CreateReadOnlySpanFromNullTerminated(p);

    [UnmanagedCallersOnly]
    private static void OnFatal(byte* filePath, ushort line, int code, byte* message)
    {
        t_depth++;
        try
        {
            s_callback?.Fatal(Text(filePath), line, (Fatal)code, Text(message));
        }
        catch (Exception e)
        {
            Capture(e);
        }
        finally
        {
            t_depth--;
        }
    }

    [UnmanagedCallersOnly]
    private static void OnTrace(byte* filePath, ushort line, byte* text, uint length)
    {
        t_depth++;
        try
        {
            s_callback?.Trace(Text(filePath), line, new ReadOnlySpan<byte>(text, (int)length));
        }
        catch (Exception e)
        {
            Capture(e);
        }
        finally
        {
            t_depth--;
        }
    }

    [UnmanagedCallersOnly]
    private static void OnProfilerBegin(
        byte* name,
        uint abgr,
        byte* filePath,
        ushort line,
        byte literal
    )
    {
        t_depth++;
        try
        {
            s_callback?.ProfilerBegin(Text(name), abgr, Text(filePath), line, literal != 0);
        }
        catch (Exception e)
        {
            Capture(e);
        }
        finally
        {
            t_depth--;
        }
    }

    [UnmanagedCallersOnly]
    private static void OnProfilerEnd()
    {
        t_depth++;
        try
        {
            s_callback?.ProfilerEnd();
        }
        catch (Exception e)
        {
            Capture(e);
        }
        finally
        {
            t_depth--;
        }
    }

    [UnmanagedCallersOnly]
    private static uint OnCacheReadSize(ulong id)
    {
        t_depth++;
        try
        {
            return s_callback?.CacheReadSize(id) ?? 0;
        }
        catch (Exception e)
        {
            Capture(e);
            return 0;
        }
        finally
        {
            t_depth--;
        }
    }

    [UnmanagedCallersOnly]
    private static byte OnCacheRead(ulong id, void* data, uint size)
    {
        t_depth++;
        try
        {
            return (byte)(
                s_callback?.CacheRead(id, new Span<byte>(data, (int)size)) == true ? 1 : 0
            );
        }
        catch (Exception e)
        {
            Capture(e);
            return 0;
        }
        finally
        {
            t_depth--;
        }
    }

    [UnmanagedCallersOnly]
    private static void OnCacheWrite(ulong id, void* data, uint size)
    {
        t_depth++;
        try
        {
            s_callback?.CacheWrite(id, new ReadOnlySpan<byte>(data, (int)size));
        }
        catch (Exception e)
        {
            Capture(e);
        }
        finally
        {
            t_depth--;
        }
    }

    [UnmanagedCallersOnly]
    private static void OnScreenShot(
        byte* filePath,
        uint width,
        uint height,
        uint pitch,
        int format,
        void* data,
        uint size,
        byte yflip
    )
    {
        t_depth++;
        try
        {
            s_callback?.ScreenShot(
                Text(filePath),
                width,
                height,
                pitch,
                (TextureFormat)format,
                new ReadOnlySpan<byte>(data, (int)size),
                yflip != 0
            );
        }
        catch (Exception e)
        {
            Capture(e);
        }
        finally
        {
            t_depth--;
        }
    }

    [UnmanagedCallersOnly]
    private static void OnCaptureBegin(uint width, uint height, uint pitch, int format, byte yflip)
    {
        t_depth++;
        try
        {
            s_callback?.CaptureBegin(width, height, pitch, (TextureFormat)format, yflip != 0);
        }
        catch (Exception e)
        {
            Capture(e);
        }
        finally
        {
            t_depth--;
        }
    }

    [UnmanagedCallersOnly]
    private static void OnCaptureEnd()
    {
        t_depth++;
        try
        {
            s_callback?.CaptureEnd();
        }
        catch (Exception e)
        {
            Capture(e);
        }
        finally
        {
            t_depth--;
        }
    }

    [UnmanagedCallersOnly]
    private static void OnCaptureFrame(void* data, uint size)
    {
        t_depth++;
        try
        {
            s_callback?.CaptureFrame(new ReadOnlySpan<byte>(data, (int)size));
        }
        catch (Exception e)
        {
            Capture(e);
        }
        finally
        {
            t_depth--;
        }
    }

    [UnmanagedCallersOnly]
    private static void OnParallelFor(uint count, uint grain, void* fn, void* userData)
    {
        if (count > (uint)s_jobClaims.Length * 64)
        {
            ((delegate* unmanaged[Cdecl]<uint, uint, void*, void>)fn)(0, count, userData);
            return;
        }

        var token = s_job.Epoch + 1;
        Volatile.Write(ref s_jobRan, 0);
        Array.Clear(s_jobClaims, 0, (int)((count + 63) / 64));
        s_job.Open(token);
        Exception? failure = null;
        t_depth++;
        try
        {
            s_callback!.ParallelFor(count, grain, new ParallelJob(fn, userData, count, token));
        }
        catch (Exception e)
        {
            failure = e;
        }
        finally
        {
            t_depth--;
        }

        s_job.Close();
        var ran = Volatile.Read(ref s_jobRan);
        if (ran == 0)
        {
            ((delegate* unmanaged[Cdecl]<uint, uint, void*, void>)fn)(0, count, userData);
        }
        else if (ran != count)
        {
            Environment.FailFast(
                $"A ParallelFor override ran {ran} of the {count} elements of bgfx's job, which needs each run exactly once.",
                failure
            );
        }

        if (failure is not null)
        {
            Capture(failure);
        }
    }
}
