namespace BgfxNet;

internal static unsafe partial class Layout
{
    internal static void Verify()
    {
        const int Capacity = 1024;
        var expected = stackalloc uint[Capacity];
        var actual = stackalloc uint[Capacity];
        var count = Expected(new Span<uint>(expected, Capacity));
        var native = (int)Native.bgfx_net_layout(actual, Capacity);
        if (native != count)
        {
            throw new InvalidOperationException(
                $"The native library describes {native} layout values, Bgfx.Net expects {count}; they were built from different Bgfx.Net or bgfx sources."
            );
        }

        for (var i = 0; i < count; i++)
        {
            if (expected[i] != actual[i])
            {
                throw new InvalidOperationException(
                    $"Interop layout value {i} differs: native {actual[i]}, managed {expected[i]}; they were built from different Bgfx.Net or bgfx sources."
                );
            }
        }
    }
}
