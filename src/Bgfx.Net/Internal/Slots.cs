using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace BgfxNet;

internal static class Slots
{
    internal const long GenerationMask = 0xffff_ffff;
    internal const long Issued = 1L << 32;

    internal static int Index(ulong bits) => (int)(uint)bits - 1;

    internal static uint Generation(ulong bits) => (uint)(bits >> 32);

    internal static ulong Bits(int idx, long state) =>
        ((ulong)(state & GenerationMask) << 32) | (uint)(idx + 1);

    internal static long IssuedState(ulong bits) => Generation(bits) | Issued;

    internal static bool Names(long state, ulong bits) =>
        (state & (GenerationMask | Issued)) == IssuedState(bits);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool TryLive(long[] states, ulong bits, out int idx, out long state)
    {
        idx = Index(bits);
        if ((uint)idx >= (uint)states.Length)
        {
            state = 0;
            return false;
        }

        state = Volatile.Read(ref states[idx]);
        return Names(state, bits);
    }

    internal static long Issue(long state) => (state & GenerationMask) | Issued;

    internal static long Retired(long state) => (state + 1) & GenerationMask;

    internal static long[] Carry(long[] previous, int capacity)
    {
        // Slots past this session's capacity keep their generations for a later, larger session.
        var state = new long[Math.Max(capacity, previous.Length)];
        for (var i = 0; i < state.Length; i++)
        {
            state[i] =
                i >= previous.Length ? 1
                : (previous[i] & Issued) != 0 ? Retired(previous[i])
                : previous[i] & GenerationMask;
        }

        return state;
    }

    internal static void Retire(long[] state)
    {
        for (var i = 0; i < state.Length; i++)
        {
            state[i] = Retired(state[i]);
        }
    }
}

internal sealed class FreeList
{
    internal static readonly FreeList Empty = new(0, "", "");

    private readonly Lock _lock = new();
    private readonly int[] _free;
    private readonly string _items;
    private readonly string _limit;
    private int _count;

    internal FreeList(int capacity, string items, string limit)
    {
        _free = new int[capacity];
        for (var i = 0; i < capacity; i++)
        {
            _free[i] = capacity - 1 - i;
        }

        _count = capacity;
        _items = items;
        _limit = limit;
    }

    internal int Take()
    {
        lock (_lock)
        {
            if (_count == 0)
            {
                ThrowExhausted();
            }

            return _free[--_count];
        }
    }

    internal void Return(int idx)
    {
        lock (_lock)
        {
            _free[_count++] = idx;
        }
    }

    [DoesNotReturn]
    private void ThrowExhausted()
    {
        Session.CheckOpenUnlocked();
        throw new BgfxPoolExhaustedException(
            _limit,
            $"All {_free.Length} {_items} are in use; raise BgfxNetLimits.{_limit}."
        );
    }
}
