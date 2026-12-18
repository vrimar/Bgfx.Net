using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace BgfxNet;

public static unsafe partial class Bgfx
{
    /// <summary>Prints into the debug text buffer at character cell (<paramref name="x"/>, <paramref name="y"/>).</summary>
    /// <param name="x">Column.</param>
    /// <param name="y">Row.</param>
    /// <param name="attr">Color palette: background in the high nibble, foreground in the low one.</param>
    /// <param name="text">Interpolated text, formatted straight to UTF-8.</param>
    public static void DbgTextPrintf(
        ushort x,
        ushort y,
        byte attr,
        [InterpolatedStringHandlerArgument] ref DbgTextHandler text
    )
    {
        Threads.CheckApiThread();
        fixed (byte* p = text.Terminated())
        {
            Native.bgfx_net_dbg_text(x, y, attr, p);
        }
    }

    /// <summary>Prints <paramref name="text"/> into the debug text buffer.</summary>
    public static void DbgTextPrintf(ushort x, ushort y, byte attr, ReadOnlySpan<char> text)
    {
        var handler = new DbgTextHandler(text.Length, 0);
        handler.AppendFormatted(text);
        DbgTextPrintf(x, y, attr, ref handler);
    }

    /// <summary>Prints UTF-8 <paramref name="text"/> into the debug text buffer.</summary>
    public static void DbgTextPrintf(ushort x, ushort y, byte attr, ReadOnlySpan<byte> text)
    {
        var handler = new DbgTextHandler(text.Length, 0);
        handler.AppendUtf8(text);
        DbgTextPrintf(x, y, attr, ref handler);
    }

    /// <summary>Draws raw debug-text cells: <paramref name="height"/> rows of 2-byte cells, <paramref name="pitch"/> bytes apart.</summary>
    public static void DbgTextImage(
        ushort x,
        ushort y,
        ushort width,
        ushort height,
        ReadOnlySpan<byte> data,
        ushort pitch
    )
    {
        Threads.CheckApiThread();
        if (
            height > 0
            && width > 0
            && (ulong)(height - 1) * pitch + width * 2UL > (ulong)data.Length
        )
        {
            throw new ArgumentException(
                $"{height} rows of {width} cells at pitch {pitch} need more than {data.Length} bytes.",
                nameof(data)
            );
        }

        fixed (byte* p = data)
        {
            Native.bgfx_dbg_text_image(x, y, width, height, p, pitch);
        }
    }
}

/// <summary>
/// Formats debug text straight to UTF-8 inside the handler, which bgfx prints verbatim. Text past
/// 511 bytes is cut at a character boundary.
/// </summary>
[InterpolatedStringHandler]
public ref struct DbgTextHandler
{
    private const int InlineBytes = 512;

    private InlineBuffer _inline;
    private int _length;
    private bool _cut;

    /// <summary>Creates a handler; called by the compiler.</summary>
    public DbgTextHandler(int literalLength, int formattedCount)
    {
        _inline = default;
        _length = 0;
        _ = literalLength;
        _ = formattedCount;
    }

    /// <summary>Appends literal text.</summary>
    public void AppendLiteral(string value) => AppendFormatted(value.AsSpan());

    /// <summary>Appends characters.</summary>
    public void AppendFormatted(scoped ReadOnlySpan<char> value)
    {
        Span<byte> chunk = stackalloc byte[256];
        while (!value.IsEmpty)
        {
            var take = Math.Min(value.Length, 64);
            if (take < value.Length && char.IsHighSurrogate(value[take - 1]))
            {
                take--;
            }

            var written = Encoding.UTF8.GetBytes(value[..take], chunk);
            AppendUtf8(chunk[..written]);
            value = value[take..];
        }
    }

    /// <summary>Appends a string.</summary>
    public void AppendFormatted(string? value) => AppendFormatted(value.AsSpan());

    /// <summary>Appends a value, formatted to UTF-8 without allocating when it supports that.</summary>
    public void AppendFormatted<T>(T value, string? format = null)
    {
        if (value is IUtf8SpanFormattable)
        {
            Span<byte> scratch = stackalloc byte[128];
            if (((IUtf8SpanFormattable)value).TryFormat(scratch, out var written, format, null))
            {
                AppendUtf8(scratch[..written]);
                return;
            }
        }

        if (value is ISpanFormattable)
        {
            Span<char> scratch = stackalloc char[128];
            if (((ISpanFormattable)value).TryFormat(scratch, out var written, format, null))
            {
                AppendFormatted(scratch[..written]);
                return;
            }
        }

        AppendFormatted(
            value is IFormattable formattable
                ? formattable.ToString(format, null)
                : value?.ToString()
        );
    }

    /// <summary>Appends UTF-8 bytes.</summary>
    public void AppendUtf8(scoped ReadOnlySpan<byte> utf8)
    {
        if (_cut)
        {
            return;
        }

        var room = InlineBytes - 1 - _length;
        if (utf8.Length > room)
        {
            while (room > 0 && (utf8[room] & 0xc0) == 0x80)
            {
                room--;
            }

            utf8 = utf8[..room];
            _cut = true;
        }

        utf8.CopyTo(Buffer[_length..]);
        _length += utf8.Length;
    }

    [UnscopedRef]
    internal ReadOnlySpan<byte> Terminated()
    {
        Buffer[_length] = 0;
        return Buffer[..(_length + 1)];
    }

    [UnscopedRef]
    private Span<byte> Buffer => MemoryMarshal.CreateSpan(ref _inline[0], InlineBytes);

    [InlineArray(InlineBytes)]
    private struct InlineBuffer
    {
        private byte _element0;
    }
}
