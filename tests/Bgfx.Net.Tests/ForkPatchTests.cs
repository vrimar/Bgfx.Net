using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Xunit;

namespace BgfxNet.Tests;

public class ForkPatchTests
{
    [SkippableFact]
    public void UndersizedReadCapacityIsRefused()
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
        var buffer = Bgfx.CreateHostBuffer(4 * 4 * 4 - 1);
        var region = new TextureRegion { Handle = texture };

        Assert.Equal(
            BgfxRefusal.ReadCapacity,
            Assert.Throws<BgfxRefusedException>(() => Bgfx.Read(region, buffer)).Reason
        );
    }

    [SkippableFact]
    public void UndersizedBufferReadCapacityIsRefused()
    {
        using var session = Noop.Start();
        var source = Bgfx.CreateIndexBuffer(new byte[64], BufferFlags.ComputeRead);
        var buffer = Bgfx.CreateHostBuffer(64 - 1);

        Assert.Equal(
            BgfxRefusal.ReadCapacity,
            Assert
                .Throws<BgfxRefusedException>(() =>
                    Bgfx.Read(new BufferRegion { Handle = source }, buffer)
                )
                .Reason
        );
    }

    [SkippableFact]
    public void ReadFromTextureWithoutReadBackIsRefused()
    {
        using var session = Noop.Start();
        var texture = Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.RGBA8);
        var buffer = Bgfx.CreateHostBuffer(4 * 4 * 4);
        var region = new TextureRegion { Handle = texture };

        Assert.Equal(
            BgfxRefusal.ReadNotReadable,
            Assert.Throws<BgfxRefusedException>(() => Bgfx.Read(region, buffer)).Reason
        );
    }

    [SkippableFact]
    public void ShortUploadOnCreateIsRefused()
    {
        using var session = Noop.Start();
        var refused = Assert.Throws<BgfxRefusedException>(() =>
            Bgfx.CreateTexture2D(
                4,
                4,
                false,
                1,
                TextureFormat.RGBA8,
                TextureFlags.None,
                SamplerFlags.None,
                new byte[4 * 4 * 4 - 1]
            )
        );

        Assert.Equal(BgfxRefusal.TextureMemoryShort, refused.Reason);
    }

    [SkippableFact]
    public void FrameBufferWithMoreAttachmentsThanBgfxHoldsIsRefused()
    {
        using var session = Noop.Start();
        var attachments = new Attachment[Bgfx.GetCaps().Limits.MaxFBAttachments + 1];
        for (var i = 0; i < attachments.Length; i++)
        {
            var format = i == 0 ? TextureFormat.D24S8 : TextureFormat.RGBA8;
            attachments[i] = new Attachment
            {
                Handle = Bgfx.CreateTexture2D(4, 4, false, 1, format, TextureFlags.Rt),
                NumLayers = 1,
            };
        }

        Assert.Equal(
            BgfxRefusal.FrameBufferInvalid,
            Assert.Throws<BgfxRefusedException>(() => Bgfx.CreateFrameBuffer(attachments)).Reason
        );
    }

    [SkippableFact]
    public void FullHandlePoolIsRefused()
    {
        using var session = Noop.Start();
        for (var i = 0; i < Bgfx.GetCaps().Limits.MaxOcclusionQueries; i++)
        {
            Bgfx.CreateOcclusionQuery();
        }

        Assert.Equal(
            BgfxRefusal.HandleLimit,
            Assert.Throws<BgfxRefusedException>(() => Bgfx.CreateOcclusionQuery()).Reason
        );
    }

    [SkippableFact]
    public void GarbageShaderIsRefused()
    {
        using var session = Noop.Start();

        Assert.Equal(
            BgfxRefusal.ShaderInvalid,
            Assert.Throws<BgfxRefusedException>(() => Bgfx.CreateShader(new byte[16])).Reason
        );
    }

    [SkippableFact]
    public void EmptyUniformNameIsRefused()
    {
        using var session = Noop.Start();

        Assert.Equal(
            BgfxRefusal.NameInvalid,
            Assert
                .Throws<BgfxRefusedException>(() => Bgfx.CreateUniform("", UniformType.Vec4))
                .Reason
        );
    }

    [SkippableFact]
    public void UnsupportedTextureIsRefused()
    {
        using var session = Noop.Start();
        var flags = TextureFlags.Rt | TextureFlags.ReadBack;

        Assert.Equal(
            BgfxRefusal.TextureUnsupported,
            Assert
                .Throws<BgfxRefusedException>(() =>
                    Bgfx.CreateTexture3D(4, 4, 4, false, TextureFormat.RGBA8, flags)
                )
                .Reason
        );
    }

    [SkippableFact]
    public void OwningFrameBufferReportsWhyItsTextureWasRefused()
    {
        using var session = Noop.Start();

        Assert.Equal(
            BgfxRefusal.TextureUnsupported,
            Assert
                .Throws<BgfxRefusedException>(() =>
                    Bgfx.CreateFrameBuffer(4, 4, TextureFormat.RGBA8, TextureFlags.ReadBack)
                )
                .Reason
        );
    }

    [SkippableFact]
    public void RefusedTwinReturnsFalseAndLeavesNoReasonBehind()
    {
        using var session = Noop.Start();
        for (var i = 0; i < Bgfx.GetCaps().Limits.MaxDynamicIndexBuffers; i++)
        {
            Assert.True(Bgfx.TryCreateDynamicIndexBuffer(1, BufferFlags.None, out _));
        }

        Assert.False(Bgfx.TryCreateDynamicIndexBuffer(1, BufferFlags.None, out _));
        Assert.Equal(0u, bgfx_net_take_refusal(0, 0));
        Assert.Equal(
            BgfxRefusal.HandleLimit,
            Assert.Throws<BgfxRefusedException>(() => Bgfx.CreateDynamicIndexBuffer(1)).Reason
        );
    }

    [SkippableFact]
    public void DynamicBufferThatCannotGrowRefusesTheUpdateAndKeepsItsSize()
    {
        using var session = Noop.Start();
        var buffer = Bgfx.CreateDynamicIndexBuffer(8, BufferFlags.AllowResize);
        for (
            int i = Bgfx.GetStats().NumIndexBuffers;
            i < Bgfx.GetCaps().Limits.MaxIndexBuffers;
            i++
        )
        {
            Bgfx.CreateIndexBuffer(new byte[2]);
        }

        var grown = new byte[2 << 20];
        Assert.Equal(
            BgfxRefusal.HandleLimit,
            Assert.Throws<BgfxRefusedException>(() => Bgfx.Update(buffer, 0, grown)).Reason
        );
        Bgfx.Frame();
        Assert.Equal(
            BgfxRefusal.HandleLimit,
            Assert.Throws<BgfxRefusedException>(() => Bgfx.Update(buffer, 0, grown)).Reason
        );
        Bgfx.Update(buffer, 0, new byte[16]);
        Bgfx.Frame();
    }

    [SkippableFact]
    public void UpdateIgnoresAReasonAnEarlierCallLeftBehind()
    {
        using var session = Noop.Start();
        var buffer = Bgfx.CreateDynamicIndexBuffer(8, BufferFlags.AllowResize);
        Assert.Equal(ushort.MaxValue, bgfx_create_uniform(new byte[1], (int)UniformType.Vec4, 1));

        Bgfx.Update(buffer, 0, new byte[64]);
    }

    [SkippableFact]
    public void HeadlessInitWithASizeIsRefused()
    {
        Skip.IfNot(Noop.NativePresent, "bgfx native library not staged next to the tests.");
        var init = new Init();
        init.SwapChain.Width = 64;
        init.SwapChain.Height = 64;

        Assert.Equal(
            BgfxRefusal.InitHeadlessSize,
            Assert.Throws<BgfxRefusedException>(() => Bgfx.Init(init)).Reason
        );
    }

    [SkippableFact]
    public void AttachmentIndexPastTheLastIsRefused()
    {
        using var session = Noop.Start();
        var frameBuffer = Bgfx.CreateFrameBuffer([
            Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.RGBA8, TextureFlags.Rt),
        ]);

        Assert.Equal(
            ushort.MaxValue,
            bgfx_get_texture(frameBuffer.Idx, (byte)Bgfx.GetCaps().Limits.MaxFBAttachments)
        );
    }

    [SkippableFact]
    public void ShaderWithAUniformBgfxCannotCreateIsRefusedWhole()
    {
        using var session = Noop.Start();
        var grown = Bgfx.CreateUniform("u_grown", UniformType.Vec4);
        var shader = VertexShader(("u_grown", 4), ("u_first", 1), ("u_second", 1));
        var uniforms = (int)Bgfx.GetCaps().Limits.MaxUniforms - 1;
        for (int i = Bgfx.GetStats().NumUniforms; i < uniforms; i++)
        {
            Bgfx.CreateUniform($"u_fill{i}", UniformType.Vec4);
        }

        var shaders = Bgfx.GetStats().NumShaders;
        Assert.Equal(
            BgfxRefusal.HandleLimit,
            Assert.Throws<BgfxRefusedException>(() => Bgfx.CreateShader(shader)).Reason
        );
        Bgfx.Frame();
        Assert.Equal(shaders, Bgfx.GetStats().NumShaders);
        Assert.Equal(uniforms, Bgfx.GetStats().NumUniforms);
        Bgfx.GetUniformInfo(grown, out var info);
        Assert.Equal(1, info.Num);
        Assert.Equal(
            BgfxRefusal.HandleLimit,
            Assert.Throws<BgfxRefusedException>(() => Bgfx.CreateShader(shader)).Reason
        );
    }

    [SkippableFact]
    public void ShaderNeedingExactlyTheUniformHandlesLeftIsCreated()
    {
        using var session = Noop.Start();
        var existing = Bgfx.CreateUniform("u_existing", UniformType.Vec4);
        for (int i = Bgfx.GetStats().NumUniforms; i < Bgfx.GetCaps().Limits.MaxUniforms - 1; i++)
        {
            Bgfx.CreateUniform($"u_fill{i}", UniformType.Vec4);
        }

        Bgfx.CreateShader(VertexShader(("u_existing", 4), ("u_new", 1), ("u_new", 1)));
        Bgfx.GetUniformInfo(existing, out var info);
        Assert.Equal(4, info.Num);
    }

    [SkippableFact]
    public void DynamicVertexBufferRefusedForWantOfAHandleCreatesNoVertexLayout()
    {
        using var session = Noop.Start();
        var held = Layout(4);
        while (Bgfx.TryCreateDynamicVertexBuffer(1, held, BufferFlags.None, out _)) { }

        Bgfx.Frame();
        var layouts = Bgfx.GetStats().NumVertexLayouts;
        var fresh = Layout(8);
        for (var i = 0; i < 100; i++)
        {
            Assert.False(Bgfx.TryCreateDynamicVertexBuffer(1, fresh, BufferFlags.None, out _));
        }

        Bgfx.Frame();
        Assert.Equal(layouts, Bgfx.GetStats().NumVertexLayouts);
    }

    [SkippableFact]
    public void DynamicVertexBufferRefusedForWantOfALayoutKeepsNoBuffer()
    {
        using var session = Noop.Start();
        for (
            int i = Bgfx.GetStats().NumVertexLayouts;
            i < Bgfx.GetCaps().Limits.MaxVertexLayouts;
            i++
        )
        {
            Bgfx.CreateVertexLayout(Layout((byte)(i + 1)));
        }

        Assert.False(Bgfx.TryCreateDynamicVertexBuffer(1, Layout(200), BufferFlags.None, out _));
        Assert.Equal(0, Bgfx.GetStats().NumDynamicVertexBuffers);
    }

    [SkippableFact]
    public void TransientVertexBufferRefusedForWantOfALayoutHoldsNoBuffer()
    {
        using var session = Noop.Start();
        for (
            int i = Bgfx.GetStats().NumVertexLayouts;
            i < Bgfx.GetCaps().Limits.MaxVertexLayouts;
            i++
        )
        {
            Bgfx.CreateVertexLayout(Layout((byte)(i + 1)));
        }

        var fresh = Layout(200);
        var refused = Assert.Throws<BgfxRefusedException>(() =>
            Bgfx.SetVertexBuffer<byte>(0, new byte[fresh.Stride * 4], fresh)
        );
        Assert.Equal(BgfxRefusal.HandleLimit, refused.Reason);

        bgfx_alloc_transient_vertex_buffer(out var raw, 4, fresh);
        Assert.Equal(ushort.MaxValue, raw.Handle);
        Assert.Equal(0u, raw.Size);
        Bgfx.Frame();
    }

    private static VertexLayout Layout(byte skip)
    {
        var layout = new VertexLayout();
        layout.Begin().Add(Attrib.Position, 3, AttribType.Float).Skip(skip).End();
        return layout;
    }

    [SkippableFact]
    public void RenderTargetOnACubeFaceIsCreated()
    {
        using var session = Noop.Start();
        var cube = Bgfx.CreateTextureCube(4, false, 1, TextureFormat.RGBA8, TextureFlags.Rt);

        Bgfx.CreateFrameBuffer([
            new Attachment
            {
                Handle = cube,
                Layer = 3,
                NumLayers = 1,
            },
        ]);
    }

    [SkippableFact]
    public void UniformRedeclaredWithAnotherTypeIsRefused()
    {
        using var session = Noop.Start();
        Bgfx.CreateUniform("u_typed", UniformType.Mat4);

        Assert.Equal(
            BgfxRefusal.UniformTypeMismatch,
            Assert
                .Throws<BgfxRefusedException>(() => Bgfx.CreateUniform("u_typed", UniformType.Vec4))
                .Reason
        );
        Assert.Equal(
            BgfxRefusal.UniformTypeMismatch,
            Assert
                .Throws<BgfxRefusedException>(() => Bgfx.CreateShader(VertexShader(("u_typed", 1))))
                .Reason
        );
    }

    [SkippableFact]
    public void CompressedUpdateOffTheBlockGridIsRefused()
    {
        using var session = Noop.Start();
        var texture = Bgfx.CreateTexture2D(8, 8, false, 1, TextureFormat.BC1);

        Assert.Equal(
            BgfxRefusal.Incompatible,
            Assert
                .Throws<BgfxRefusedException>(() =>
                    Bgfx.UpdateTexture2D(texture, 0, 0, 2, 0, 4, 4, new byte[8])
                )
                .Reason
        );
    }

    [SkippableFact]
    public void ComputeBindingOutsideTheBufferIsRefused()
    {
        using var session = Noop.Start();
        var buffer = Bgfx.CreateIndexBuffer(new byte[512], BufferFlags.ComputeRead);

        Assert.Equal(
            BgfxRefusal.Incompatible,
            Assert
                .Throws<BgfxRefusedException>(() =>
                    Bgfx.SetBuffer(0, buffer, Access.Read, offset: 100)
                )
                .Reason
        );
        Assert.Equal(
            BgfxRefusal.OutOfRange,
            Assert
                .Throws<BgfxRefusedException>(() =>
                    Bgfx.SetBuffer(0, buffer, Access.Read, offset: 512)
                )
                .Reason
        );
    }

    private static byte[] VertexShader(params ReadOnlySpan<(string Name, int Num)> uniforms)
    {
        var stream = new MemoryStream();
        var writer = new BinaryWriter(stream);
        writer.Write("VSH\u000e"u8);
        writer.Write(0u);
        writer.Write(0u);
        writer.Write(0u);
        writer.Write(0u);
        writer.Write((ushort)uniforms.Length);
        foreach (var (name, num) in uniforms)
        {
            writer.Write(name);
            writer.Write((byte)UniformType.Vec4);
            writer.Write((ushort)num);
            writer.Write((ushort)0);
            writer.Write((ushort)1);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
        }

        writer.Write(0u);
        writer.Write((byte)0);
        return stream.ToArray();
    }

    [DllImport("bgfx")]
    private static extern ushort bgfx_get_texture(ushort handle, byte attachment);

    [SkippableFact]
    public void UpdateStartingPastADynamicBufferIsRefused()
    {
        using var session = Noop.Start();
        var indices = Bgfx.CreateDynamicIndexBuffer(8);
        var layout = new VertexLayout();
        layout.Begin().Add(Attrib.Position, 3, AttribType.Float).End();
        var vertices = Bgfx.CreateDynamicVertexBuffer(8, layout);

        Assert.Equal(
            BgfxRefusal.OutOfRange,
            Assert.Throws<BgfxRefusedException>(() => Bgfx.Update(indices, 9, new byte[4])).Reason
        );
        Assert.Equal(
            BgfxRefusal.OutOfRange,
            Assert.Throws<BgfxRefusedException>(() => Bgfx.Update(vertices, 9, new byte[12])).Reason
        );
    }

    [SkippableFact]
    public void TextureUpdatePastTheMipIsRefused()
    {
        using var session = Noop.Start();
        var texture = Bgfx.CreateTexture2D(16, 16, false, 1, TextureFormat.RGBA8);

        Assert.Equal(
            BgfxRefusal.OutOfRange,
            Assert
                .Throws<BgfxRefusedException>(() =>
                    Bgfx.UpdateTexture2D(texture, 0, 0, 8, 0, 16, 16, new byte[16 * 16 * 4])
                )
                .Reason
        );
    }

    [SkippableFact]
    public void TextureUpdateBgfxWouldDropIsRefused()
    {
        using var session = Noop.Start();
        var immutable = Bgfx.CreateTexture2D(
            4,
            4,
            false,
            1,
            TextureFormat.RGBA8,
            TextureFlags.None,
            SamplerFlags.None,
            new byte[4 * 4 * 4]
        );
        var mutable = Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.RGBA8);

        Assert.Equal(
            BgfxRefusal.TextureImmutable,
            Assert
                .Throws<BgfxRefusedException>(() =>
                    Bgfx.UpdateTexture2D(immutable, 0, 0, 0, 0, 4, 4, new byte[4 * 4 * 4])
                )
                .Reason
        );
        Assert.Equal(
            BgfxRefusal.TextureMemoryShort,
            Assert
                .Throws<BgfxRefusedException>(() =>
                    Bgfx.UpdateTexture2D(mutable, 0, 0, 0, 0, 4, 4, new byte[4 * 4 * 4 - 1])
                )
                .Reason
        );
    }

    [SkippableFact]
    public void ClearBgfxOnlyAssertsIsRefused()
    {
        using var session = Noop.Start();
        var depth = Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.D24S8, TextureFlags.Rt);
        var color = Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.RGBA8);

        Assert.Equal(
            BgfxRefusal.Incompatible,
            Assert.Throws<BgfxRefusedException>(() => Bgfx.Clear(depth)).Reason
        );
        Assert.Equal(
            BgfxRefusal.OutOfRange,
            Assert.Throws<BgfxRefusedException>(() => Bgfx.Clear(color, mip: 1)).Reason
        );
    }

    [SkippableFact]
    public void BlitBgfxOnlyAssertsIsRefused()
    {
        using var session = Noop.Start();
        var source = Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.RGBA8);
        var noBlitDst = Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.RGBA8);
        var readable = Bgfx.CreateIndexBuffer(new byte[64], BufferFlags.ComputeRead);
        var writable = Bgfx.CreateDynamicIndexBuffer(32, BufferFlags.ComputeWrite);

        Assert.Equal(
            BgfxRefusal.Incompatible,
            Assert
                .Throws<BgfxRefusedException>(() =>
                    Bgfx.Blit(
                        0,
                        new TextureRegion { Handle = noBlitDst },
                        new TextureRegion { Handle = source }
                    )
                )
                .Reason
        );
        Assert.Equal(
            BgfxRefusal.OutOfRange,
            Assert
                .Throws<BgfxRefusedException>(() =>
                    Bgfx.Blit(
                        0,
                        new BufferRegion { Handle = writable },
                        new BufferRegion { Handle = readable, Offset = 1024 }
                    )
                )
                .Reason
        );
    }

    [SkippableFact]
    public void TextureWiderThanTheLimitIsRefused()
    {
        using var session = Noop.Start();
        var width = (ushort)(Bgfx.GetCaps().Limits.MaxTextureSize + 1);

        Assert.Equal(
            BgfxRefusal.TextureUnsupported,
            Assert
                .Throws<BgfxRefusedException>(() =>
                    Bgfx.CreateTexture2D(width, 16, false, 1, TextureFormat.RGBA8)
                )
                .Reason
        );
    }

    [SkippableFact]
    public void SwapChainDepthThatIsNotADepthTargetIsRefused()
    {
        using var session = Noop.Start();
        var color = Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.RGBA8, TextureFlags.Rt);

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
                            Depth = color,
                        }
                    )
                )
                .Reason
        );
    }

    [SkippableFact]
    public void SwapChainKeepsItsDepthTextureAlive()
    {
        using var session = Noop.Start();
        var depth = Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.D24S8, TextureFlags.Rt);
        Bgfx.CreateFrameBuffer(
            new SwapChain
            {
                Nwh = 1,
                Width = 4,
                Height = 4,
                Depth = depth,
            }
        );

        Bgfx.Destroy(depth);
        Bgfx.Frame();
        Bgfx.Frame();
        var next = Bgfx.CreateTexture2D(4, 4, false, 1, TextureFormat.RGBA8);

        Assert.NotEqual(depth.Idx, next.Idx);
    }

    [SkippableFact]
    public void LayoutOverrideOfAnotherStrideIsRefusedOnTransientAndDynamicBuffers()
    {
        using var session = Noop.Start();
        var layout = new VertexLayout();
        layout.Begin().Add(Attrib.Position, 4, AttribType.Float).End();
        var wider = new VertexLayout();
        wider
            .Begin()
            .Add(Attrib.Position, 4, AttribType.Float)
            .Add(Attrib.Normal, 4, AttribType.Float)
            .End();
        var widerHandle = Bgfx.CreateVertexLayout(wider);
        Bgfx.AllocTransientVertexBuffer(out var transient, 4, layout);
        var dynamic = Bgfx.CreateDynamicVertexBuffer(4, layout);

        Assert.Equal(
            BgfxRefusal.Incompatible,
            Assert
                .Throws<BgfxRefusedException>(() =>
                    Bgfx.SetVertexBuffer(0, transient, 0, uint.MaxValue, widerHandle)
                )
                .Reason
        );
        Assert.Equal(
            BgfxRefusal.Incompatible,
            Assert
                .Throws<BgfxRefusedException>(() =>
                    Bgfx.SetVertexBuffer(0, dynamic, 0, uint.MaxValue, widerHandle)
                )
                .Reason
        );
    }

    [SkippableFact]
    public void BuffersPast4GiBAreRefused()
    {
        using var session = Noop.Start();
        var layout = new VertexLayout();
        layout.Begin().Add(Attrib.Position, 4, AttribType.Float).End();

        Assert.Equal(
            BgfxRefusal.OutOfRange,
            Assert
                .Throws<BgfxRefusedException>(() =>
                    Bgfx.CreateDynamicVertexBuffer(0x1000_0001u, layout)
                )
                .Reason
        );
        Assert.Equal(
            BgfxRefusal.OutOfRange,
            Assert
                .Throws<BgfxRefusedException>(() => Bgfx.CreateDynamicIndexBuffer(0x8000_0000u))
                .Reason
        );
        Assert.Equal(
            BgfxRefusal.OutOfRange,
            Assert
                .Throws<BgfxRefusedException>(() => Bgfx.CreateIndirectBuffer(0x0800_0000u))
                .Reason
        );
    }

    [SkippableFact]
    public void TextureUpdatePitchShorterThanARowIsRefused()
    {
        using var session = Noop.Start();
        var texture = Bgfx.CreateTexture2D(16, 16, false, 1, TextureFormat.RGBA8);

        Assert.Equal(
            BgfxRefusal.OutOfRange,
            Assert
                .Throws<BgfxRefusedException>(() =>
                    Bgfx.UpdateTexture2D(texture, 0, 0, 0, 0, 16, 16, new byte[64], pitch: 0)
                )
                .Reason
        );
    }

    [SkippableFact]
    public void InstanceStridePastWhatADrawTakesIsRefused()
    {
        using var session = Noop.Start();
        var layout = new VertexLayout();
        layout.Begin().Add(Attrib.TexCoord0, 4, AttribType.Float).Skip(255).End();
        var vertices = Bgfx.CreateVertexBuffer(new byte[layout.Stride], layout);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Bgfx.AllocInstanceDataBuffer(out _, 1, 272)
        );
        Assert.Throws<ArgumentException>(() =>
            Bgfx.SetInstanceDataBuffer<WideInstance>(new WideInstance[1])
        );
        Assert.Equal(
            BgfxRefusal.Incompatible,
            Assert
                .Throws<BgfxRefusedException>(() => Bgfx.SetInstanceDataBuffer(vertices, 0, 1))
                .Reason
        );
    }

    [InlineArray(17)]
    private struct WideInstance
    {
        private Vector4 _element;
    }

    [DllImport("bgfx")]
    private static extern uint bgfx_net_take_refusal(nint message, uint capacity);

    [DllImport("bgfx")]
    private static extern ushort bgfx_create_uniform(byte[] name, int type, ushort num);

    [DllImport("bgfx")]
    private static extern void bgfx_alloc_transient_vertex_buffer(
        out RawTransientVertexBuffer tvb,
        uint num,
        in VertexLayout layout
    );

    [StructLayout(LayoutKind.Sequential)]
    private struct RawTransientVertexBuffer
    {
        public nint Data;
        public uint Size;
        public uint StartVertex;
        public ushort Stride;
        public ushort Handle;
        public ushort LayoutHandle;
    }
}
