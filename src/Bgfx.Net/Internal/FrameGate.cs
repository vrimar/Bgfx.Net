namespace BgfxNet;

internal static class FrameGate
{
    private const long Encoder = 1;
    private const long Writer = 1L << 20;
    private const long WriterMask = (Writer - 1) << 20;
    private const long Call = 1L << 40;
    private const long Pending = 1L << 60;
    private const long Closed = 1L << 61;

    private static long s_state;

    internal static void Reset() => Volatile.Write(ref s_state, 0);

    internal static void Close()
    {
        Interlocked.Or(ref s_state, Pending);
        var spin = default(SpinWait);
        try
        {
            while (Interlocked.CompareExchange(ref s_state, Pending | Closed, Pending) != Pending)
            {
                spin.SpinOnce();
            }
        }
        catch
        {
            Interlocked.And(ref s_state, ~Pending);
            throw;
        }
    }

    internal static void Open() => Interlocked.And(ref s_state, ~(Pending | Closed));

    // A pending Frame still admits encoders while a transient write is in flight: the writer may be waiting on one.
    internal static bool TryEnterEncoder()
    {
        var state = Volatile.Read(ref s_state);
        while ((state & Closed) == 0 && ((state & Pending) == 0 || (state & WriterMask) != 0))
        {
            var seen = Interlocked.CompareExchange(ref s_state, state + Encoder, state);
            if (seen == state)
            {
                return true;
            }

            state = seen;
        }

        return false;
    }

    internal static void ExitEncoder() => Interlocked.Add(ref s_state, -Encoder);

    internal static void EnterWriter() => Enter(Writer);

    internal static void ExitWriter() => Interlocked.Add(ref s_state, -Writer);

    // Must span a handle's liveness check through its native call, or Frame can free the index in between.
    internal static CallScope EnterCall()
    {
        Enter(Call);
        return default;
    }

    private static void Enter(long unit)
    {
        var spin = default(SpinWait);
        while (true)
        {
            var state = Volatile.Read(ref s_state);
            if (
                (state & Closed) == 0
                && Interlocked.CompareExchange(ref s_state, state + unit, state) == state
            )
            {
                return;
            }

            spin.SpinOnce();
        }
    }

    internal readonly ref struct CallScope
    {
        public void Dispose() => Interlocked.Add(ref s_state, -Call);
    }
}
