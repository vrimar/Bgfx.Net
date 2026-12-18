using System.Runtime.CompilerServices;
using Xunit;

namespace BgfxNet.Tests;

public class HandleTests
{
    [SkippableFact]
    public void DestroyedHandleThrowsEvenAfterItsIndexIsReused()
    {
        using var session = Noop.Start();
        var first = Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.RGBA8);
        Bgfx.Destroy(first);
        Bgfx.Frame();
        Bgfx.Frame();
        var second = Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.RGBA8);

        Assert.Equal(first.Idx, second.Idx);
        Assert.Throws<ArgumentException>(() => Bgfx.SetName(first, "stale"));
        Bgfx.SetName(second, "live");
    }

    [SkippableFact]
    public void HandlesFromBeforeShutdownStayInvalidAfterTheNextInit()
    {
        TextureHandle texture;
        HostBuffer buffer;
        using (Noop.Start())
        {
            texture = Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.RGBA8);
            buffer = Bgfx.CreateHostBuffer(16);
        }

        using var session = Noop.Start();
        var reused = Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.RGBA8);
        Bgfx.CreateHostBuffer(16);

        Assert.Equal(texture.Idx, reused.Idx);
        Assert.Throws<ArgumentException>(() => Bgfx.SetName(texture, "stale"));
        Assert.Throws<ArgumentException>(() => buffer.Write([1]));
    }

    [SkippableFact]
    public void ForgedBitsDoNotRestoreAHandle()
    {
        using var session = Noop.Start();
        var texture = Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.RGBA8);

        Assert.True(TextureHandle.TryFromBits(texture.Bits, out var restored));
        Assert.Equal(texture, restored);
        Assert.False(TextureHandle.TryFromBits(texture.Bits + (1UL << 32), out _));
        Assert.False(TextureHandle.TryFromBits(texture.Bits + 1, out _));
    }

    [SkippableFact]
    public void SameNameUniformSurvivesOneDestroy()
    {
        using var session = Noop.Start();
        var a = Bgfx.CreateUniform("u_color", UniformType.Vec4);
        var b = Bgfx.CreateUniform("u_color", UniformType.Vec4);

        Assert.Equal(a, b);
        Bgfx.Destroy(a);
        Bgfx.SetUniform(b, new System.Numerics.Vector4(1));
        Bgfx.Destroy(b);
        Assert.Throws<ArgumentException>(() => Bgfx.SetUniform(b, new System.Numerics.Vector4(1)));
    }

    [SkippableFact]
    public void TextureOwnedByFrameBufferDiesWithIt()
    {
        using var session = Noop.Start();
        var texture = Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.RGBA8, TextureFlags.Rt);
        var frameBuffer = Bgfx.CreateFrameBuffer([texture], destroyTexture: true);
        Bgfx.SetName(texture, "owned");

        Bgfx.Destroy(frameBuffer);

        Assert.Throws<ArgumentException>(() => Bgfx.SetName(texture, "owned"));
    }

    [SkippableFact]
    public void TextureOwnedByFrameBufferCannotBeDestroyedByTheCaller()
    {
        using var session = Noop.Start();
        var texture = Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.RGBA8, TextureFlags.Rt);
        Bgfx.CreateFrameBuffer([texture], destroyTexture: true);

        Assert.Throws<InvalidOperationException>(() => Bgfx.Destroy(texture));
        Assert.Throws<InvalidOperationException>(() => Bgfx.TryDestroy(texture));
    }

    [SkippableFact]
    public void TryDestroyReturnsFalseForWhatIsNotLive()
    {
        using var session = Noop.Start();
        var texture = Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.RGBA8);
        var forged = Unsafe.BitCast<ulong, TextureHandle>(texture.Bits + (1UL << 32));

        Assert.False(Bgfx.TryDestroy(default(TextureHandle)));
        Assert.False(Bgfx.TryDestroy(forged));
        Assert.True(Bgfx.IsLive(texture));
        Assert.True(Bgfx.TryDestroy(texture));
        Assert.False(Bgfx.IsLive(texture));
        Assert.False(Bgfx.TryDestroy(texture));
    }

    [SkippableFact]
    public void TryDestroyAfterShutdownReturnsFalse()
    {
        TextureHandle texture;
        FrameBufferHandle frameBuffer;
        using (Noop.Start())
        {
            texture = Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.RGBA8);
            frameBuffer = Bgfx.CreateFrameBuffer(4, 4, TextureFormat.RGBA8);
        }

        Assert.False(Bgfx.IsLive(texture));
        Assert.False(Bgfx.TryDestroy(texture));
        Assert.False(Bgfx.TryDestroy(frameBuffer));
    }

    [SkippableFact]
    public void GenericCodeDestroysThroughTheHandleType()
    {
        using var session = Noop.Start();
        var texture = Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.RGBA8, TextureFlags.Rt);
        var frameBuffer = Bgfx.CreateFrameBuffer([texture], destroyTexture: true);
        var buffer = Bgfx.CreateHostBuffer(16);
        var uniform = Bgfx.CreateUniform("u_generic", UniformType.Vec4);

        Assert.True(TryDestroy(frameBuffer));
        Assert.False(IsLive(texture));
        Assert.True(TryDestroy(buffer));
        Assert.False(IsLive(buffer));
        Destroy(uniform);
        Assert.False(IsLive(uniform));
    }

    private static bool IsLive<T>(T handle)
        where T : struct, IBgfxHandle<T> => T.IsLive(handle);

    private static void Destroy<T>(T handle)
        where T : struct, IBgfxHandle<T> => T.Destroy(handle);

    private static bool TryDestroy<T>(T handle)
        where T : struct, IBgfxHandle<T> => T.TryDestroy(handle);

    [SkippableFact]
    public void SharedDepthTextureLivesUntilItsLastFrameBufferGoes()
    {
        using var session = Noop.Start();
        var depth = Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.D24S8, TextureFlags.Rt);
        var owner = Bgfx.CreateFrameBuffer(
            [Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.RGBA8, TextureFlags.Rt), depth],
            destroyTexture: true
        );
        var other = Bgfx.CreateFrameBuffer([
            Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.RGBA8, TextureFlags.Rt),
            depth,
        ]);

        Bgfx.Destroy(owner);
        Bgfx.SetName(depth, "shared");

        Bgfx.Destroy(other);
        Assert.Throws<ArgumentException>(() => Bgfx.SetName(depth, "shared"));
    }

    [SkippableFact]
    public void InitOverwritesAStructWhoseHandleWasDestroyed()
    {
        using var session = Noop.Start();
        var first = Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.RGBA8, TextureFlags.Rt);
        var second = Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.RGBA8, TextureFlags.Rt);
        var attachment = new Attachment();
        attachment.Init(first);
        Bgfx.Destroy(first);

        attachment.Init(second);

        Assert.Equal(second, attachment.Handle);
    }

    [SkippableFact]
    public void BufferRegionFromATextureKeepsItsBuffer()
    {
        using var session = Noop.Start();
        var texture = Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.RGBA8);
        BufferHandle buffer = Bgfx.CreateDynamicIndexBuffer(64, BufferFlags.ComputeReadWrite);
        var region = new BufferRegion { Handle = buffer };

        region.Init(new TextureRegion { Handle = texture });

        Assert.Equal(buffer, region.Handle);
    }

    [Fact]
    public void GenerationOutlastsSixteenBitsOfReuse()
    {
        var pool = new HandlePool(1, refCounted: false, "texture", previous: null);
        var first = pool.Register(0);
        pool.TryDestroy(first, out _);
        for (var i = 0; i < ushort.MaxValue; i++)
        {
            pool.TryDestroy(pool.Register(0), out _);
        }

        pool.Register(0);

        Assert.False(pool.IsLive(first));
    }
}
