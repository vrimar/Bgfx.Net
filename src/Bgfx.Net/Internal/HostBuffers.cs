using System.Diagnostics.CodeAnalysis;

namespace BgfxNet;

internal static unsafe class HostBuffers
{
    private static long[] s_state = [];
    private static Slot[] s_slots = [];
    private static FreeList s_free = FreeList.Empty;

    internal enum Use
    {
        Any,
        Copy,
        Reference,
        Write,
        Read,
    }

    internal static void Allocate(int capacity)
    {
        var state = Slots.Carry(s_state, capacity);
        var free = new FreeList(capacity, "host buffers", nameof(BgfxNetLimits.MaxHostBuffers));
        var slots = new Slot[capacity];
        for (var i = 0; i < capacity; i++)
        {
            slots[i] = new Slot(state, i, free);
        }

        s_state = state;
        s_free = free;
        s_slots = slots;
    }

    internal static HostBuffer Create(uint size)
    {
        Limits.CheckSize(size, nameof(size));
        var free = s_free;
        var idx = free.Take();
        var header = Native.bgfx_net_host_buffer_alloc(size);
        if (header == null)
        {
            free.Return(idx);
            throw new OutOfMemoryException($"Could not allocate a {size}-byte host buffer.");
        }

        var slot = s_slots[idx];
        using (slot.Gate.EnterScope())
        {
            slot.Header = (nint)header;
            slot.Data = (nint)Native.bgfx_net_host_buffer_data(header);
            slot.Size = size;
            slot.Fence = 0;
            slot.Read = ReadStatus.None;
            slot.State = Slots.Issue(slot.State);
            return new HostBuffer(Slots.Bits(idx, slot.State));
        }
    }

    internal static void Destroy(HostBuffer buffer)
    {
        using var scope = Enter(buffer, nameof(buffer), Use.Any);
        if (scope.Slot.Fills != 0)
        {
            throw new InvalidOperationException(
                "A host buffer can't be destroyed while it is being filled."
            );
        }

        Release(scope.Slot);
    }

    internal static bool TryDestroy(HostBuffer buffer)
    {
        if (!TryEnter(buffer, out var scope))
        {
            return false;
        }

        using (scope)
        {
            Retire(scope.Slot);
            if (scope.Slot.Fills != 0)
            {
                scope.Slot.FreeAfterFill = true;
            }
            else
            {
                Free(scope.Slot);
            }

            return true;
        }
    }

    internal static bool IsLive(HostBuffer buffer)
    {
        if (!Session.IsOpenUnlocked || !TryEnter(buffer, out var scope))
        {
            return false;
        }

        scope.Dispose();
        return true;
    }

    internal static uint Size(HostBuffer buffer)
    {
        using var scope = Enter(buffer, nameof(buffer), Use.Any);
        return scope.Size;
    }

    internal static ReadStatus Status(HostBuffer buffer)
    {
        using var scope = Enter(buffer, nameof(buffer), Use.Any);
        return Poll(scope.Slot);
    }

    internal static void Write(HostBuffer buffer, ReadOnlySpan<byte> data, uint offset)
    {
        using var scope = Enter(buffer, nameof(buffer), Use.Write);
        data.CopyTo(scope.Bytes(offset, (uint)data.Length, nameof(offset)));
    }

    internal static void Fill<TState>(HostBuffer buffer, FillAction<TState> fill, TState state)
        where TState : allows ref struct
    {
        Slot slot;
        Span<byte> bytes;
        using (var scope = Enter(buffer, nameof(buffer), Use.Write))
        {
            slot = scope.Slot;
            bytes = scope.Bytes(0, scope.Size, nameof(buffer));
            slot.Fills++;
            slot.Filler = Environment.CurrentManagedThreadId;
        }

        try
        {
            FillScope.Run(fill, bytes, state);
        }
        finally
        {
            using (slot.Gate.EnterScope())
            {
                if (--slot.Fills == 0)
                {
                    slot.Filler = 0;
                    if (slot.FreeAfterFill)
                    {
                        slot.FreeAfterFill = false;
                        Free(slot);
                    }
                }
            }
        }
    }

    internal static bool TryCopyTo(HostBuffer buffer, Span<byte> destination, uint offset)
    {
        using var scope = Enter(buffer, nameof(buffer), Use.Copy);
        if (Poll(scope.Slot) is ReadStatus.Pending or ReadStatus.Failed)
        {
            return false;
        }

        scope.Bytes(offset, (uint)destination.Length, nameof(offset)).CopyTo(destination);
        return true;
    }

    internal static byte* ReferenceUniform(
        HostBuffer source,
        Native.UniformHandle uniform,
        uint offset,
        ref ushort num
    )
    {
        using var scope = Enter(source, nameof(source), Use.Reference);
        var data = scope.Pointer(offset, 0, nameof(offset));
        num = Handles.CheckUniformValue(
            uniform,
            scope.Size - offset,
            num,
            UniformFreq.Draw,
            nameof(source)
        );
        Fences.ReleaseAt(scope.Header, Native.bgfx_net_due_frame());
        return data;
    }

    internal static uint ReadTexture(HostBuffer buffer, Native.TextureRegion* region) =>
        Read(buffer, region, null);

    internal static uint ReadBuffer(HostBuffer buffer, Native.BufferRegion* region) =>
        Read(buffer, null, region);

    internal static void ReleaseAll()
    {
        foreach (var slot in s_slots)
        {
            using (slot.Gate.EnterScope())
            {
                var issued = (slot.State & Slots.Issued) != 0;
                slot.State = Slots.Retired(slot.State);
                if (!issued)
                {
                    continue;
                }

                slot.Fence = 0;
                if (slot.Fills != 0)
                {
                    slot.FreeAfterFill = true;
                }
                else
                {
                    Native.bgfx_net_host_buffer_release((void*)slot.Header);
                    slot.Header = 0;
                    slot.Data = 0;
                }
            }
        }

        s_slots = [];
        s_free = FreeList.Empty;
    }

    internal static Scope Enter(HostBuffer buffer, string param, Use use)
    {
        if (!TryEnter(buffer, out var scope))
        {
            ThrowNotLive(param);
        }

        if (use != Use.Any && scope.Slot.Fills != 0)
        {
            if (scope.Slot.Filler != Environment.CurrentManagedThreadId)
            {
                scope.Dispose();
                throw new InvalidOperationException("Another thread is filling this host buffer.");
            }

            if (use is Use.Reference or Use.Read)
            {
                scope.Dispose();
                throw new InvalidOperationException(
                    "bgfx can't take a host buffer inside its own fill."
                );
            }
        }

        if (
            use is Use.Reference or Use.Write or Use.Read
            && (
                Poll(scope.Slot) == ReadStatus.Pending
                || (
                    use is Use.Write or Use.Read
                    && Native.bgfx_net_host_buffer_refs(scope.Header) != 1
                )
            )
        )
        {
            scope.Dispose();
            ThrowInFlight();
        }

        return scope;
    }

    private static bool TryEnter(HostBuffer buffer, out Scope scope)
    {
        var idx = Slots.Index(buffer.Bits);
        var slots = s_slots;
        if ((uint)idx < (uint)slots.Length)
        {
            var slot = slots[idx];
            slot.Gate.Enter();
            if (Slots.Names(slot.State, buffer.Bits))
            {
                scope = new Scope(slot);
                return true;
            }

            slot.Gate.Exit();
        }

        scope = default;
        return false;
    }

    private static void Release(Slot slot)
    {
        Retire(slot);
        Free(slot);
    }

    private static void Retire(Slot slot)
    {
        if (slot.Fence != 0)
        {
            if (Fences.Status(slot.Fence) == Native.ReadPending)
            {
                Fences.Orphan(slot.Fence);
            }
            else
            {
                Fences.ReleaseOwned(slot.Fence);
            }

            slot.Fence = 0;
        }

        slot.State = Slots.Retired(slot.State);
    }

    private static void Free(Slot slot)
    {
        Native.bgfx_net_host_buffer_release((void*)slot.Header);
        slot.Header = 0;
        slot.Data = 0;
        slot.Free.Return(slot.Index);
    }

    private static uint Read(
        HostBuffer buffer,
        Native.TextureRegion* texture,
        Native.BufferRegion* region
    )
    {
        using var scope = Enter(buffer, nameof(buffer), Use.Read);
        var slot = scope.Slot;
        var fence = Fences.AcquireRead(scope.Header, out var completion);
        var data = (byte*)slot.Data;
        var frame =
            texture != null
                ? Native.bgfx_net_read_texture(texture, data, slot.Size, completion)
                : Native.bgfx_net_read_buffer(region, data, slot.Size, completion);
        if (frame == 0)
        {
            Fences.ReleaseOwned(fence);
            Refusals.Throw("Read");
        }

        slot.Fence = fence;
        slot.Read = ReadStatus.Pending;
        return frame;
    }

    private static ReadStatus Poll(Slot slot)
    {
        if (slot.Fence != 0)
        {
            var status = Fences.Status(slot.Fence);
            if (status != Native.ReadPending)
            {
                Fences.ReleaseOwned(slot.Fence);
                slot.Fence = 0;
                slot.Read = status == Native.ReadDone ? ReadStatus.Done : ReadStatus.Failed;
            }
        }

        return slot.Read;
    }

    [DoesNotReturn]
    private static void ThrowInFlight() =>
        throw new InvalidOperationException(
            "bgfx still holds this host buffer; wait until a read lands or two frames after a reference."
        );

    [DoesNotReturn]
    private static void ThrowNotLive(string param)
    {
        Session.CheckOpenUnlocked();
        throw new ArgumentException("The host buffer was destroyed or never created.", param);
    }

    internal readonly ref struct Scope
    {
        internal readonly Slot Slot;

        internal Scope(Slot slot) => Slot = slot;

        internal uint Size => Slot.Size;

        internal void* Header => (void*)Slot.Header;

        internal byte* Pointer(uint offset, uint length, string name)
        {
            Limits.CheckRange(offset, length, Slot.Size, name);
            return (byte*)Slot.Data + offset;
        }

        internal Span<byte> Bytes(uint offset, uint length, string name) =>
            new(Pointer(offset, length, name), (int)length);

        internal void Retain() => Native.bgfx_net_host_buffer_retain(Header);

        public void Dispose() => Slot.Gate.Exit();
    }

    internal sealed class Slot
    {
        public readonly Lock Gate = new();
        public readonly int Index;
        public readonly FreeList Free;
        public int Fills;
        public int Filler;
        public bool FreeAfterFill;
        public nint Header;
        public nint Data;
        public uint Size;
        public ulong Fence;
        public ReadStatus Read;
        private readonly long[] _states;

        internal Slot(long[] states, int index, FreeList free)
        {
            _states = states;
            Index = index;
            Free = free;
        }

        public ref long State => ref _states[Index];
    }
}
