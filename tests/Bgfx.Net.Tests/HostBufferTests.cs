using Xunit;

namespace BgfxNet.Tests;

public class HostBufferTests
{
    [SkippableFact]
    public void WriteThrowsWhileAReadIsInFlight()
    {
        using var session = Noop.Start();
        var texture = Bgfx.CreateTexture2D(
            4,
            4,
            false,
            1,
            TextureFormat.RGBA8,
            TextureFlags.ReadBack | TextureFlags.BlitDst
        );
        var buffer = Bgfx.CreateHostBuffer(4 * 4 * 4);
        Bgfx.Read(new TextureRegion { Handle = texture }, buffer);

        Assert.Throws<InvalidOperationException>(() => buffer.Write([1, 2, 3]));

        Bgfx.Frame();
        Bgfx.Frame();
        buffer.Write([1, 2, 3]);
    }

    [SkippableFact]
    public void FailedReadKeepsRefusingTheCopy()
    {
        using var session = Noop.Start();
        var texture = Bgfx.CreateTexture2D(
            4,
            4,
            false,
            1,
            TextureFormat.RGBA8,
            TextureFlags.ReadBack | TextureFlags.BlitDst
        );
        var buffer = Bgfx.CreateHostBuffer(4 * 4 * 4);
        Bgfx.Read(new TextureRegion { Handle = texture }, buffer);
        Bgfx.Frame();
        Bgfx.Frame();

        Assert.False(buffer.TryCopyTo(new byte[64]));
        Assert.False(buffer.TryCopyTo(new byte[64]));
        Assert.Equal(ReadStatus.Failed, buffer.ReadStatus);
    }

    [SkippableFact]
    public void WriteThrowsWhileAReferencingUploadHoldsTheBuffer()
    {
        using var session = Noop.Start();
        var buffer = Bgfx.CreateHostBuffer(64);
        Bgfx.CreateIndexBuffer(buffer, 0, 64);

        Assert.Throws<InvalidOperationException>(() => buffer.Write([1, 2, 3]));

        Bgfx.Frame();
        Bgfx.Frame();
        buffer.Write([1, 2, 3]);
    }

    [SkippableFact]
    public void DestroyThrowsInsideTheOuterOfNestedFills()
    {
        using var session = Noop.Start();
        var buffer = Bgfx.CreateHostBuffer(16);

        buffer.Fill(
            static (outer, buffer) =>
            {
                buffer.Fill(static (_, _) => { }, 0);
                Assert.Throws<InvalidOperationException>(() => Bgfx.Destroy(buffer));
                outer.Fill(0xab);
            },
            buffer
        );
    }

    [SkippableFact]
    public void FillCannotHandItsBufferToBgfx()
    {
        using var session = Noop.Start();
        var buffer = Bgfx.CreateHostBuffer(64);

        buffer.Fill(
            static (_, buffer) =>
                Assert.Throws<InvalidOperationException>(() =>
                    Bgfx.CreateIndexBuffer(buffer, 0, 64)
                ),
            buffer
        );
    }

    [SkippableFact]
    public void OtherThreadsRefuseABufferWhileItIsFilledInsteadOfWaiting()
    {
        using var session = Noop.Start();
        var buffer = Bgfx.CreateHostBuffer(16);
        Exception? thrown = null;
        var returned = false;

        buffer.Fill(
            (_, buffer) =>
            {
                var other = new Thread(() => thrown = Record.Exception(() => buffer.Write([1])));
                other.Start();
                returned = other.Join(TimeSpan.FromSeconds(5));
            },
            buffer
        );

        Assert.True(returned);
        Assert.IsType<InvalidOperationException>(thrown);
    }

    [SkippableFact]
    public void TryDestroyDuringAFillFreesTheBufferWhenTheFillReturns()
    {
        using var session = Noop.Start(limits: new BgfxNetLimits { MaxHostBuffers = 1 });
        var buffer = Bgfx.CreateHostBuffer(16);
        var destroyed = false;

        buffer.Fill(
            (data, buffer) =>
            {
                destroyed = Bgfx.TryDestroy(buffer);
                data.Clear();
            },
            buffer
        );

        Assert.True(destroyed);
        Assert.False(Bgfx.IsLive(buffer));
        Bgfx.Destroy(Bgfx.CreateHostBuffer(16));
    }

    [SkippableFact]
    public void ExhaustedPoolNamesTheLimitToRaise()
    {
        using var session = Noop.Start(limits: new BgfxNetLimits { MaxHostBuffers = 1 });
        Bgfx.CreateHostBuffer(16);

        Assert.Equal(
            nameof(BgfxNetLimits.MaxHostBuffers),
            Assert.Throws<BgfxPoolExhaustedException>(() => Bgfx.CreateHostBuffer(16)).Limit
        );
    }

    [SkippableFact]
    public void WriteThrowsWhileAUniformReferenceHoldsTheBuffer()
    {
        using var session = Noop.Start();
        var uniform = Bgfx.CreateUniform("u_held", UniformType.Vec4);
        var buffer = Bgfx.CreateHostBuffer(16);
        Bgfx.SetUniformRef(uniform, buffer);

        Assert.Throws<InvalidOperationException>(() => buffer.Write([1, 2, 3]));

        for (var i = 0; i < 4; i++)
        {
            Bgfx.Frame();
        }

        buffer.Write([1, 2, 3]);
    }
}
