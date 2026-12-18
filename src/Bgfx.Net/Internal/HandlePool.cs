using System.Diagnostics.CodeAnalysis;

namespace BgfxNet;

internal sealed class HandlePool
{
    internal static readonly HandlePool Empty = new(0, refCounted: false, "handle", previous: null);

    private const long Borrowed = 1L << 33;
    private const long Marked = 1L << 34;
    private const long Transient = 1L << 35;
    private const long TransientHeld = 1L << 36;
    private const int RefShift = 37;
    private const long RefOne = 1L << RefShift;

    private static readonly Lock s_transfer = new();

    private readonly long[] _state;
    private readonly int _capacity;
    private readonly bool _refCounted;
    private readonly string _name;
    private int _transientIssued;

    internal HandlePool(uint capacity, bool refCounted, string name, HandlePool? previous)
    {
        _state = Slots.Carry(previous?._state ?? [], (int)capacity);
        _capacity = (int)capacity;
        _refCounted = refCounted;
        _name = name;
    }

    internal ushort Resolve(ulong bits, string param)
    {
        if (!Slots.TryLive(_state, bits, out var idx, out _))
        {
            ThrowNotLive(bits, param);
        }

        return (ushort)idx;
    }

    internal bool IsLive(ulong bits) => Slots.TryLive(_state, bits, out _, out _);

    internal ushort Destroy(ulong bits, string param)
    {
        if (!TryDestroy(bits, out var idx))
        {
            ThrowNotLive(bits, param);
        }

        return idx;
    }

    // A destroy racing a create's handover to bgfx would drop bgfx's reference.
    internal static Lock.Scope EnterTransfer() => s_transfer.EnterScope();

    internal bool TryDestroy(ulong bits, out ushort idx)
    {
        using var transfer = s_transfer.EnterScope();
        idx = ushort.MaxValue;
        while (Slots.TryLive(_state, bits, out var index, out var state))
        {
            if ((state & Borrowed) != 0)
            {
                throw new InvalidOperationException(
                    $"bgfx owns this {_name}: it goes when the last frame buffer holding it is destroyed."
                );
            }

            if ((state & Transient) != 0)
            {
                throw new InvalidOperationException(
                    $"bgfx owns this transient {_name}: it frees it, and the handle lasts until the next Frame."
                );
            }

            var next =
                _refCounted && (state >>> RefShift) > 1 ? state - RefOne : Slots.Retired(state);
            if (Interlocked.CompareExchange(ref _state[index], next, state) == state)
            {
                idx = (ushort)index;
                return true;
            }
        }

        return false;
    }

    internal void Lend(ulong bits) => Transition(bits, static state => state | Borrowed);

    // bgfx drops a transient frame buffer's references on its own, which would free a texture lent to an owner unseen.
    internal void CheckLendable(ulong bits)
    {
        if (Slots.TryLive(_state, bits, out _, out var state) && (state & TransientHeld) != 0)
        {
            throw new InvalidOperationException(
                $"A transient frame buffer may still hold this {_name}, so no frame buffer can own it."
            );
        }
    }

    internal void CheckNotLent(ulong bits)
    {
        if (Slots.TryLive(_state, bits, out _, out var state) && (state & Borrowed) != 0)
        {
            throw new InvalidOperationException(
                $"A frame buffer owns this {_name}, so a transient frame buffer can't hold it."
            );
        }
    }

    internal void HoldTransient(ulong bits) =>
        Transition(bits, static state => state | TransientHeld);

    internal void RetireReleased(ulong bits) => Transition(bits, Slots.Retired);

    private void Transition(ulong bits, Func<long, long> next)
    {
        while (Slots.TryLive(_state, bits, out var idx, out var state))
        {
            if (Interlocked.CompareExchange(ref _state[idx], next(state), state) == state)
            {
                return;
            }
        }
    }

    internal ulong Register(ushort idx)
    {
        CheckIndex(idx);
        while (true)
        {
            var state = Volatile.Read(ref _state[idx]);
            var refs = _refCounted ? (state >>> RefShift) + 1 : 1;
            var next =
                (state & Borrowed) == 0
                    ? Slots.Issue(state) | (refs << RefShift)
                    : Slots.Issue(Slots.Retired(state)) | RefOne;
            if (Interlocked.CompareExchange(ref _state[idx], next, state) == state)
            {
                return Slots.Bits(idx, next);
            }
        }
    }

    internal ulong RegisterTransient(ushort idx)
    {
        CheckIndex(idx);
        while (true)
        {
            var state = Volatile.Read(ref _state[idx]);
            var next = Slots.Issue(state) | Transient | RefOne;
            if (Interlocked.CompareExchange(ref _state[idx], next, state) == state)
            {
                Volatile.Write(ref _transientIssued, 1);
                return Slots.Bits(idx, next);
            }
        }
    }

    // Only while no call can resolve a handle: a transient one lasts until the next Frame.
    internal void RetireTransients()
    {
        if (Interlocked.Exchange(ref _transientIssued, 0) == 0)
        {
            return;
        }

        for (var i = 0; i < _state.Length; i++)
        {
            var state = Volatile.Read(ref _state[i]);
            while ((state & (Slots.Issued | Transient)) == (Slots.Issued | Transient))
            {
                var seen = Interlocked.CompareExchange(ref _state[i], Slots.Retired(state), state);
                if (seen == state)
                {
                    break;
                }

                state = seen;
            }
        }
    }

    internal ulong Find(ushort idx)
    {
        if (idx == ushort.MaxValue)
        {
            return 0;
        }

        CheckIndex(idx);
        var state = Volatile.Read(ref _state[idx]);
        return (state & Slots.Issued) != 0 ? Slots.Bits(idx, state) : 0;
    }

    internal void Mark(ushort idx) => Interlocked.Or(ref _state[idx], Marked);

    internal bool IsMarked(ushort idx) => (Volatile.Read(ref _state[idx]) & Marked) != 0;

    internal void Retire() => Slots.Retire(_state);

    private void CheckIndex(ushort idx)
    {
        if (idx >= _capacity)
        {
            throw new InvalidOperationException(
                $"bgfx returned {_name} index {idx}, beyond its limit of {_capacity}."
            );
        }
    }

    [DoesNotReturn]
    private void ThrowNotLive(ulong bits, string param)
    {
        Session.CheckOpen();
        throw new ArgumentException(
            Slots.Index(bits) < 0
                ? $"The {_name} is invalid."
                : $"The {_name} was destroyed or never created.",
            param
        );
    }
}
