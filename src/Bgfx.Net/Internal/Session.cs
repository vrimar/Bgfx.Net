using System.Diagnostics.CodeAnalysis;

namespace BgfxNet;

internal static class Session
{
    private static DrainGate s_gate;

    internal static bool IsOpen => s_gate.IsOpen;

    internal static bool IsOpenUnlocked => Callbacks.IsInside || IsOpen;

    internal static void CheckOpen()
    {
        if (!IsOpen)
        {
            ThrowClosed();
        }
    }

    internal static void CheckOpenUnlocked()
    {
        if (!IsOpenUnlocked)
        {
            ThrowClosed();
        }
    }

    [DoesNotReturn]
    internal static void ThrowClosed() =>
        throw new InvalidOperationException("bgfx is not initialized.");

    internal static Call Enter()
    {
        Callbacks.CheckOutside("be called");
        Threads.CheckOffRenderThread();
        if (!TryOpen(out var call))
        {
            ThrowClosed();
        }

        return call;
    }

    internal static Call EnterUnlocked()
    {
        // Callbacks run only while bgfx is up, during Init and Shutdown too, so they need no session.
        if (Callbacks.IsInside)
        {
            return default;
        }

        if (!TryOpen(out var call))
        {
            ThrowClosed();
        }

        return call;
    }

    internal static bool TryEnter(out Call call)
    {
        call = default;
        return !Callbacks.IsInside && !Threads.IsSeparateRenderThread && TryOpen(out call);
    }

    private static bool TryOpen(out Call call)
    {
        var open = s_gate.TryEnter(0);
        call = new Call(counted: open);
        return open;
    }

    internal static void Open() => s_gate.Open(0);

    internal static void Close() => s_gate.Close();

    internal static void Reopen() => s_gate.Reopen();

    internal readonly ref struct Call
    {
        private readonly bool _counted;

        internal Call(bool counted) => _counted = counted;

        public void Dispose()
        {
            if (_counted)
            {
                s_gate.Exit();
            }
        }
    }
}
