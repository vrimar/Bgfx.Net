using System.Runtime.CompilerServices;

namespace BgfxNet;

internal struct DrainGate
{
    private const long OpenBit = 1L << 31;
    private const long CountMask = OpenBit - 1;

    private long _state;

    internal bool IsOpen => (Volatile.Read(ref _state) & OpenBit) != 0;

    internal uint Epoch => (uint)(Volatile.Read(ref _state) >> 32);

    internal void Open(uint epoch) =>
        Interlocked.Exchange(ref _state, ((long)epoch << 32) | OpenBit);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool TryEnter(uint epoch)
    {
        var state = Volatile.Read(ref _state);
        while ((uint)(state >> 32) == epoch && (state & OpenBit) != 0)
        {
            var seen = Interlocked.CompareExchange(ref _state, state + 1, state);
            if (seen == state)
            {
                return true;
            }

            state = seen;
        }

        return false;
    }

    internal void Reopen() => Interlocked.Or(ref _state, OpenBit);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Exit() => Interlocked.Decrement(ref _state);

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal void Close()
    {
        Interlocked.And(ref _state, ~OpenBit);
        var spin = default(SpinWait);
        while ((Volatile.Read(ref _state) & CountMask) != 0)
        {
            spin.SpinOnce();
        }
    }
}
