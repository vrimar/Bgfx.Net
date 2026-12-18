using Xunit;

namespace BgfxNet.Tests;

public class SmokeTests
{
    [Fact]
    public void BufferHandleCarriesTheTagOfTheHandleItConvertsFrom()
    {
        BufferHandle fromVertex = default(VertexBufferHandle);
        BufferHandle fromIndex = default(IndexBufferHandle);

        Assert.Equal(BufferHandleType.VertexBuffer, fromVertex.Type);
        Assert.Equal(BufferHandleType.IndexBuffer, fromIndex.Type);
        Assert.NotEqual(fromVertex, fromIndex);
    }

    [SkippableFact]
    public void UnsetInitKeepsEveryCapability()
    {
        using var session = Noop.Start();

        Assert.True(Bgfx.GetCaps().Supported.HasFlag(CapsFlags.Compute));
    }
}
