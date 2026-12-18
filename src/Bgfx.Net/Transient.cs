using System.Runtime.InteropServices;

namespace BgfxNet;

/// <summary>Transient index buffer, writable until the next <see cref="Bgfx.Frame"/>.</summary>
public unsafe struct TransientIndexBuffer
{
    internal Native.TransientIndexBuffer Buffer;
    internal ulong Stamp;

    /// <summary>Size in bytes; smaller than requested when bgfx ran out of transient space.</summary>
    public readonly uint Size => Buffer.Size;

    /// <summary>Number of indices it holds.</summary>
    public readonly uint IndexCount => Buffer.Size / (Buffer.IsIndex16 != 0 ? 2u : 4u);

    /// <summary>Whether indices are 16-bit.</summary>
    public readonly bool IsIndex16 => Buffer.IsIndex16 != 0;

    /// <summary>Copies <paramref name="data"/> in at byte <paramref name="offset"/>.</summary>
    public readonly void Write(ReadOnlySpan<byte> data, uint offset = 0) =>
        Transients.Write(Stamp, Buffer.Data, Buffer.Size, data, offset);

    /// <summary>Fills the whole buffer in place.</summary>
    public readonly void Fill<TState>(FillAction<TState> fill, TState state)
        where TState : allows ref struct
    {
        Transients.Fill(Stamp, Buffer.Data, Buffer.Size, fill, state);
    }

    internal readonly void CheckFirstIndex(uint firstIndex)
    {
        if (firstIndex > IndexCount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(firstIndex),
                firstIndex,
                $"The buffer holds {IndexCount} indices."
            );
        }
    }
}

/// <summary>Transient vertex buffer, writable until the next <see cref="Bgfx.Frame"/>.</summary>
public unsafe struct TransientVertexBuffer
{
    internal Native.TransientVertexBuffer Buffer;
    internal ulong Stamp;

    /// <summary>Size in bytes; smaller than requested when bgfx ran out of transient space.</summary>
    public readonly uint Size => Buffer.Size;

    /// <summary>Vertex stride in bytes.</summary>
    public readonly ushort Stride => Buffer.Stride;

    /// <summary>Number of vertices it holds.</summary>
    public readonly uint VertexCount => Buffer.Stride == 0 ? 0 : Buffer.Size / Buffer.Stride;

    /// <summary>Copies <paramref name="data"/> in at byte <paramref name="offset"/>.</summary>
    public readonly void Write(ReadOnlySpan<byte> data, uint offset = 0) =>
        Transients.Write(Stamp, Buffer.Data, Buffer.Size, data, offset);

    /// <summary>Fills the whole buffer in place.</summary>
    public readonly void Fill<TState>(FillAction<TState> fill, TState state)
        where TState : allows ref struct
    {
        Transients.Fill(Stamp, Buffer.Data, Buffer.Size, fill, state);
    }
}

/// <summary>Instance data buffer, writable until the next <see cref="Bgfx.Frame"/>.</summary>
public unsafe struct InstanceDataBuffer
{
    internal Native.InstanceDataBuffer Buffer;
    internal ulong Stamp;

    /// <summary>Size in bytes; smaller than requested when bgfx ran out of transient space.</summary>
    public readonly uint Size => Buffer.Size;

    /// <summary>Stride of one instance in bytes.</summary>
    public readonly ushort Stride => Buffer.Stride;

    /// <summary>Number of instances it holds.</summary>
    public readonly uint Count => Buffer.Num;

    /// <summary>Copies <paramref name="data"/> in at byte <paramref name="offset"/>.</summary>
    public readonly void Write(ReadOnlySpan<byte> data, uint offset = 0) =>
        Transients.Write(Stamp, Buffer.Data, Buffer.Size, data, offset);

    /// <summary>Fills the whole buffer in place.</summary>
    public readonly void Fill<TState>(FillAction<TState> fill, TState state)
        where TState : allows ref struct
    {
        Transients.Fill(Stamp, Buffer.Data, Buffer.Size, fill, state);
    }
}

public static unsafe partial class Bgfx
{
    /// <summary>Allocates a transient index buffer for this frame.</summary>
    /// <exception cref="NotSupportedException"><paramref name="index32"/> is set and the renderer lacks <see cref="CapsFlags.Index32"/>.</exception>
    public static void AllocTransientIndexBuffer(
        out TransientIndexBuffer buffer,
        uint num,
        bool index32 = false
    )
    {
        using var session = Session.Enter();
        using var shared = Transients.EnterShared();
        Limits.CheckIndex32(index32);
        AllocIndices(out buffer, num, index32);
    }

    /// <summary>Allocates a transient vertex buffer for this frame.</summary>
    /// <exception cref="BgfxRefusedException">bgfx has no vertex layout left for a new <paramref name="layout"/> (<see cref="BgfxRefusal.HandleLimit"/>).</exception>
    public static void AllocTransientVertexBuffer(
        out TransientVertexBuffer buffer,
        uint num,
        in VertexLayout layout
    )
    {
        using var session = Session.Enter();
        using var shared = Transients.EnterShared();
        var copy = layout;
        copy.CheckEnded(nameof(layout));
        AllocVertices(out buffer, num, &copy);
    }

    /// <summary>Allocates a transient vertex and index buffer together, or neither; returns false when either does not fit.</summary>
    /// <exception cref="BgfxRefusedException">bgfx has no vertex layout left for a new <paramref name="layout"/> (<see cref="BgfxRefusal.HandleLimit"/>).</exception>
    /// <exception cref="NotSupportedException"><paramref name="index32"/> is set and the renderer lacks <see cref="CapsFlags.Index32"/>.</exception>
    public static bool AllocTransientBuffers(
        out TransientVertexBuffer vertices,
        in VertexLayout layout,
        uint numVertices,
        out TransientIndexBuffer indices,
        uint numIndices,
        bool index32 = false
    )
    {
        using var session = Session.Enter();
        using var shared = Transients.EnterShared();
        var copy = layout;
        copy.CheckEnded(nameof(layout));
        Limits.CheckIndex32(index32);
        vertices = default;
        indices = default;
        bool allocated;
        fixed (Native.TransientVertexBuffer* v = &vertices.Buffer)
        fixed (Native.TransientIndexBuffer* i = &indices.Buffer)
        {
            Refusals.Discard();
            allocated =
                Native.bgfx_alloc_transient_buffers(
                    v,
                    &copy,
                    numVertices,
                    i,
                    numIndices,
                    (byte)(index32 ? 1 : 0)
                ) != 0;
        }

        Refusals.ThrowIfRefused();
        if (allocated)
        {
            vertices.Stamp = indices.Stamp = Transients.Current;
        }

        return allocated;
    }

    /// <summary>Allocates instance data for this frame. <paramref name="stride"/> must be a multiple of 16.</summary>
    public static void AllocInstanceDataBuffer(
        out InstanceDataBuffer buffer,
        uint num,
        ushort stride
    )
    {
        using var session = Session.Enter();
        CheckInstanceStride(stride);
        using var shared = Transients.EnterShared();
        AllocInstances(out buffer, num, stride);
    }

    private static void AllocIndices(out TransientIndexBuffer buffer, uint num, bool index32)
    {
        buffer = default;
        buffer.Stamp = Transients.Current;
        fixed (Native.TransientIndexBuffer* p = &buffer.Buffer)
        {
            Native.bgfx_alloc_transient_index_buffer(p, num, (byte)(index32 ? 1 : 0));
        }
    }

    private static void AllocVertices(
        out TransientVertexBuffer buffer,
        uint num,
        VertexLayout* layout
    )
    {
        buffer = default;
        buffer.Stamp = Transients.Current;
        fixed (Native.TransientVertexBuffer* p = &buffer.Buffer)
        {
            Refusals.Discard();
            Native.bgfx_alloc_transient_vertex_buffer(p, num, layout);
        }

        Refusals.ThrowIfRefused();
    }

    private static void AllocInstances(out InstanceDataBuffer buffer, uint num, ushort stride)
    {
        buffer = default;
        buffer.Stamp = Transients.Current;
        fixed (Native.InstanceDataBuffer* p = &buffer.Buffer)
        {
            Native.bgfx_alloc_instance_data_buffer(p, num, stride);
        }
    }

    /// <summary>
    /// Returns number of requested or maximum available vertices.
    /// </summary>
    /// <param name="num">Number of required vertices.</param>
    /// <param name="layout">Vertex layout.</param>
    /// <returns>Number of requested or maximum available vertices.</returns>
    public static uint GetAvailTransientVertexBuffer(uint num, in VertexLayout layout)
    {
        using var session = Session.Enter();
        var copy = layout;
        copy.CheckStride(nameof(layout));
        return Native.bgfx_get_avail_transient_vertex_buffer(num, &copy);
    }

    /// <summary>
    /// Returns number of requested or maximum available instance buffer slots.
    /// </summary>
    /// <param name="num">Number of required instances.</param>
    /// <param name="stride">Stride per instance; a non-zero multiple of 16.</param>
    /// <returns>Number of requested or maximum available instance buffer slots.</returns>
    public static uint GetAvailInstanceDataBuffer(uint num, ushort stride)
    {
        using var session = Session.Enter();
        CheckInstanceStride(stride);
        return Native.bgfx_get_avail_instance_data_buffer(num, stride);
    }

    private static void CheckInstanceStride(ushort stride)
    {
        if (stride == 0 || stride % 16 != 0 || stride > 16 * Limits.MaxInstanceData)
        {
            throw new ArgumentOutOfRangeException(
                nameof(stride),
                stride,
                $"Instance stride must be a non-zero multiple of 16, at most {16 * Limits.MaxInstanceData}."
            );
        }
    }

    /// <summary>Sets a transient index buffer for the next draw.</summary>
    public static void SetIndexBuffer(
        in TransientIndexBuffer buffer,
        uint firstIndex = 0,
        uint numIndices = uint.MaxValue
    )
    {
        Threads.CheckApiThread();
        Transients.Check(buffer.Stamp);
        buffer.CheckFirstIndex(firstIndex);
        fixed (Native.TransientIndexBuffer* p = &buffer.Buffer)
        {
            Native.bgfx_set_transient_index_buffer(p, firstIndex, numIndices);
        }
    }

    /// <summary>Sets a transient vertex buffer for the next draw.</summary>
    /// <exception cref="BgfxRefusedException"><paramref name="layoutHandle"/>'s stride differs from <paramref name="buffer"/>'s (<see cref="BgfxRefusal.Incompatible"/>).</exception>
    public static void SetVertexBuffer(
        byte stream,
        in TransientVertexBuffer buffer,
        uint startVertex = 0,
        uint numVertices = uint.MaxValue,
        VertexLayoutHandle layoutHandle = default
    )
    {
        Threads.CheckApiThread();
        Limits.CheckIndex(stream, Limits.MaxVertexStreams, nameof(stream));
        Transients.Check(buffer.Stamp);
        var layout = Handles.ResolveOrInvalid(layoutHandle, nameof(layoutHandle));
        fixed (Native.TransientVertexBuffer* p = &buffer.Buffer)
        {
            Refusals.Discard();
            Native.bgfx_set_transient_vertex_buffer_with_layout(
                stream,
                p,
                startVertex,
                numVertices,
                layout
            );
            Refusals.ThrowIfRefused();
        }
    }

    /// <summary>Sets instance data for the next draw.</summary>
    public static void SetInstanceDataBuffer(
        in InstanceDataBuffer buffer,
        uint start = 0,
        uint num = uint.MaxValue
    )
    {
        Threads.CheckApiThread();
        Transients.Check(buffer.Stamp);
        fixed (Native.InstanceDataBuffer* p = &buffer.Buffer)
        {
            Native.bgfx_set_instance_data_buffer(p, start, num);
        }
    }

    /// <summary>Copies <paramref name="vertices"/> into transient memory and sets it; returns the vertices uploaded.</summary>
    /// <exception cref="BgfxRefusedException">bgfx has no vertex layout left for a new <paramref name="layout"/> (<see cref="BgfxRefusal.HandleLimit"/>).</exception>
    public static uint SetVertexBuffer<T>(
        byte stream,
        ReadOnlySpan<T> vertices,
        in VertexLayout layout
    )
        where T : unmanaged
    {
        var count = CopyVertices(vertices, layout, out var buffer);
        SetVertexBuffer(stream, buffer, 0, count);
        return count;
    }

    /// <summary>Copies <paramref name="indices"/> into transient memory and sets it; returns the indices uploaded.</summary>
    public static uint SetIndexBuffer(ReadOnlySpan<ushort> indices)
    {
        var count = CopyIndices(indices, out var buffer);
        SetIndexBuffer(buffer, 0, count);
        return count;
    }

    /// <summary>Copies <paramref name="indices"/> into transient memory and sets it; returns the indices uploaded.</summary>
    /// <exception cref="NotSupportedException">The renderer lacks <see cref="CapsFlags.Index32"/>.</exception>
    public static uint SetIndexBuffer(ReadOnlySpan<uint> indices)
    {
        var count = CopyIndices(indices, out var buffer);
        SetIndexBuffer(buffer, 0, count);
        return count;
    }

    /// <summary>Copies <paramref name="instances"/> into instance data and sets it; returns the instances uploaded.</summary>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is not a multiple of 16 bytes, or is larger than 16 × <see cref="CapsLimits.MaxInstanceData"/>.</exception>
    public static uint SetInstanceDataBuffer<T>(ReadOnlySpan<T> instances)
        where T : unmanaged
    {
        var count = CopyInstances(instances, out var buffer);
        SetInstanceDataBuffer(buffer, 0, count);
        return count;
    }

    internal static uint CopyVertices<T>(
        ReadOnlySpan<T> vertices,
        in VertexLayout layout,
        out TransientVertexBuffer buffer
    )
        where T : unmanaged
    {
        var copy = layout;
        copy.CheckEnded(nameof(layout));
        using var session = Session.Enter();
        using var shared = Transients.EnterShared();
        var bytes = MemoryMarshal.AsBytes(vertices);
        var wanted = (uint)bytes.Length / copy.Stride;
        AllocVertices(out buffer, AtLeastOne(wanted), &copy);
        var count = Math.Min(buffer.VertexCount, wanted);
        CopyInto(bytes[..(int)(count * copy.Stride)], buffer.Buffer.Data);
        return count;
    }

    internal static uint CopyIndices<T>(ReadOnlySpan<T> indices, out TransientIndexBuffer buffer)
        where T : unmanaged
    {
        var index32 = Index32<T>() != 0;
        using var session = Session.Enter();
        using var shared = Transients.EnterShared();
        Limits.CheckIndex32(index32);
        var wanted = (uint)indices.Length;
        AllocIndices(out buffer, AtLeastOne(wanted), index32);
        var count = Math.Min(buffer.IndexCount, wanted);
        CopyInto(MemoryMarshal.AsBytes(indices[..(int)count]), buffer.Buffer.Data);
        return count;
    }

    internal static uint CopyInstances<T>(ReadOnlySpan<T> instances, out InstanceDataBuffer buffer)
        where T : unmanaged
    {
        if (sizeof(T) % 16 != 0)
        {
            throw new ArgumentException(
                $"The instance type is {sizeof(T)} bytes; it must be a multiple of 16.",
                nameof(instances)
            );
        }

        using var session = Session.Enter();
        if (sizeof(T) > 16 * Limits.MaxInstanceData)
        {
            throw new ArgumentException(
                $"The instance type is {sizeof(T)} bytes; a draw takes at most {16 * Limits.MaxInstanceData}.",
                nameof(instances)
            );
        }

        using var shared = Transients.EnterShared();
        var wanted = (uint)instances.Length;
        AllocInstances(out buffer, AtLeastOne(wanted), (ushort)sizeof(T));
        var count = Math.Min(buffer.Count, wanted);
        CopyInto(MemoryMarshal.AsBytes(instances[..(int)count]), buffer.Buffer.Data);
        return count;
    }

    // An empty copy still sets a buffer, holding none, as one bgfx ran out of space for does; bgfx can't allocate zero.
    private static uint AtLeastOne(uint wanted) => Math.Max(wanted, 1);

    private static void CopyInto(ReadOnlySpan<byte> source, byte* data) =>
        source.CopyTo(new Span<byte>(data, source.Length));
}

public unsafe ref partial struct Encoder
{
    /// <summary>Sets a transient index buffer for the next draw.</summary>
    public readonly void SetIndexBuffer(
        in TransientIndexBuffer buffer,
        uint firstIndex = 0,
        uint numIndices = uint.MaxValue
    )
    {
        var encoder = Validate();
        Transients.Check(buffer.Stamp);
        buffer.CheckFirstIndex(firstIndex);
        fixed (Native.TransientIndexBuffer* p = &buffer.Buffer)
        {
            Native.bgfx_encoder_set_transient_index_buffer(encoder, p, firstIndex, numIndices);
        }
    }

    /// <summary>Sets a transient vertex buffer for the next draw.</summary>
    /// <exception cref="BgfxRefusedException"><paramref name="layoutHandle"/>'s stride differs from <paramref name="buffer"/>'s (<see cref="BgfxRefusal.Incompatible"/>).</exception>
    public readonly void SetVertexBuffer(
        byte stream,
        in TransientVertexBuffer buffer,
        uint startVertex = 0,
        uint numVertices = uint.MaxValue,
        VertexLayoutHandle layoutHandle = default
    )
    {
        var encoder = Validate();
        Limits.CheckIndex(stream, Limits.MaxVertexStreams, nameof(stream));
        Transients.Check(buffer.Stamp);
        var layout = Handles.ResolveOrInvalid(layoutHandle, nameof(layoutHandle));
        fixed (Native.TransientVertexBuffer* p = &buffer.Buffer)
        {
            Refusals.Discard();
            Native.bgfx_encoder_set_transient_vertex_buffer_with_layout(
                encoder,
                stream,
                p,
                startVertex,
                numVertices,
                layout
            );
            Refusals.ThrowIfRefused();
        }
    }

    /// <summary>Sets instance data for the next draw.</summary>
    public readonly void SetInstanceDataBuffer(
        in InstanceDataBuffer buffer,
        uint start = 0,
        uint num = uint.MaxValue
    )
    {
        var encoder = Validate();
        Transients.Check(buffer.Stamp);
        fixed (Native.InstanceDataBuffer* p = &buffer.Buffer)
        {
            Native.bgfx_encoder_set_instance_data_buffer(encoder, p, start, num);
        }
    }

    /// <summary>Copies <paramref name="vertices"/> into transient memory and sets it; returns the vertices uploaded.</summary>
    /// <exception cref="BgfxRefusedException">bgfx has no vertex layout left for a new <paramref name="layout"/> (<see cref="BgfxRefusal.HandleLimit"/>).</exception>
    public readonly uint SetVertexBuffer<T>(
        byte stream,
        ReadOnlySpan<T> vertices,
        in VertexLayout layout
    )
        where T : unmanaged
    {
        var count = Bgfx.CopyVertices(vertices, layout, out var buffer);
        SetVertexBuffer(stream, buffer, 0, count);
        return count;
    }

    /// <summary>Copies <paramref name="indices"/> into transient memory and sets it; returns the indices uploaded.</summary>
    public readonly uint SetIndexBuffer(ReadOnlySpan<ushort> indices)
    {
        var count = Bgfx.CopyIndices(indices, out var buffer);
        SetIndexBuffer(buffer, 0, count);
        return count;
    }

    /// <summary>Copies <paramref name="indices"/> into transient memory and sets it; returns the indices uploaded.</summary>
    /// <exception cref="NotSupportedException">The renderer lacks <see cref="CapsFlags.Index32"/>.</exception>
    public readonly uint SetIndexBuffer(ReadOnlySpan<uint> indices)
    {
        var count = Bgfx.CopyIndices(indices, out var buffer);
        SetIndexBuffer(buffer, 0, count);
        return count;
    }

    /// <summary>Copies <paramref name="instances"/> into instance data and sets it; returns the instances uploaded.</summary>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is not a multiple of 16 bytes, or is larger than 16 × <see cref="CapsLimits.MaxInstanceData"/>.</exception>
    public readonly uint SetInstanceDataBuffer<T>(ReadOnlySpan<T> instances)
        where T : unmanaged
    {
        var count = Bgfx.CopyInstances(instances, out var buffer);
        SetInstanceDataBuffer(buffer, 0, count);
        return count;
    }
}
