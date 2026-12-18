using System.Numerics;
using System.Runtime.InteropServices;
using Xunit;

namespace BgfxNet.Tests;

public class ArgumentTests
{
    [SkippableFact]
    public void ViewUniformSpanWithTheDefaultCountSendsOnlyTheUniformsElements()
    {
        using var session = Noop.Start();
        var uniform = Bgfx.CreateUniform("u_viewTint", UniformFreq.View, UniformType.Vec4);

        Bgfx.SetViewUniform(0, uniform, new[] { Vector4.One });
        Bgfx.Frame();
    }

    [SkippableFact]
    public void AddRefusesAnElementCountOutsideOneToFour()
    {
        Skip.IfNot(Noop.NativePresent, "bgfx native library not staged next to the tests.");
        var layout = new VertexLayout();
        layout.Begin();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            layout.Add(Attrib.Position, 0, AttribType.Float)
        );
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            layout.Add(Attrib.Position, 5, AttribType.Float)
        );
    }

    [SkippableFact]
    public void AddAfterEndThrows()
    {
        Skip.IfNot(Noop.NativePresent, "bgfx native library not staged next to the tests.");
        var layout = new VertexLayout();
        layout.Begin().Add(Attrib.Position, 3, AttribType.Float).End();

        Assert.Throws<InvalidOperationException>(() =>
            layout.Add(Attrib.Color0, 4, AttribType.Uint8, true)
        );
    }

    [SkippableFact]
    public void EmptyLayoutAndZeroInstanceStrideNeverReachBgfx()
    {
        using var session = Noop.Start();

        Assert.Throws<ArgumentException>(() => Bgfx.CreateDynamicVertexBuffer(4, default));
        Assert.Throws<ArgumentOutOfRangeException>(() => Bgfx.GetAvailInstanceDataBuffer(1, 0));
    }

    [Fact]
    public void UnknownTextureFormatIsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Bgfx.CalcTextureSize(out _, 4, 4, 1, false, false, 1, TextureFormat.Unknown)
        );
    }

    [SkippableFact]
    public void MarkerLongerThanTheCommandStreamCarriesIsRefused()
    {
        using var session = Noop.Start();

        Assert.Throws<ArgumentOutOfRangeException>(() => Bgfx.SetMarker(new string('m', 1023)));
    }

    [SkippableFact]
    public void UniformSetLargerThanTheCommandStreamCarriesIsRefused()
    {
        using var session = Noop.Start();
        var uniform = Bgfx.CreateUniform("u_bones", UniformType.Vec4, 1024);

        Assert.Throws<ArgumentException>(() =>
            Bgfx.SetUniform(uniform, new ReadOnlySpan<Vector4>(new Vector4[1024]))
        );
    }

    [SkippableFact]
    public void LayoutThatWasNotEndedNeverReachesBgfx()
    {
        using var session = Noop.Start();
        var layout = new VertexLayout();
        layout.Begin().Add(Attrib.Position, 3, AttribType.Float);

        Assert.Throws<ArgumentException>(() => Bgfx.CreateVertexBuffer(new byte[12], layout));
    }

    [SkippableFact]
    public void IndirectSubmitThrowsWhenTheRendererLacksDrawIndirect()
    {
        using var session = Noop.Start(capabilities: ~CapsFlags.DrawIndirect);
        var indirect = Bgfx.CreateIndirectBuffer(1);

        Assert.Throws<NotSupportedException>(() => Bgfx.Submit(0, default, indirect));
    }

    [SkippableFact]
    public void FormatFieldOutsideItsEnumIsRefused()
    {
        using var session = Noop.Start();
        var swapChain = new SwapChain { FormatColor = (TextureFormat)1000 };

        Assert.Throws<ArgumentOutOfRangeException>(() => Bgfx.Reset(ResetFlags.None, swapChain));
    }

    [SkippableFact]
    public void VertexConvertRefusesAnAttributeTheRunningRendererSizesPastTheStride()
    {
        Skip.IfNot(Noop.NativePresent, "bgfx native library not staged next to the tests.");
        var gl = new VertexLayout();
        gl.Begin(RendererType.OpenGL)
            .Add(Attrib.Position, 3, AttribType.Float)
            .Add(Attrib.TexCoord0, 3, AttribType.Half)
            .End();
        var source = new VertexLayout();
        source.Begin().Add(Attrib.Position, 3, AttribType.Float).End();

        var destination = new byte[gl.Stride + 2];

        Assert.Throws<ArgumentException>(() =>
            Bgfx.VertexConvert(
                gl,
                destination.AsSpan(0, gl.Stride),
                source,
                new byte[source.Stride]
            )
        );
    }

    [SkippableFact]
    public void LayoutRefusesAVertexPast65535Bytes()
    {
        Skip.IfNot(Noop.NativePresent, "bgfx native library not staged next to the tests.");
        var skipped = new VertexLayout();
        skipped.Begin();
        for (var i = 0; i < 257; i++)
        {
            skipped.Skip(255);
        }

        Assert.Throws<InvalidOperationException>(() => skipped.Skip(1));

        var added = new VertexLayout();
        added.Begin();
        for (var i = 0; i < 256; i++)
        {
            added.Skip(255);
        }

        added.Skip(250);
        Assert.Throws<InvalidOperationException>(() =>
            added.Add(Attrib.Position, 4, AttribType.Float)
        );
        Assert.Equal(65530, added.Stride);
    }

    [SkippableFact]
    public void SkipAfterEndThrows()
    {
        Skip.IfNot(Noop.NativePresent, "bgfx native library not staged next to the tests.");
        var layout = new VertexLayout();
        layout.Begin().Add(Attrib.Position, 3, AttribType.Float).End();

        Assert.Throws<InvalidOperationException>(() => layout.Skip(4));
    }

    [SkippableFact]
    public void ViewNameLongerThanTheCommandBufferGrowsIsRefused()
    {
        using var session = Noop.Start();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Bgfx.SetViewName(0, new string('v', 16385))
        );
    }

    [SkippableFact]
    public void SetImageUnbindsWithoutAFormat()
    {
        using var session = Noop.Start();

        Bgfx.SetImage(0, default, 0, Access.Read);
        Bgfx.Frame();
    }

    [SkippableFact]
    public void StateWithTwoValuesInOneFieldIsRefused()
    {
        using var session = Noop.Start();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Bgfx.SetState(StateFlags.Default | StateFlags.DepthTestAlways)
        );
    }

    [SkippableFact]
    public void ResetWithAnMsaaFieldPastX16IsRefused()
    {
        using var session = Noop.Start();

        Assert.Throws<ArgumentOutOfRangeException>(() => Bgfx.Reset(ResetFlags.MsaaMask));
    }

    [SkippableFact]
    public void IndependentBlendPastTheBlendTablesIsRefused()
    {
        using var session = Noop.Start();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Bgfx.SetState(StateFlags.WriteRgb | StateFlags.BlendIndependent, 0xffffffff)
        );
        Bgfx.SetState(StateFlags.WriteRgb, 0xffffffff);
    }

    [SkippableFact]
    public void InitRefusesResetAndSwapChainMsaaThatCombinePastX16()
    {
        Skip.IfNot(Noop.NativePresent, "bgfx native library not staged next to the tests.");
        var init = new Init
        {
            Type = RendererType.Noop,
            Reset = ResetFlags.MsaaX16,
            SwapChain = new SwapChain { Flags = SwapChainFlags.MsaaX4 },
        };

        var thrown = Record.Exception(() => Bgfx.Init(init));
        if (thrown is null)
        {
            Bgfx.Shutdown();
        }

        Assert.IsType<ArgumentOutOfRangeException>(thrown);
    }

    [SkippableFact]
    public void BuffersFromAFailedTransientPairCannotBeSet()
    {
        using var session = Noop.Start();
        var layout = new VertexLayout();
        layout.Begin().Add(Attrib.Position, 3, AttribType.Float).End();

        Assert.False(Bgfx.AllocTransientBuffers(out var vertices, layout, 100_000_000, out _, 3));
        Assert.Throws<InvalidOperationException>(() => Bgfx.SetVertexBuffer(0, vertices));
    }

    [SkippableFact]
    public void IsTextureValidAnswersForUnknownFormats()
    {
        using var session = Noop.Start();

        _ = Bgfx.IsTextureValid(
            0,
            false,
            1,
            TextureFormat.Unknown,
            TextureFlags.None,
            (SamplerFlags)0xc0
        );
    }

    [SkippableFact]
    public void ReservedFlagBitsAreRefused()
    {
        using var session = Noop.Start();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Bgfx.SetState(StateFlags.Default | StateBits.ReservedMask)
        );
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.RGBA8, TextureBits.ReservedMask)
        );
    }

    [SkippableFact]
    public void TransientFirstIndexPastTheBufferIsRefused()
    {
        using var session = Noop.Start();
        Bgfx.AllocTransientIndexBuffer(out var indices, 6);

        Assert.Throws<ArgumentOutOfRangeException>(() => Bgfx.SetIndexBuffer(indices, 7));
    }

    [SkippableFact]
    public void AddToALayoutThatWasNotBegunThrows()
    {
        Skip.IfNot(Noop.NativePresent, "bgfx native library not staged next to the tests.");
        var layout = new VertexLayout();

        Assert.Throws<InvalidOperationException>(() =>
            layout.Add(Attrib.Position, 3, AttribType.Float)
        );
    }

    [SkippableFact]
    public void CacheFromAnEndedFrameThrows()
    {
        using var session = Noop.Start();
        var scissor = Bgfx.SetScissor(0, 0, 4, 4);
        var transform = Bgfx.SetTransform(Matrix4x4.Identity);
        Bgfx.Frame();

        Assert.Throws<InvalidOperationException>(() => Bgfx.SetScissor(scissor));
        Assert.Throws<InvalidOperationException>(() => Bgfx.SetTransform(transform));
    }

    [SkippableFact]
    public void NulInATerminatedStringIsRefused()
    {
        using var session = Noop.Start();

        Assert.Throws<ArgumentException>(() =>
            Bgfx.CreateUniform("u_tint\0junk", UniformType.Vec4)
        );
    }

    [SkippableFact]
    public void StatsBgfxRewritesOnFrameThrowOffTheApiThread()
    {
        using var session = Noop.Start();
        var views = new ViewStats[4];
        var encoders = new EncoderStats[4];

        Assert.IsType<InvalidOperationException>(
            Task.Run(() => Record.Exception(() => Bgfx.GetViewStats(views))).Result
        );
        Assert.IsType<InvalidOperationException>(
            Task.Run(() => Record.Exception(() => Bgfx.GetEncoderStats(encoders))).Result
        );
    }

    [SkippableFact]
    public void ExternalTextureThrowsWhenTheRendererCannotWrapOne()
    {
        using var session = Noop.Start(capabilities: ~CapsFlags.TextureExternal);

        Assert.Throws<NotSupportedException>(() =>
            Bgfx.CreateTexture2DExternal(
                4,
                4,
                false,
                1,
                TextureFormat.RGBA8,
                TextureFlags.None,
                SamplerFlags.None,
                1
            )
        );
    }

    [SkippableFact]
    public void ClearDepthOutsideZeroToOneIsRefused()
    {
        using var session = Noop.Start();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Bgfx.SetViewClear(0, ClearFlags.Depth, depth: 2.0f)
        );
    }

    [SkippableFact]
    public void UniformSetAtAnotherFrequencyIsRefused()
    {
        using var session = Noop.Start();
        var perView = Bgfx.CreateUniform("u_perView", UniformFreq.View, UniformType.Vec4);

        Assert.Throws<ArgumentException>(() => Bgfx.SetUniform(perView, Vector4.One));
    }

    [SkippableFact]
    public void TopologyWritesIntoADestinationWhoseByteSizeExceeds32Bits()
    {
        using var session = Noop.Start();
        uint[] triangle = [0, 1, 2];
        var converted = new uint[3];
        var sorted = new uint[3];

        var written = Bgfx.TopologyConvert(
            TopologyConvert.TriStripFlipWinding,
            MemoryMarshal.CreateSpan(ref converted[0], 1 << 30),
            triangle
        );
        Bgfx.TopologySortTriList(
            TopologySort.DirectionFrontToBackMin,
            MemoryMarshal.CreateSpan(ref sorted[0], 1 << 30),
            Vector3.UnitZ,
            Vector3.Zero,
            new byte[36],
            12,
            triangle
        );

        Assert.Equal(3u, written);
        Assert.Equal([2u, 1u, 0u], converted);
        Assert.Equal(triangle, sorted);
    }
}
