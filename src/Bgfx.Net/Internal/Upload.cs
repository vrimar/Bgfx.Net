using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace BgfxNet;

internal static unsafe class Upload
{
    private const uint VideoInitMagic = 'V' | ('D' << 8) | ('I' << 16);
    private const uint VideoFrameMagic = 'V' | ('D' << 8) | ('F' << 16);
    private const uint TextureMagic = 'T' | ('E' << 8) | ('X' << 16);

    internal static Native.Memory* Copy(ReadOnlySpan<byte> data, bool texture, string name)
    {
        if (texture)
        {
            CheckTextureData(data, name);
        }

        Limits.CheckSize((uint)data.Length, name);
        fixed (byte* p = data)
        {
            return Native.bgfx_copy(p, (uint)data.Length);
        }
    }

    internal static Native.Memory* Fill<TState>(
        uint size,
        FillAction<TState> fill,
        TState state,
        bool texture,
        string sizeName,
        string fillName
    )
        where TState : allows ref struct
    {
        Limits.CheckSize(size, sizeName);
        var mem = Native.bgfx_alloc(size);
        try
        {
            FillScope.Run(fill, new Span<byte>(mem->Data, (int)size), state);
        }
        catch
        {
            Native.bgfx_net_release(mem);
            throw;
        }

        if (texture && IsReservedTextureData(new ReadOnlySpan<byte>(mem->Data, (int)mem->Size)))
        {
            Native.bgfx_net_release(mem);
            ThrowReserved(fillName);
        }

        return mem;
    }

    internal static Native.Memory* Reference(
        HostBuffer source,
        uint offset,
        uint length,
        bool texture,
        string sourceName,
        string offsetName,
        string lengthName
    )
    {
        Limits.CheckSize(length, lengthName);
        using var slot = HostBuffers.Enter(source, sourceName, HostBuffers.Use.Reference);
        var data = slot.Pointer(offset, length, offsetName);
        if (texture)
        {
            CheckTextureData(new ReadOnlySpan<byte>(data, (int)length), sourceName);
        }

        slot.Retain();
        return Native.bgfx_make_ref_release(
            data,
            length,
            Native.bgfx_net_host_buffer_release_fn(),
            slot.Header
        );
    }

    internal static Native.Memory* VideoInit(
        VideoCodec codec,
        ReadOnlySpan<byte> parameterSets,
        VideoDecoderInitFlags flags,
        uint cachedAuBytes
    )
    {
        var header = (uint)sizeof(Native.VideoDecoderInit);
        var mem = Native.bgfx_alloc(header + (uint)parameterSets.Length);
        var init = (Native.VideoDecoderInit*)mem->Data;
        *init = default;
        init->Magic = VideoInitMagic;
        init->Codec = codec;
        init->ParameterSets = parameterSets.IsEmpty ? null : mem->Data + header;
        init->ParameterSetsSize = (uint)parameterSets.Length;
        init->CachedAuBytes = cachedAuBytes;
        init->Flags = (byte)flags;
        parameterSets.CopyTo(new Span<byte>(mem->Data + header, parameterSets.Length));
        return mem;
    }

    internal static Native.Memory* VideoFrame(
        long presentationTimeUs,
        ReadOnlySpan<byte> bitstream,
        ReadOnlySpan<VideoDecoderAu> accessUnits,
        VideoDecodeFrameFlags flags
    )
    {
        var header = (uint)((sizeof(Native.VideoDecoderFrame) + 7) & ~7);
        var total =
            header
            + (ulong)accessUnits.Length * (ulong)sizeof(VideoDecoderAu)
            + (ulong)bitstream.Length;
        Limits.CheckSize(total, nameof(bitstream));
        var aus = (uint)(accessUnits.Length * sizeof(VideoDecoderAu));
        var mem = Native.bgfx_alloc((uint)total);
        var frame = (Native.VideoDecoderFrame*)mem->Data;
        *frame = default;
        frame->Magic = VideoFrameMagic;
        frame->Aus = accessUnits.IsEmpty ? null : (VideoDecoderAu*)(mem->Data + header);
        frame->NumAus = (uint)accessUnits.Length;
        frame->Bitstream = bitstream.IsEmpty ? null : mem->Data + header + aus;
        frame->PresentationTimeUs = presentationTimeUs;
        frame->Flags = (byte)flags;
        MemoryMarshal.AsBytes(accessUnits).CopyTo(new Span<byte>(mem->Data + header, (int)aus));
        bitstream.CopyTo(new Span<byte>(mem->Data + header + aus, bitstream.Length));
        return mem;
    }

    private static void CheckTextureData(ReadOnlySpan<byte> data, string name)
    {
        if (IsReservedTextureData(data))
        {
            ThrowReserved(name);
        }
    }

    private static bool IsReservedTextureData(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4)
        {
            return false;
        }

        var magic = BinaryPrimitives.ReadUInt32LittleEndian(data);
        return magic is TextureMagic or VideoInitMagic or VideoFrameMagic;
    }

    [DoesNotReturn]
    private static void ThrowReserved(string name) =>
        throw new ArgumentException(
            "Texture data starts with a header bgfx reserves for its own descriptors (TEX\\0, VDI\\0 or VDF\\0).",
            name
        );
}
