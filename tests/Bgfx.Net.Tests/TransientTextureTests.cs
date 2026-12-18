using Xunit;

namespace BgfxNet.Tests;

public class TransientTextureTests
{
    private static TextureHandle AllocColor() =>
        Bgfx.AllocTransientTexture2D(4, 4, false, 1, TextureFormat.RGBA8, TextureFlags.Rt);

    [SkippableFact]
    public void TransientHandlesLastUntilTheNextFrame()
    {
        using var session = Noop.Start();
        var texture = AllocColor();
        var frameBuffer = Bgfx.AllocTransientFrameBuffer([texture]);

        Bgfx.Frame();

        Assert.False(Bgfx.IsLive(texture));
        Assert.False(Bgfx.IsLive(frameBuffer));
        Assert.Throws<ArgumentException>(() => Bgfx.SetViewFrameBuffer(0, frameBuffer));
        var again = AllocColor();
        Assert.True(Bgfx.IsLive(again));
        Assert.True(Bgfx.IsLive(Bgfx.AllocTransientFrameBuffer([again])));
    }

    [SkippableFact]
    public void TransientHandlesCannotBeDestroyedByTheCaller()
    {
        using var session = Noop.Start();
        var texture = AllocColor();
        var frameBuffer = Bgfx.AllocTransientFrameBuffer([texture]);

        Assert.Throws<InvalidOperationException>(() => Bgfx.Destroy(texture));
        Assert.Throws<InvalidOperationException>(() => Bgfx.TryDestroy(frameBuffer));
        Assert.True(Bgfx.IsLive(texture));
        Assert.True(Bgfx.IsLive(frameBuffer));
    }

    [SkippableFact]
    public void TransientFrameBuffersAndOwningFrameBuffersShareNoTexture()
    {
        using var session = Noop.Start();
        var held = Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.RGBA8, TextureFlags.Rt);
        var owned = Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.RGBA8, TextureFlags.Rt);
        Bgfx.AllocTransientFrameBuffer([held]);
        Bgfx.CreateFrameBuffer([owned], destroyTexture: true);

        Assert.Throws<InvalidOperationException>(() =>
            Bgfx.CreateFrameBuffer([held], destroyTexture: true)
        );
        Assert.Throws<InvalidOperationException>(() => Bgfx.AllocTransientFrameBuffer([owned]));
    }

    [SkippableFact]
    public void TransientTextureRefusesWhatWouldReachItOutsideItsViews()
    {
        using var session = Noop.Start();
        var color = AllocColor();
        var depth = Bgfx.AllocTransientTexture2D(
            4,
            4,
            false,
            1,
            TextureFormat.D24S8,
            TextureFlags.Rt
        );

        Assert.Equal(
            BgfxRefusal.Incompatible,
            Assert
                .Throws<BgfxRefusedException>(() =>
                    Bgfx.UpdateTexture2D(color, 0, 0, 0, 0, 4, 4, new byte[4 * 4 * 4])
                )
                .Reason
        );
        Assert.Equal(
            BgfxRefusal.Incompatible,
            Assert.Throws<BgfxRefusedException>(() => Bgfx.Clear(color)).Reason
        );
        Assert.Equal(
            BgfxRefusal.Incompatible,
            Assert
                .Throws<BgfxRefusedException>(() =>
                    Bgfx.CreateFrameBuffer(
                        new SwapChain
                        {
                            Nwh = 1,
                            Width = 4,
                            Height = 4,
                            Depth = depth,
                        }
                    )
                )
                .Reason
        );
    }
}
