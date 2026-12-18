using System.Diagnostics.CodeAnalysis;

namespace BgfxNet;

internal static unsafe class Transients
{
    private static ulong s_stamp;

    [ThreadStatic]
    private static int t_shared;

    internal static ulong Current => Volatile.Read(ref s_stamp);

    internal static void Begin() => Interlocked.Add(ref s_stamp, 1UL << 32);

    internal static void End() => Interlocked.Add(ref s_stamp, 1UL << 32);

    internal static void EndFrame() => Interlocked.Increment(ref s_stamp);

    internal static Shared EnterShared()
    {
        if (t_shared != 0)
        {
            t_shared++;
            return new Shared(gated: false);
        }

        FrameGate.EnterWriter();
        t_shared = 1;
        return new Shared(gated: true);
    }

    internal static bool IsCurrent(ulong stamp) =>
        stamp == Volatile.Read(ref s_stamp) && stamp != 0;

    internal static void Check(ulong stamp)
    {
        if (!IsCurrent(stamp))
        {
            ThrowStale();
        }
    }

    internal static void Write(
        ulong stamp,
        byte* data,
        uint size,
        ReadOnlySpan<byte> source,
        uint offset
    )
    {
        using var session = Session.Enter();
        using var shared = EnterShared();
        source.CopyTo(Span(stamp, data, size, offset, (uint)source.Length));
    }

    internal static void Fill<TState>(
        ulong stamp,
        byte* data,
        uint size,
        FillAction<TState> fill,
        TState state
    )
        where TState : allows ref struct
    {
        using var session = Session.Enter();
        using var shared = EnterShared();
        FillScope.Run(fill, Span(stamp, data, size, 0, size), state);
    }

    private static Span<byte> Span(ulong stamp, byte* data, uint size, uint offset, uint length)
    {
        Check(stamp);
        Limits.CheckRange(offset, length, size, nameof(offset));
        return new Span<byte>(data + offset, (int)length);
    }

    [DoesNotReturn]
    private static void ThrowStale() =>
        throw new InvalidOperationException(
            "The transient buffer belongs to a frame that has ended."
        );

    internal readonly ref struct Shared
    {
        private readonly bool _gated;

        internal Shared(bool gated) => _gated = gated;

        public void Dispose()
        {
            t_shared--;
            if (_gated)
            {
                FrameGate.ExitWriter();
            }
        }
    }
}
