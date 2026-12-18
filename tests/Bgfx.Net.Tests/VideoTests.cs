using Xunit;

namespace BgfxNet.Tests;

public class VideoTests
{
    [SkippableFact]
    public void AccessUnitsMustCoverTheBitstream()
    {
        using var session = Noop.Start();
        VideoDecoderAu[] units = [new() { Size = 3, PtsUs = 0 }];

        Assert.Throws<ArgumentException>(() =>
            Bgfx.UpdateVideoTexture(default, 0, new byte[4], units)
        );
    }
}
