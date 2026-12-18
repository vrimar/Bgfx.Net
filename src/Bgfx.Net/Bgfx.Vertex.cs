using System.Diagnostics.CodeAnalysis;
using System.Numerics;

namespace BgfxNet;

public static unsafe partial class Bgfx
{
    /// <summary>Packs <paramref name="input"/> into attribute <paramref name="attr"/> of vertex <paramref name="index"/> in <paramref name="data"/>.</summary>
    public static void VertexPack(
        in Vector4 input,
        bool inputNormalized,
        Attrib attr,
        in VertexLayout layout,
        Span<byte> data,
        uint index = 0
    )
    {
        Limits.CheckEnum((uint)attr, (uint)Attrib.Count, nameof(attr));
        var copy = layout;
        CheckVertices(copy, data.Length, index + 1UL, nameof(data));
        fixed (Vector4* i = &input)
        fixed (byte* d = data)
        {
            Native.bgfx_vertex_pack(
                (float*)i,
                (byte)(inputNormalized ? 1 : 0),
                attr,
                &copy,
                d,
                index
            );
        }
    }

    /// <summary>Unpacks attribute <paramref name="attr"/> of vertex <paramref name="index"/> in <paramref name="data"/>.</summary>
    public static void VertexUnpack(
        out Vector4 output,
        Attrib attr,
        in VertexLayout layout,
        ReadOnlySpan<byte> data,
        uint index = 0
    )
    {
        Limits.CheckEnum((uint)attr, (uint)Attrib.Count, nameof(attr));
        var copy = layout;
        CheckVertices(copy, data.Length, index + 1UL, nameof(data));
        Vector4 result;
        fixed (byte* d = data)
        {
            Native.bgfx_vertex_unpack((float*)&result, attr, &copy, d, index);
        }

        output = result;
    }

    /// <summary>Converts <paramref name="num"/> vertices between layouts.</summary>
    public static void VertexConvert(
        in VertexLayout dstLayout,
        Span<byte> dstData,
        in VertexLayout srcLayout,
        ReadOnlySpan<byte> srcData,
        uint num = 1
    )
    {
        var dst = dstLayout;
        var src = srcLayout;
        dst.CheckEnded(nameof(dstLayout));
        src.CheckEnded(nameof(srcLayout));
        CheckVertices(dst, dstData.Length, num, nameof(dstData));
        CheckVertices(src, srcData.Length, num, nameof(srcData));
        CheckConvertSizes(dst, src, nameof(dstLayout), nameof(srcLayout));
        fixed (byte* d = dstData)
        fixed (byte* s = srcData)
        {
            Native.bgfx_vertex_convert(&dst, d, &src, s, num);
        }
    }

    // bgfx copies each attribute at its size for the running renderer, which can exceed the size the layout was built with.
    private static void CheckConvertSizes(
        in VertexLayout dst,
        in VertexLayout src,
        string dstParam,
        string srcParam
    )
    {
        for (var attr = (Attrib)0; attr < Attrib.Count; attr++)
        {
            if (!dst.Has(attr))
            {
                continue;
            }

            dst.Decode(attr, out var num, out var type, out var normalized, out var asInt);
            var size = RunningAttribSize(type, num);
            CheckAttribFits(dst, attr, size, dstParam);
            if (src.Has(attr))
            {
                src.Decode(
                    attr,
                    out var srcNum,
                    out var srcType,
                    out var srcNormalized,
                    out var srcAsInt
                );
                if ((srcNum, srcType, srcNormalized, srcAsInt) == (num, type, normalized, asInt))
                {
                    CheckAttribFits(src, attr, size, srcParam);
                }
            }
        }
    }

    private static uint RunningAttribSize(AttribType type, byte num)
    {
        VertexLayout probe = default;
        Native.bgfx_vertex_layout_begin(&probe, RendererType.Count);
        Native.bgfx_vertex_layout_add(&probe, Attrib.Position, num, type, 0, 0);
        return Native.bgfx_vertex_layout_get_stride(&probe);
    }

    private static void CheckAttribFits(
        in VertexLayout layout,
        Attrib attr,
        uint size,
        string param
    )
    {
        var offset = layout.GetOffset(attr);
        if (offset + size > layout.Stride)
        {
            throw new ArgumentException(
                $"{attr} takes {size} bytes at offset {offset} for the running renderer, past the layout's {layout.Stride}-byte stride; build the layout with Begin() for this renderer.",
                param
            );
        }
    }

    /// <summary>Converts 16-bit index topology into <paramref name="dst"/>; returns the indices written.</summary>
    public static uint TopologyConvert(
        TopologyConvert conversion,
        Span<ushort> dst,
        ReadOnlySpan<ushort> indices
    ) => Convert(conversion, dst, indices);

    /// <summary>Converts 32-bit index topology into <paramref name="dst"/>; returns the indices written.</summary>
    public static uint TopologyConvert(
        TopologyConvert conversion,
        Span<uint> dst,
        ReadOnlySpan<uint> indices
    ) => Convert(conversion, dst, indices);

    /// <summary>Number of indices <see cref="TopologyConvert(BgfxNet.TopologyConvert, Span{ushort}, ReadOnlySpan{ushort})"/> writes.</summary>
    public static uint TopologyConvertSize(
        TopologyConvert conversion,
        ReadOnlySpan<ushort> indices
    ) => ConvertSize(conversion, indices);

    /// <summary>Number of indices <see cref="TopologyConvert(BgfxNet.TopologyConvert, Span{uint}, ReadOnlySpan{uint})"/> writes.</summary>
    public static uint TopologyConvertSize(
        TopologyConvert conversion,
        ReadOnlySpan<uint> indices
    ) => ConvertSize(conversion, indices);

    /// <summary>Sorts a 16-bit triangle list by distance into <paramref name="dst"/>.</summary>
    public static void TopologySortTriList(
        TopologySort sort,
        Span<ushort> dst,
        in Vector3 dir,
        in Vector3 pos,
        ReadOnlySpan<byte> vertices,
        uint stride,
        ReadOnlySpan<ushort> indices
    ) => SortTriList(sort, dst, dir, pos, vertices, stride, indices);

    /// <summary>Sorts a 32-bit triangle list by distance into <paramref name="dst"/>.</summary>
    public static void TopologySortTriList(
        TopologySort sort,
        Span<uint> dst,
        in Vector3 dir,
        in Vector3 pos,
        ReadOnlySpan<byte> vertices,
        uint stride,
        ReadOnlySpan<uint> indices
    ) => SortTriList(sort, dst, dir, pos, vertices, stride, indices);

    private static uint Convert<T>(TopologyConvert conversion, Span<T> dst, ReadOnlySpan<T> indices)
        where T : unmanaged, IBinaryInteger<T>
    {
        using var session = Session.Enter();
        Limits.CheckEnum((uint)conversion, (uint)BgfxNet.TopologyConvert.Count, nameof(conversion));
        var count = (uint)indices.Length;
        CheckTriangleList(conversion, count);
        if (count < MinIndices(conversion))
        {
            return 0;
        }

        var group = conversion switch
        {
            BgfxNet.TopologyConvert.TriListFlipWinding
            or BgfxNet.TopologyConvert.TriStripToTriList => 3u,
            BgfxNet.TopologyConvert.TriListToLineList
            or BgfxNet.TopologyConvert.LineStripToLineList => 2u,
            BgfxNet.TopologyConvert.TriStripFlipWinding => 1u,
            _ => throw new ArgumentOutOfRangeException(nameof(conversion)),
        };
        var dstCount = Math.Min((uint)dst.Length, MaxIndices<T>());
        dstCount -= dstCount % group;
        if (dstCount < group)
        {
            return 0;
        }

        fixed (T* d = dst)
        fixed (T* i = indices)
        {
            return Math.Min(
                Native.bgfx_topology_convert(
                    conversion,
                    d,
                    dstCount * (uint)sizeof(T),
                    i,
                    count,
                    Index32<T>()
                ),
                dstCount
            );
        }
    }

    private static uint ConvertSize<T>(TopologyConvert conversion, ReadOnlySpan<T> indices)
        where T : unmanaged, IBinaryInteger<T>
    {
        using var session = Session.Enter();
        Limits.CheckEnum((uint)conversion, (uint)BgfxNet.TopologyConvert.Count, nameof(conversion));
        var count = (uint)indices.Length;
        CheckTriangleList(conversion, count);
        if (count < MinIndices(conversion))
        {
            return 0;
        }

        switch (conversion)
        {
            case BgfxNet.TopologyConvert.TriStripToTriList:
                return ConvertedCount(3UL * (count - 2));
            case BgfxNet.TopologyConvert.LineStripToLineList:
                return ConvertedCount(2UL * (count - 1));
        }

        fixed (T* i = indices)
        {
            return Native.bgfx_topology_convert(conversion, null, 0, i, count, Index32<T>());
        }
    }

    private static uint ConvertedCount(ulong count) =>
        count <= uint.MaxValue
            ? (uint)count
            : throw new ArgumentException(
                $"The conversion yields {count} indices, more than a uint can count.",
                "indices"
            );

    private static uint MinIndices(TopologyConvert conversion) =>
        conversion switch
        {
            BgfxNet.TopologyConvert.TriStripToTriList => 3,
            BgfxNet.TopologyConvert.LineStripToLineList => 2,
            _ => 1,
        };

    private static void CheckTriangleList(TopologyConvert conversion, uint count)
    {
        if (
            conversion
                is BgfxNet.TopologyConvert.TriListFlipWinding
                    or BgfxNet.TopologyConvert.TriListToLineList
            && count % 3 != 0
        )
        {
            throw new ArgumentException(
                "A triangle list needs a multiple of 3 indices.",
                "indices"
            );
        }
    }

    private static void SortTriList<T>(
        TopologySort sort,
        Span<T> dst,
        in Vector3 dir,
        in Vector3 pos,
        ReadOnlySpan<byte> vertices,
        uint stride,
        ReadOnlySpan<T> indices
    )
        where T : unmanaged, IBinaryInteger<T>
    {
        using var session = Session.Enter();
        Limits.CheckEnum((uint)sort, (uint)TopologySort.Count, nameof(sort));
        var count = Math.Min(dst.Length, indices.Length) / 3 * 3;
        if ((uint)count > MaxIndices<T>())
        {
            throw new ArgumentException(
                $"The sort covers {count} indices; bgfx sorts at most {MaxIndices<T>()}.",
                nameof(indices)
            );
        }

        foreach (var index in indices[..count])
        {
            CheckPosition(uint.CreateTruncating(index), stride, vertices.Length);
        }

        fixed (T* d = dst)
        fixed (Vector3* di = &dir)
        fixed (Vector3* po = &pos)
        fixed (byte* v = vertices)
        fixed (T* i = indices)
        {
            Native.bgfx_topology_sort_tri_list(
                sort,
                d,
                (uint)count * (uint)sizeof(T),
                (float*)di,
                (float*)po,
                v,
                stride,
                i,
                (uint)count,
                Index32<T>()
            );
        }
    }

    private static uint MaxIndices<T>()
        where T : unmanaged => uint.MaxValue / (uint)sizeof(T);

    private static byte Index32<T>()
        where T : unmanaged => (byte)(sizeof(T) == sizeof(uint) ? 1 : 0);

    private static void CheckPosition(uint index, uint stride, int length)
    {
        if ((ulong)index * stride + 12 > (ulong)length)
        {
            throw new ArgumentException(
                $"Index {index} reads a position beyond the {length}-byte vertex data.",
                "indices"
            );
        }
    }

    private static void CheckVertices(in VertexLayout layout, int length, ulong count, string param)
    {
        layout.CheckStride(nameof(layout));
        if (count * layout.Stride > (ulong)length)
        {
            throw new ArgumentException(
                $"{count} vertices of {layout.Stride} bytes exceed the {length}-byte span.",
                param
            );
        }
    }
}

public unsafe partial struct VertexLayout
{
    /// <summary>
    /// Add attribute to VertexLayout.
    /// Must be called between begin/end.
    /// </summary>
    /// <param name="attrib">Attribute semantics. See: <see cref="Attrib"/></param>
    /// <param name="num">Number of elements 1, 2, 3 or 4.</param>
    /// <param name="type">Element type.</param>
    /// <param name="normalized">When using fixed point AttribType (f.e. Uint8) value will be normalized for vertex shader usage. When normalized is set to true, AttribType::Uint8 value in range 0-255 will be in range 0.0-1.0 in vertex shader.</param>
    /// <param name="asInt">Packaging rule for vertexPack, vertexUnpack, and vertexConvert for AttribType::Uint8 and AttribType::Int16. Unpacking code must be implemented inside vertex shader.</param>
    /// <exception cref="InvalidOperationException">The layout was not begun, or was ended (<see cref="Begin"/> it again first), or a vertex would exceed 65535 bytes.</exception>
    [UnscopedRef]
    public ref VertexLayout Add(
        Attrib attrib,
        byte num,
        AttribType type,
        bool normalized = false,
        bool asInt = false
    )
    {
        Limits.CheckEnum((uint)attrib, (uint)Attrib.Count, nameof(attrib));
        Limits.CheckEnum((uint)type, (uint)AttribType.Count, nameof(type));
        if (num is 0 or > 4)
        {
            throw new ArgumentOutOfRangeException(nameof(num), num, "Must be 1, 2, 3 or 4.");
        }

        CheckBuilding();
        var before = this;
        fixed (VertexLayout* layout = &this)
        {
            Native.bgfx_vertex_layout_add(
                layout,
                attrib,
                num,
                type,
                (byte)(normalized ? 1 : 0),
                (byte)(asInt ? 1 : 0)
            );
        }

        if (_stride < before._stride)
        {
            this = before;
            ThrowStrideOverflow();
        }

        return ref this;
    }

    /// <summary>
    /// Skip <paramref name="num"/> bytes in vertex stream.
    /// </summary>
    /// <param name="num">Number of bytes to skip.</param>
    /// <exception cref="InvalidOperationException">The layout was not begun, or was ended (<see cref="Begin"/> it again first), or a vertex would exceed 65535 bytes.</exception>
    [UnscopedRef]
    public ref VertexLayout Skip(byte num)
    {
        CheckBuilding();
        if (_stride + num > ushort.MaxValue)
        {
            ThrowStrideOverflow();
        }

        fixed (VertexLayout* layout = &this)
        {
            Native.bgfx_vertex_layout_skip(layout, num);
        }

        return ref this;
    }

    [DoesNotReturn]
    private static void ThrowStrideOverflow() =>
        throw new InvalidOperationException("A vertex can't exceed 65535 bytes.");

    internal readonly bool IsEnded => _hash > (uint)RendererType.Count;

    internal readonly void CheckEnded(string name)
    {
        CheckStride(name);
        if (!IsEnded)
        {
            throw new ArgumentException(
                "The vertex layout was not ended; call End after adding its attributes.",
                name
            );
        }
    }

    internal readonly void CheckStride(string name)
    {
        if (_stride == 0)
        {
            throw new ArgumentException(
                "The vertex layout is empty; build it with Begin, Add and End.",
                name
            );
        }
    }

    private readonly void CheckBuilding()
    {
        if (IsEnded)
        {
            throw new InvalidOperationException(
                "The vertex layout was ended; call Begin before adding attributes."
            );
        }

        if (!IsBegun)
        {
            throw new InvalidOperationException(
                "The vertex layout was not begun; call Begin before adding attributes."
            );
        }
    }

    private readonly bool IsBegun
    {
        get
        {
            if (_stride != 0)
            {
                return true;
            }

            for (var i = 0; i < _attributes.Length; i++)
            {
                if (_attributes[(Attrib)i] == ushort.MaxValue)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
