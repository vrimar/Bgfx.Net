using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using Xunit;

namespace BgfxNet.Tests;

public class AllocationTests
{
    private static readonly VertexLayout Layout = CreateLayout();

    [SkippableFact]
    public void SteadyStateFrameDoesNotAllocate()
    {
        Skip.If(
            typeof(Bgfx).Assembly.GetCustomAttribute<DebuggableAttribute>()?.IsJITOptimizerDisabled
                == true,
            "Only optimized code elides the value-type boxes in DbgTextHandler.AppendFormatted<T>; run in Release."
        );
        using var session = Noop.Start();
        var uniform = Bgfx.CreateUniform("u_params", UniformType.Vec4, 2);
        var sampler = Bgfx.CreateUniform("s_tex", UniformType.Sampler);
        var texture = Bgfx.CreateTexture2D(
            4,
            4,
            false,
            1,
            TextureFormat.RGBA8,
            TextureFlags.ReadBack | TextureFlags.BlitDst
        );
        var vertexBuffer = Bgfx.CreateVertexBuffer(new byte[Layout.Stride * 3], Layout);
        var state = new Context(uniform, sampler, texture, vertexBuffer);

        for (var i = 0; i < 4; i++)
        {
            RenderFrame(state, i);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        RenderFrame(state, 4);
        var after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(before, after);
    }

    private static void RenderFrame(Context c, int frame)
    {
        Span<Vector4> parameters = [new(frame), new(1)];
        Span<ushort> indices = [0, 1, 2];
        Span<Vertex> vertices = [default, default, default];
        var view = Matrix4x4.Identity;

        Bgfx.SetViewRect(0, 0, 0, 64, 64);
        Bgfx.SetViewClear(0, ClearFlags.Color | ClearFlags.Depth, 0x303030ff);
        Bgfx.SetViewTransform(0, view, view);
        Bgfx.Touch(0);
        Bgfx.SetTransform(view);
        Bgfx.SetUniform(c.Uniform, (ReadOnlySpan<Vector4>)parameters, 2);
        Bgfx.SetTexture(0, c.Sampler, c.Texture);
        Bgfx.SetVertexBuffer(0, c.VertexBuffer);
        Bgfx.SetIndexBuffer(indices);
        Bgfx.SetState(StateFlags.Default | Bgfx.StateBlendAlpha);
        Bgfx.Submit(0, default);

        if (Bgfx.TryBegin(out var encoder, forceNewEncoder: true))
        {
            encoder.SetVertexBuffer(0, (ReadOnlySpan<Vertex>)vertices, Layout);
            encoder.SetUniform(c.Uniform, parameters[0]);
            encoder.Submit(0, default);
            encoder.Dispose();
        }

        Bgfx.DbgTextClear();
        Bgfx.DbgTextPrintf(0, 1, 0x0f, $"frame {frame} at {frame * 0.5f:F1}");
        var readback = Bgfx.CreateHostBuffer(64);
        Bgfx.Read(new TextureRegion { Handle = c.Texture }, readback);
        Bgfx.Destroy(readback);
        Assert.False(
            Bgfx.TryCreateTexture2D(
                4,
                4,
                false,
                1,
                TextureFormat.RGBA8,
                TextureFlags.Rt | TextureFlags.ReadBack,
                SamplerFlags.None,
                out _
            )
        );

        _ = Bgfx.GetStats();
        Bgfx.Frame();
    }

    private readonly record struct Context(
        UniformHandle Uniform,
        UniformHandle Sampler,
        TextureHandle Texture,
        VertexBufferHandle VertexBuffer
    );

    private static VertexLayout CreateLayout()
    {
        var layout = new VertexLayout();
        layout
            .Begin()
            .Add(Attrib.Position, 3, AttribType.Float)
            .Add(Attrib.Color0, 4, AttribType.Uint8, true)
            .End();
        return layout;
    }

    private readonly record struct Vertex(Vector3 Position, uint Color);
}
