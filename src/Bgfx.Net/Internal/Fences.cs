namespace BgfxNet;

internal static unsafe class Fences
{
    private const long Orphaned = 1L << 33;

    private static uint* s_completion;
    private static long[] s_state = [];
    private static nint[] s_header = [];
    private static uint[] s_releaseFrame = [];
    private static FreeList s_free = FreeList.Empty;
    private static int s_orphans;

    internal static void Allocate(int capacity)
    {
        s_completion = (uint*)
            System.Runtime.InteropServices.NativeMemory.AllocZeroed((nuint)capacity, sizeof(uint));
        s_state = Slots.Carry(s_state, capacity);
        s_header = new nint[capacity];
        s_releaseFrame = new uint[capacity];
        s_free = new FreeList(capacity, "pending fences", nameof(BgfxNetLimits.MaxPendingFences));
    }

    internal static ulong AcquireRead(void* header, out uint* completion)
    {
        var idx = Issue(header, 0);
        completion = &s_completion[idx];
        var state = Slots.Issue(Volatile.Read(ref s_state[idx]));
        Volatile.Write(ref s_state[idx], state);
        return Slots.Bits(idx, state);
    }

    internal static void ReleaseAt(void* header, uint frame)
    {
        var idx = Issue(header, frame);
        Volatile.Write(ref s_state[idx], Slots.Issue(Volatile.Read(ref s_state[idx])) | Orphaned);
        Interlocked.Increment(ref s_orphans);
    }

    private static int Issue(void* header, uint frame)
    {
        var idx = s_free.Take();
        Native.bgfx_net_host_buffer_retain(header);
        s_header[idx] = (nint)header;
        s_releaseFrame[idx] = frame;
        return idx;
    }

    internal static uint Status(ulong bits) => Volatile.Read(ref s_completion[Slots.Index(bits)]);

    internal static void ReleaseOwned(ulong bits)
    {
        var idx = Slots.Index(bits);
        var owned = Slots.IssuedState(bits);
        if (Interlocked.CompareExchange(ref s_state[idx], Slots.Retired(owned), owned) == owned)
        {
            Finish(idx);
        }
    }

    internal static void Orphan(ulong bits)
    {
        var idx = Slots.Index(bits);
        var owned = Slots.IssuedState(bits);
        if (Interlocked.CompareExchange(ref s_state[idx], owned | Orphaned, owned) == owned)
        {
            Interlocked.Increment(ref s_orphans);
        }
    }

    internal static void Sweep(uint frame)
    {
        if (Volatile.Read(ref s_orphans) == 0)
        {
            return;
        }

        for (var idx = 0; idx < s_state.Length; idx++)
        {
            var state = Volatile.Read(ref s_state[idx]);
            if ((state & (Slots.Issued | Orphaned)) != (Slots.Issued | Orphaned))
            {
                continue;
            }

            var done =
                s_releaseFrame[idx] == 0
                    ? Volatile.Read(ref s_completion[idx]) != Native.ReadPending
                    : (int)(frame - s_releaseFrame[idx]) >= 0;
            if (
                done
                && Interlocked.CompareExchange(ref s_state[idx], Slots.Retired(state), state)
                    == state
            )
            {
                Interlocked.Decrement(ref s_orphans);
                Finish(idx);
            }
        }
    }

    // Only once bgfx has shut down: a pending read still writes into its block.
    internal static void ReleaseAll()
    {
        for (var idx = 0; idx < s_state.Length; idx++)
        {
            if ((s_state[idx] & Slots.Issued) != 0)
            {
                Finish(idx);
            }
        }

        Slots.Retire(s_state);
        s_orphans = 0;
        System.Runtime.InteropServices.NativeMemory.Free(s_completion);
        s_completion = null;
        s_header = [];
        s_releaseFrame = [];
        s_free = FreeList.Empty;
    }

    private static void Finish(int idx)
    {
        var header = (void*)s_header[idx];
        s_header[idx] = 0;
        s_free.Return(idx);
        Native.bgfx_net_host_buffer_release(header);
    }
}
