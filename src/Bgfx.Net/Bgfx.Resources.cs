namespace BgfxNet;

public static unsafe partial class Bgfx
{
    /// <summary>Creates a frame buffer with one texture bgfx owns and destroys with it.</summary>
    /// <exception cref="BgfxRefusedException">bgfx refused; <see cref="BgfxRefusedException.Reason"/> says why.</exception>
    public static FrameBufferHandle CreateFrameBuffer(
        ushort width,
        ushort height,
        TextureFormat format,
        TextureFlags textureFlags = TextureFlags.None,
        SamplerFlags samplerFlags = SamplerFlags.UClamp | SamplerFlags.VClamp
    )
    {
        using var session = Session.Enter();
        Limits.CheckTextureFormat(format, nameof(format));
        var flags = FlagFields.CheckSplit(
            textureFlags,
            samplerFlags,
            nameof(textureFlags),
            nameof(samplerFlags)
        );
        Refusals.Discard();
        return Handles.RegisterOwningFrameBuffer(
            Native.bgfx_create_frame_buffer(width, height, format, flags)
        );
    }

    /// <summary>Creates a frame buffer sized relative to the back buffer, with one texture bgfx owns.</summary>
    /// <exception cref="BgfxRefusedException">bgfx refused; <see cref="BgfxRefusedException.Reason"/> says why.</exception>
    public static FrameBufferHandle CreateFrameBuffer(
        BackbufferRatio ratio,
        TextureFormat format,
        TextureFlags textureFlags = TextureFlags.None,
        SamplerFlags samplerFlags = SamplerFlags.UClamp | SamplerFlags.VClamp
    )
    {
        using var session = Session.Enter();
        Limits.CheckEnum((uint)ratio, (uint)BackbufferRatio.Count, nameof(ratio));
        Limits.CheckTextureFormat(format, nameof(format));
        var flags = FlagFields.CheckSplit(
            textureFlags,
            samplerFlags,
            nameof(textureFlags),
            nameof(samplerFlags)
        );
        Refusals.Discard();
        return Handles.RegisterOwningFrameBuffer(
            Native.bgfx_create_frame_buffer_scaled(ratio, format, flags)
        );
    }

    /// <summary>Creates a frame buffer from textures; with <paramref name="destroyTexture"/> they die with it.</summary>
    /// <exception cref="BgfxRefusedException">bgfx refused; <see cref="BgfxRefusedException.Reason"/> says why.</exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="destroyTexture"/> is set and a texture was attached to a transient frame buffer.
    /// </exception>
    public static FrameBufferHandle CreateFrameBuffer(
        ReadOnlySpan<TextureHandle> handles,
        bool destroyTexture = false
    )
    {
        using var session = Session.Enter();
        using var call = FrameGate.EnterCall();
        using var transfer = HandlePool.EnterTransfer();
        Refusals.Discard();
        return Handles.RegisterFrameBuffer(
            CreateFrameBufferFromHandles(handles, destroyTexture),
            destroyTexture
        );
    }

    /// <summary>
    /// Creates a frame buffer from textures, as <see cref="CreateFrameBuffer(ReadOnlySpan{TextureHandle}, bool)"/> does,
    /// but returns false where that throws <see cref="BgfxRefusedException"/>.
    /// </summary>
    /// <param name="handles">Textures to attach.</param>
    /// <param name="destroyTexture">Whether the textures die with the frame buffer.</param>
    /// <param name="handle">The created frame buffer; default when bgfx refused.</param>
    /// <returns>True when bgfx created the frame buffer; false when it refused.</returns>
    public static bool TryCreateFrameBuffer(
        ReadOnlySpan<TextureHandle> handles,
        bool destroyTexture,
        out FrameBufferHandle handle
    )
    {
        using var session = Session.Enter();
        using var call = FrameGate.EnterCall();
        using var transfer = HandlePool.EnterTransfer();
        return Handles.TryRegisterFrameBuffer(
            CreateFrameBufferFromHandles(handles, destroyTexture),
            destroyTexture,
            out handle
        );
    }

    private static Native.FrameBufferHandle CreateFrameBufferFromHandles(
        ReadOnlySpan<TextureHandle> handles,
        bool destroyTexture
    )
    {
        var count = Limits.Count8(handles.Length, nameof(handles));
        var natives = stackalloc Native.TextureHandle[handles.Length];
        for (var i = 0; i < handles.Length; i++)
        {
            natives[i] = Handles.Resolve(handles[i], nameof(handles));
            if (destroyTexture)
            {
                Handles.TexturePool.CheckLendable(handles[i].Bits);
            }
        }

        return Native.bgfx_create_frame_buffer_from_handles(
            count,
            natives,
            (byte)(destroyTexture ? 1 : 0)
        );
    }

    /// <summary>Creates a frame buffer from attachments; with <paramref name="destroyTexture"/> their textures die with it.</summary>
    /// <exception cref="BgfxRefusedException">bgfx refused; <see cref="BgfxRefusedException.Reason"/> says why.</exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="destroyTexture"/> is set and a texture was attached to a transient frame buffer.
    /// </exception>
    public static FrameBufferHandle CreateFrameBuffer(
        ReadOnlySpan<Attachment> attachment,
        bool destroyTexture = false
    )
    {
        using var session = Session.Enter();
        using var call = FrameGate.EnterCall();
        using var transfer = HandlePool.EnterTransfer();
        var count = Limits.Count8(attachment.Length, nameof(attachment));
        var natives = stackalloc Native.Attachment[attachment.Length];
        for (var i = 0; i < attachment.Length; i++)
        {
            natives[i] = attachment[i].ToNative();
            if (destroyTexture)
            {
                Handles.TexturePool.CheckLendable(attachment[i].Handle.Bits);
            }
        }

        Refusals.Discard();
        return Handles.RegisterFrameBuffer(
            Native.bgfx_create_frame_buffer_from_attachment(
                count,
                natives,
                (byte)(destroyTexture ? 1 : 0)
            ),
            destroyTexture
        );
    }

    /// <summary>Destroys a frame buffer, and the textures it owns that no other frame buffer still holds.</summary>
    /// <exception cref="ArgumentException"><paramref name="handle"/> is not live.</exception>
    /// <exception cref="InvalidOperationException">The frame buffer is transient, which bgfx frees.</exception>
    public static void Destroy(FrameBufferHandle handle)
    {
        using var session = Session.Enter();
        Handles.DestroyFrameBuffer(handle, nameof(handle));
    }

    /// <summary>
    /// Destroys a frame buffer as <see cref="Destroy(FrameBufferHandle)"/> does if it is live; returns false instead of
    /// throwing when it is not, bgfx is not initialized, or the call is made inside a <see cref="BgfxCallback"/> method.
    /// </summary>
    /// <exception cref="InvalidOperationException">The frame buffer is transient, which bgfx frees.</exception>
    public static bool TryDestroy(FrameBufferHandle handle)
    {
        if (!Session.TryEnter(out var session))
        {
            return false;
        }

        using (session)
        {
            return Handles.TryDestroyFrameBuffer(handle);
        }
    }

    /// <summary>
    /// Changes a window frame buffer's swap chain size, format or per-surface flags in place; the handle stays valid.
    /// The swap chain <see cref="Init"/> and <see cref="Reset(ResetFlags, in SwapChain)"/> use is changed by Reset.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="handle"/> is not live.</exception>
    /// <exception cref="BgfxRefusedException">bgfx refused; <see cref="BgfxRefusedException.Reason"/> says why.</exception>
    /// <exception cref="NotSupportedException">The renderer lacks <see cref="CapsFlags.SwapChain"/>.</exception>
    public static void UpdateSwapChain(FrameBufferHandle handle, in SwapChain desc)
    {
        using var session = Session.Enter();
        Limits.CheckSupported(CapsFlags.SwapChain);
        using var call = FrameGate.EnterCall();
        var native = Handles.Resolve(handle, nameof(handle));
        var swapChain = desc.ToNative();
        var depth = Handles.SwapChainDepth(native);
        Refusals.Discard();
        Native.bgfx_update_swap_chain(native, &swapChain);
        Handles.RetireReleasedDepth(depth);
        Refusals.ThrowIfRefused();
    }

    /// <summary>Creates a program from a vertex and a fragment shader; with <paramref name="destroyShaders"/> the program takes them over.</summary>
    /// <exception cref="BgfxRefusedException">bgfx refused; <see cref="BgfxRefusedException.Reason"/> says why.</exception>
    public static ProgramHandle CreateProgram(
        ShaderHandle vsh,
        ShaderHandle fsh,
        bool destroyShaders = false
    )
    {
        using var session = Session.Enter();
        using var call = FrameGate.EnterCall();
        using var transfer = HandlePool.EnterTransfer();
        var v = Handles.Resolve(vsh, nameof(vsh));
        var f = Handles.Resolve(fsh, nameof(fsh));
        Refusals.Discard();
        var program = Handles.Register(
            Native.bgfx_create_program(v, f, (byte)(destroyShaders ? 1 : 0))
        );
        if (destroyShaders)
        {
            Handles.Destroy(vsh, nameof(vsh));
            Handles.Destroy(fsh, nameof(fsh));
        }

        return program;
    }

    /// <summary>Creates a compute program; with <paramref name="destroyShaders"/> the program takes the shader over.</summary>
    /// <exception cref="BgfxRefusedException">bgfx refused; <see cref="BgfxRefusedException.Reason"/> says why.</exception>
    public static ProgramHandle CreateProgram(ShaderHandle csh, bool destroyShaders = false)
    {
        using var session = Session.Enter();
        using var call = FrameGate.EnterCall();
        using var transfer = HandlePool.EnterTransfer();
        var c = Handles.Resolve(csh, nameof(csh));
        Refusals.Discard();
        var program = Handles.Register(
            Native.bgfx_create_compute_program(c, (byte)(destroyShaders ? 1 : 0))
        );
        if (destroyShaders)
        {
            Handles.Destroy(csh, nameof(csh));
        }

        return program;
    }

    /// <summary>Number of uniforms the shader uses.</summary>
    public static ushort GetShaderUniforms(ShaderHandle handle)
    {
        using var session = Session.Enter();
        using var call = FrameGate.EnterCall();
        return Native.bgfx_get_shader_uniforms(Handles.Resolve(handle, nameof(handle)), null, 0);
    }

    /// <summary>
    /// Copies the shader's uniforms into <paramref name="uniforms"/>; returns how many there are in total. Each copied
    /// handle is a reference of its own, as from <see cref="CreateUniform(ReadOnlySpan{char}, UniformType, ushort)"/>,
    /// so it stays valid after the shader is destroyed and is destroyed like one.
    /// </summary>
    public static ushort GetShaderUniforms(ShaderHandle handle, Span<UniformHandle> uniforms)
    {
        using var session = Session.Enter();
        using var call = FrameGate.EnterCall();
        var shader = Handles.Resolve(handle, nameof(handle));
        var total = Native.bgfx_get_shader_uniforms(shader, null, 0);
        var count = (ushort)Math.Min(uniforms.Length, total);
        var natives = stackalloc Native.UniformHandle[count];
        Native.bgfx_get_shader_uniforms(shader, natives, count);
        for (var i = 0; i < count; i++)
        {
            UniformInfo info;
            Native.bgfx_get_uniform_info(natives[i], &info);
            fixed (byte* name = info.Name)
            {
                Refusals.Discard();
                uniforms[i] = Handles.RegisterUniform(
                    Native.bgfx_create_uniform_with_freq(
                        name,
                        (UniformFreq)Native.bgfx_net_uniform_freq(natives[i]),
                        info.Type,
                        info.Num
                    )
                );
            }
        }

        return total;
    }

    /// <summary>Sets the order views are drawn in, from view <paramref name="id"/> on.</summary>
    public static void SetViewOrder(ushort id, ReadOnlySpan<ushort> order)
    {
        using var session = Session.Enter();
        Limits.CheckView(id, nameof(id));
        if (id + order.Length > Limits.MaxViews)
        {
            throw new ArgumentOutOfRangeException(
                nameof(order),
                order.Length,
                $"Views {id} to {id + order.Length - 1} exceed the {Limits.MaxViews} views."
            );
        }

        foreach (var view in order)
        {
            Limits.CheckView(view, nameof(order));
        }

        fixed (ushort* p = order)
        {
            Native.bgfx_set_view_order(id, (ushort)order.Length, p);
        }
    }

    /// <summary>Restores the default view order from view <paramref name="id"/> on.</summary>
    public static void SetViewOrder(ushort id = 0)
    {
        using var session = Session.Enter();
        Limits.CheckView(id, nameof(id));
        Native.bgfx_set_view_order(id, ushort.MaxValue, null);
    }

    /// <summary>Allocates <paramref name="num"/> matrices in this frame's transform cache and fills them in place.</summary>
    public static TransformCache AllocTransform<TState>(
        ushort num,
        FillAction<TState> fill,
        TState state
    )
        where TState : allows ref struct
    {
        Threads.CheckApiThread();
        Native.Transform transform;
        var index = Native.bgfx_alloc_transform(&transform, num);
        FillScope.Run(fill, new Span<byte>(transform.Data, transform.Num * 64), state);
        return new TransformCache(index, transform.Num);
    }
}

public unsafe ref partial struct Encoder
{
    /// <summary>Allocates <paramref name="num"/> matrices in this frame's transform cache and fills them in place.</summary>
    public readonly TransformCache AllocTransform<TState>(
        ushort num,
        FillAction<TState> fill,
        TState state
    )
        where TState : allows ref struct
    {
        var encoder = Validate();
        Native.Transform transform;
        var index = Native.bgfx_encoder_alloc_transform(encoder, &transform, num);
        FillScope.Run(fill, new Span<byte>(transform.Data, transform.Num * 64), state);
        return new TransformCache(index, transform.Num);
    }
}
