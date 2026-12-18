using System.Runtime.InteropServices;
using System.Text;

namespace BgfxNet;

internal unsafe ref struct Utf8Buffer
{
    internal const int StackBytes = 256;

    private Span<byte> _bytes;
    private byte* _native;

    public readonly int Length => _bytes.Length - 1;

    public static Utf8Buffer Encode(ReadOnlySpan<char> text, Span<byte> stack)
    {
        var buffer = default(Utf8Buffer);
        var max =
            text.Length <= (stack.Length - 1) / 3
                ? stack.Length - 1
                : Encoding.UTF8.GetByteCount(text);
        var target = buffer.Rent(max + 1, stack);
        var written = Encoding.UTF8.GetBytes(text, target);
        target[written] = 0;
        buffer._bytes = target[..(written + 1)];
        return buffer;
    }

    public static Utf8Buffer Terminate(ReadOnlySpan<byte> utf8, Span<byte> stack)
    {
        var buffer = default(Utf8Buffer);
        var target = buffer.Rent(utf8.Length + 1, stack);
        utf8.CopyTo(target);
        target[utf8.Length] = 0;
        buffer._bytes = target[..(utf8.Length + 1)];
        return buffer;
    }

    public readonly ref byte GetPinnableReference() => ref MemoryMarshal.GetReference(_bytes);

    public void Dispose()
    {
        if (_native != null)
        {
            NativeMemory.Free(_native);
            _native = null;
        }

        _bytes = default;
    }

    private Span<byte> Rent(int length, Span<byte> stack)
    {
        if (length <= stack.Length)
        {
            return stack[..length];
        }

        _native = (byte*)NativeMemory.Alloc((nuint)length);
        return new Span<byte>(_native, length);
    }
}
