using System.Diagnostics.CodeAnalysis;

namespace BgfxNet;

internal static class Threads
{
    private static int s_apiThread;
    private static int s_renderThread;

    internal static bool IsApiThread =>
        Environment.CurrentManagedThreadId == Volatile.Read(ref s_apiThread);

    internal static void SetApiThread() =>
        Volatile.Write(ref s_apiThread, Environment.CurrentManagedThreadId);

    internal static void Clear()
    {
        Interlocked.CompareExchange(ref s_renderThread, 0, Volatile.Read(ref s_apiThread));
        Volatile.Write(ref s_apiThread, 0);
    }

    internal static void ReleaseRenderThread() =>
        Interlocked.CompareExchange(ref s_renderThread, 0, Environment.CurrentManagedThreadId);

    internal static void CheckRenderThread()
    {
        Callbacks.CheckOutside("render a frame");
        if (
            Session.IsOpen
            && Environment.CurrentManagedThreadId != Volatile.Read(ref s_renderThread)
        )
        {
            throw new InvalidOperationException(
                "After Init, RenderFrame runs only on the thread that called it before Init; bgfx renders on its own thread when none did."
            );
        }
    }

    internal static RenderFrame LatchRenderThread(RenderFrame result)
    {
        if (result == RenderFrame.NoContext)
        {
            Volatile.Write(ref s_renderThread, Environment.CurrentManagedThreadId);
        }

        return result;
    }

    internal static bool IsSeparateRenderThread
    {
        get
        {
            var current = Environment.CurrentManagedThreadId;
            return current == Volatile.Read(ref s_renderThread)
                && current != Volatile.Read(ref s_apiThread);
        }
    }

    internal static void CheckOffRenderThread()
    {
        if (IsSeparateRenderThread && Session.IsOpen)
        {
            throw new InvalidOperationException(
                "This bgfx call can't run on the render thread: Frame holds bgfx's locks while it waits for RenderFrame."
            );
        }
    }

    internal static void CheckApiThread()
    {
        if (Environment.CurrentManagedThreadId != Volatile.Read(ref s_apiThread))
        {
            Throw();
        }

        Callbacks.CheckOutside("be called");
    }

    [DoesNotReturn]
    private static void Throw()
    {
        Session.CheckOpen();
        throw new InvalidOperationException(
            "This bgfx call is only allowed on the thread that called Bgfx.Init."
        );
    }
}
