using System.Diagnostics.CodeAnalysis;

namespace BgfxNet;

internal static class Limits
{
    internal static uint MaxViews;
    internal static uint MaxTextureSamplers;
    internal static uint MaxComputeBindings;
    internal static uint MaxVertexStreams;
    internal static uint MaxInstanceData;
    internal const uint CubeSides = 6;

    internal static uint FrameBufferAttachments;
    internal static uint ColorPalette;

    private static CapsFlags s_supported;

    internal static void Set(in Caps caps)
    {
        MaxViews = caps.Limits.MaxViews;
        MaxTextureSamplers = caps.Limits.MaxTextureSamplers;
        MaxComputeBindings = caps.Limits.MaxComputeBindings;
        MaxVertexStreams = caps.Limits.MaxVertexStreams;
        MaxInstanceData = caps.Limits.MaxInstanceData;
        ColorPalette = Native.bgfx_net_color_palette_size();
        FrameBufferAttachments = Native.bgfx_net_max_frame_buffer_attachments();
        s_supported = caps.Supported;
    }

    internal static void Clear()
    {
        MaxViews =
            MaxTextureSamplers =
            MaxComputeBindings =
            MaxVertexStreams =
            MaxInstanceData =
            FrameBufferAttachments =
            ColorPalette =
                0;
        s_supported = 0;
    }

    internal static void CheckIndex32(bool index32)
    {
        if (index32 && (s_supported & CapsFlags.Index32) == 0)
        {
            ThrowNoIndex32();
        }
    }

    internal static void CheckSupported(CapsFlags caps)
    {
        if ((s_supported & caps) != caps)
        {
            ThrowUnsupported(caps);
        }
    }

    internal static void CheckView(ushort id, string name)
    {
        if (id >= MaxViews)
        {
            ThrowBeyondCaps(id, MaxViews, name);
        }
    }

    internal static void CheckIndex(uint value, uint limit, string name)
    {
        if (value >= limit)
        {
            ThrowBeyondCaps(value, limit, name);
        }
    }

    internal static void CheckEnum(uint value, uint count, string name)
    {
        if (value >= count)
        {
            ThrowOutOfRange(value, count, name);
        }
    }

    internal static uint EnumField(uint value, uint count, string name)
    {
        CheckEnum(value, count, name);
        return value;
    }

    internal static void CheckTextureFormat(TextureFormat format, string name)
    {
        CheckEnum((uint)format, (uint)TextureFormat.Count, name);
        if (format is TextureFormat.Unknown or TextureFormat.UnknownDepth)
        {
            ThrowNoTextureFormat(format, name);
        }
    }

    internal static void CheckTextureFormat(TextureFormat? format, string name)
    {
        if (format is { } value)
        {
            CheckTextureFormat(value, name);
        }
    }

    internal static TextureFormat TextureFormatField(TextureFormat format, string name)
    {
        if (format != TextureFormat.Count)
        {
            CheckTextureFormat(format, name);
        }

        return format;
    }

    internal static byte Count8(int length, string name)
    {
        if ((uint)length > byte.MaxValue)
        {
            ThrowOutOfRange((uint)length, byte.MaxValue + 1u, name);
        }

        return (byte)length;
    }

    internal static ushort Count16(int length, string name)
    {
        if ((uint)length > ushort.MaxValue)
        {
            ThrowOutOfRange((uint)length, ushort.MaxValue + 1u, name);
        }

        return (ushort)length;
    }

    internal static void CheckFlagField(
        ulong bits,
        int shift,
        ulong mask,
        ulong valid,
        string field,
        string name
    )
    {
        var value = (bits >> shift) & mask;
        if (((valid >> (int)value) & 1) == 0)
        {
            ThrowFlagField(value, shift, field, name);
        }
    }

    internal static void CheckReservedBits(ulong bits, ulong reserved, string name)
    {
        if ((bits & reserved) != 0)
        {
            ThrowReservedBits(bits & reserved, name);
        }
    }

    internal static void CheckUnitRange(float value, string name)
    {
        if (!(value >= 0f && value <= 1f))
        {
            throw new ArgumentOutOfRangeException(name, value, "Must be between 0 and 1.");
        }
    }

    internal static void CheckNoNul(ReadOnlySpan<char> text, string name)
    {
        if (text.Contains('\0'))
        {
            ThrowNul(name);
        }
    }

    internal static void CheckNoNul(ReadOnlySpan<byte> utf8, string name)
    {
        if (utf8.Contains((byte)0))
        {
            ThrowNul(name);
        }
    }

    internal static void CheckUtf8Length(int length, int max, string name)
    {
        if (length > max)
        {
            ThrowTooLong(length, max, name);
        }
    }

    internal static void CheckSize(ulong size, string name)
    {
        if (size == 0 || size > int.MaxValue)
        {
            ThrowSize(size, name);
        }
    }

    internal static void CheckRange(uint offset, uint length, uint size, string name)
    {
        if ((ulong)offset + length > size)
        {
            ThrowRange(offset, length, size, name);
        }
    }

    [DoesNotReturn]
    private static void ThrowBeyondCaps(uint value, uint limit, string name)
    {
        Session.CheckOpen();
        ThrowOutOfRange(value, limit, name);
    }

    [DoesNotReturn]
    private static void ThrowOutOfRange(uint value, uint limit, string name) =>
        throw new ArgumentOutOfRangeException(name, value, $"Must be less than {limit}.");

    [DoesNotReturn]
    private static void ThrowNoTextureFormat(TextureFormat format, string name) =>
        throw new ArgumentOutOfRangeException(name, format, "Names no texture format.");

    [DoesNotReturn]
    private static void ThrowFlagField(ulong value, int shift, string field, string name) =>
        throw new ArgumentOutOfRangeException(
            name,
            $"Its {field} field, at bit {shift}, holds {value}, which names no {field} value."
        );

    [DoesNotReturn]
    private static void ThrowReservedBits(ulong bits, string name) =>
        throw new ArgumentOutOfRangeException(
            name,
            $"Sets bgfx's reserved bits 0x{bits:x}, which only bgfx itself may set."
        );

    [DoesNotReturn]
    private static void ThrowNul(string name) =>
        throw new ArgumentException(
            "Must not contain U+0000; bgfx reads the text up to the first one.",
            name
        );

    [DoesNotReturn]
    private static void ThrowTooLong(int length, int max, string name) =>
        throw new ArgumentOutOfRangeException(
            name,
            length,
            $"Must be at most {max} bytes of UTF-8."
        );

    [DoesNotReturn]
    private static void ThrowSize(ulong size, string name) =>
        throw new ArgumentOutOfRangeException(name, size, "Must hold between 1 byte and 2 GiB.");

    [DoesNotReturn]
    private static void ThrowRange(uint offset, uint length, uint size, string name) =>
        throw new ArgumentOutOfRangeException(
            name,
            $"{offset} + {length} bytes exceeds the {size}-byte buffer."
        );

    [DoesNotReturn]
    private static void ThrowNoIndex32() =>
        throw new NotSupportedException("The renderer has no 32-bit indices (CapsFlags.Index32).");

    [DoesNotReturn]
    private static void ThrowUnsupported(CapsFlags caps)
    {
        Session.CheckOpen();
        throw new NotSupportedException($"The renderer lacks CapsFlags.{caps & ~s_supported}.");
    }
}
