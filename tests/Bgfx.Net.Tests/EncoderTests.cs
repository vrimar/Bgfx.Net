using Xunit;

namespace BgfxNet.Tests;

public class EncoderTests
{
    [SkippableFact]
    public void SecondDisposeOfACopyDoesNothing()
    {
        using var session = Noop.Start();
        Assert.True(Bgfx.TryBegin(out var encoder, forceNewEncoder: true));
        var copy = encoder;

        encoder.Dispose();
        copy.Dispose();

        var threw = false;
        try
        {
            copy.Touch(0);
        }
        catch (InvalidOperationException)
        {
            threw = true;
        }

        Assert.True(threw);
        Bgfx.Frame();
    }

    [SkippableFact]
    public void FrameThrowsWhileThisThreadHoldsAnEncoder()
    {
        using var session = Noop.Start();
        Assert.True(Bgfx.TryBegin(out var encoder, forceNewEncoder: true));
        try
        {
            Assert.Throws<InvalidOperationException>(() => Bgfx.Frame());
        }
        finally
        {
            encoder.Dispose();
        }

        Bgfx.Frame();
    }

    [SkippableFact]
    public void TryBeginFailsOncePoolIsExhausted()
    {
        using var session = Noop.Start();

        var held = BeginUntilExhausted(0);

        Assert.InRange(held, 1, 63);
        Bgfx.Frame();
        Assert.True(Bgfx.TryBegin(out var again, forceNewEncoder: true));
        again.Dispose();
    }

    private static int BeginUntilExhausted(int depth)
    {
        if (!Bgfx.TryBegin(out var encoder, forceNewEncoder: true))
        {
            return depth;
        }

        try
        {
            return BeginUntilExhausted(depth + 1);
        }
        finally
        {
            encoder.Dispose();
        }
    }
}
