using System.Runtime.InteropServices;
using Xunit;

namespace BgfxNet.Tests;

public class UploadTests
{
    [SkippableFact]
    public void TextureDescriptorMagicIsRefusedOnCreate()
    {
        using var session = Noop.Start();
        var data = new byte[64];
        "TEX\0"u8.CopyTo(data);

        Assert.Throws<ArgumentException>(() => Bgfx.CreateTexture(data));
    }

    [SkippableFact]
    public void TextureDescriptorMagicIsRefusedFromAHostBuffer()
    {
        using var session = Noop.Start();
        var buffer = Bgfx.CreateHostBuffer(64);
        buffer.Write("TEX\0"u8);

        Assert.Throws<ArgumentException>(() => Bgfx.CreateTexture(buffer, 0, 64));
    }

    [SkippableFact]
    public void FillThatThrowsDoesNotLeak()
    {
        var baseline = LiveAllocationsAfterSession(static () => { });
        var withThrow = LiveAllocationsAfterSession(static () =>
            Assert.Throws<InvalidOperationException>(() =>
                Bgfx.CreateIndexBuffer(
                    64,
                    static (_, _) => throw new InvalidOperationException("fill failed"),
                    0
                )
            )
        );

        Assert.Equal(baseline, withThrow);
    }

    [SkippableFact]
    public void EmptyIndexCopySetsNoIndicesSoTheDrawIsDiscarded()
    {
        using var session = Noop.Start();
        var layout = new VertexLayout();
        layout.Begin().Add(Attrib.Position, 3, AttribType.Float).End();
        Bgfx.SetVertexBuffer(0, Bgfx.CreateVertexBuffer(new byte[layout.Stride * 3], layout));

        Assert.Equal(0u, Bgfx.SetIndexBuffer(ReadOnlySpan<ushort>.Empty));
        Bgfx.Submit(0, default);
        Bgfx.Frame();
        Assert.Equal(0u, Bgfx.GetStats().NumDrawCallsPeak);
    }

    [SkippableFact]
    public void IndexBufferOf32BitIndicesThrowsWhenTheRendererLacksThem()
    {
        using var session = Noop.Start(capabilities: ~CapsFlags.Index32);

        Assert.Throws<NotSupportedException>(() =>
            Bgfx.CreateIndexBuffer(new byte[4], BufferFlags.Index32)
        );
    }

    [SkippableFact]
    public void UpdateRefusesATextureDestroyedDuringItsFill()
    {
        using var session = Noop.Start();
        var texture = Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.RGBA8);

        Assert.Throws<ArgumentException>(() =>
            Bgfx.UpdateTexture2D(
                texture,
                0,
                0,
                0,
                0,
                4,
                4,
                64,
                (_, handle) => Bgfx.Destroy(handle),
                texture
            )
        );
    }

    [SkippableFact]
    public void FrameThrowsInsideAFillCallback()
    {
        using var session = Noop.Start();

        Bgfx.CreateIndexBuffer(
            64,
            static (_, _) => Assert.Throws<InvalidOperationException>(() => Bgfx.Frame()),
            0
        );
    }

    [SkippableFact]
    public void FillThatResetsTheLayoutItWasGivenStillUploadsTheCheckedLayout()
    {
        using var session = Noop.Start();
        s_layout = new VertexLayout().Begin().Add(Attrib.Position, 4, AttribType.Float).End();

        var buffer = Bgfx.CreateDynamicVertexBuffer(
            64,
            static (data, _) =>
            {
                s_layout = default;
                data.Clear();
            },
            0,
            s_layout
        );
        Bgfx.Frame();
        Bgfx.Destroy(buffer);
    }

    private static VertexLayout s_layout;

    private static long LiveAllocationsAfterSession(Action body)
    {
        using var allocator = new CountingAllocator();
        using (Noop.Start(allocator: allocator.Interface))
        {
            body();
            Bgfx.Frame();
        }

        return allocator.Live;
    }

    private sealed class CountingAllocator : IDisposable
    {
        private static readonly ReallocFn Fn = Realloc;
        private static long s_live;
        private readonly IntPtr _block;

        public CountingAllocator()
        {
            s_live = 0;
            _block = Marshal.AllocHGlobal(2 * IntPtr.Size);
            Marshal.WriteIntPtr(_block, 0, _block + IntPtr.Size);
            Marshal.WriteIntPtr(_block, IntPtr.Size, Marshal.GetFunctionPointerForDelegate(Fn));
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr ReallocFn(
            IntPtr self,
            IntPtr ptr,
            nuint size,
            nuint align,
            IntPtr file,
            uint line
        );

        public nint Interface => _block;

        public long Live => Interlocked.Read(ref s_live);

        public void Dispose() => Marshal.FreeHGlobal(_block);

        private static IntPtr Realloc(
            IntPtr self,
            IntPtr ptr,
            nuint size,
            nuint align,
            IntPtr file,
            uint line
        )
        {
            if (size == 0)
            {
                if (ptr != IntPtr.Zero)
                {
                    Interlocked.Decrement(ref s_live);
                    Free(ptr);
                }

                return IntPtr.Zero;
            }

            var block = Alloc((long)size, (long)Math.Max(align, (nuint)16));
            if (ptr == IntPtr.Zero)
            {
                Interlocked.Increment(ref s_live);
                return block;
            }

            var copy = new byte[Math.Min((long)size, Marshal.ReadInt64(ptr, -16))];
            Marshal.Copy(ptr, copy, 0, copy.Length);
            Marshal.Copy(copy, 0, block, copy.Length);
            Free(ptr);
            return block;
        }

        private static IntPtr Alloc(long size, long align)
        {
            var raw = Marshal.AllocHGlobal((nint)(size + align + 16));
            var aligned = (IntPtr)(((long)raw + 16 + align - 1) & ~(align - 1));
            Marshal.WriteInt64(aligned, -16, size);
            Marshal.WriteIntPtr(aligned, -8, raw);
            return aligned;
        }

        private static void Free(IntPtr aligned) =>
            Marshal.FreeHGlobal(Marshal.ReadIntPtr(aligned, -8));
    }
}
