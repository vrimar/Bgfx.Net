namespace BgfxNet;

public static unsafe partial class Bgfx
{
    /// <summary>
    /// Allocates a 2D texture for this frame. bgfx gives it memory only while the views that use it run, which
    /// textures whose uses don't overlap share where the renderer has <see cref="CapsFlags.TextureAliasing"/>, and
    /// hands the same texture out again in a later frame for the same arguments.
    /// </summary>
    /// <remarks>
    /// The handle lasts until the next <see cref="Frame"/>, and bgfx frees the texture itself, so
    /// <see cref="Destroy(TextureHandle)"/> throws. Only views write it, as a render target, a compute image or a blit
    /// destination, and its contents are undefined until one does. It can't be updated, cleared, read back, used as
    /// <see cref="SwapChain.Depth"/> or attached to a frame buffer from
    /// <see cref="CreateFrameBuffer(ReadOnlySpan{TextureHandle}, bool)"/>; attach it to one from
    /// <see cref="AllocTransientFrameBuffer(ReadOnlySpan{TextureHandle})"/>.
    /// </remarks>
    /// <param name="width">Width.</param>
    /// <param name="height">Height.</param>
    /// <param name="hasMips">Whether the texture has a full mip chain.</param>
    /// <param name="numLayers">Number of layers in the texture array.</param>
    /// <param name="format">Texture format.</param>
    /// <param name="textureFlags">
    /// Texture flags, which must include <see cref="TextureFlags.Rt"/> or another render target flag,
    /// <see cref="TextureFlags.ComputeWrite"/> or <see cref="TextureFlags.BlitDst"/>, and not
    /// <see cref="TextureFlags.ReadBack"/>.
    /// </param>
    /// <param name="samplerFlags">Sampler flags.</param>
    /// <returns>A texture handle valid until the next <see cref="Frame"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="textureFlags"/> doesn't let a view write the texture, or reads it back.</exception>
    /// <exception cref="BgfxRefusedException">bgfx refused; <see cref="BgfxRefusedException.Reason"/> says why.</exception>
    public static TextureHandle AllocTransientTexture2D(
        ushort width,
        ushort height,
        bool hasMips,
        ushort numLayers,
        TextureFormat format,
        TextureFlags textureFlags,
        SamplerFlags samplerFlags = SamplerFlags.None
    )
    {
        using var session = Session.Enter();
        var flags = CheckTransientTexture(format, textureFlags, samplerFlags);
        using var call = FrameGate.EnterCall();
        Refusals.Discard();
        return Handles.RegisterTransient(
            Native.bgfx_alloc_transient_texture_2d(
                width,
                height,
                (byte)(hasMips ? 1 : 0),
                numLayers,
                format,
                flags
            )
        );
    }

    /// <summary>
    /// Allocates a 3D texture for this frame, as <see cref="AllocTransientTexture2D"/> allocates a 2D one.
    /// </summary>
    /// <param name="width">Width.</param>
    /// <param name="height">Height.</param>
    /// <param name="depth">Depth, at least 1.</param>
    /// <param name="hasMips">Whether the texture has a full mip chain.</param>
    /// <param name="format">Texture format.</param>
    /// <param name="textureFlags">
    /// Texture flags, which must let a view write the texture and must not read it back, as for
    /// <see cref="AllocTransientTexture2D"/>.
    /// </param>
    /// <param name="samplerFlags">Sampler flags.</param>
    /// <returns>A texture handle valid until the next <see cref="Frame"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="textureFlags"/> doesn't let a view write the texture, or reads it back.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="depth"/> is 0.</exception>
    /// <exception cref="BgfxRefusedException">bgfx refused; <see cref="BgfxRefusedException.Reason"/> says why.</exception>
    public static TextureHandle AllocTransientTexture3D(
        ushort width,
        ushort height,
        ushort depth,
        bool hasMips,
        TextureFormat format,
        TextureFlags textureFlags,
        SamplerFlags samplerFlags = SamplerFlags.None
    )
    {
        using var session = Session.Enter();
        if (depth == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(depth), depth, "Must be at least 1.");
        }

        var flags = CheckTransientTexture(format, textureFlags, samplerFlags);
        using var call = FrameGate.EnterCall();
        Refusals.Discard();
        return Handles.RegisterTransient(
            Native.bgfx_alloc_transient_texture_3d(
                width,
                height,
                depth,
                (byte)(hasMips ? 1 : 0),
                format,
                flags
            )
        );
    }

    /// <summary>
    /// Allocates a cube texture for this frame, as <see cref="AllocTransientTexture2D"/> allocates a 2D one.
    /// </summary>
    /// <param name="size">Width and height of each side.</param>
    /// <param name="hasMips">Whether the texture has a full mip chain.</param>
    /// <param name="numLayers">Number of layers in the cube texture array.</param>
    /// <param name="format">Texture format.</param>
    /// <param name="textureFlags">
    /// Texture flags, which must let a view write the texture and must not read it back, as for
    /// <see cref="AllocTransientTexture2D"/>.
    /// </param>
    /// <param name="samplerFlags">Sampler flags.</param>
    /// <returns>A texture handle valid until the next <see cref="Frame"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="textureFlags"/> doesn't let a view write the texture, or reads it back.</exception>
    /// <exception cref="BgfxRefusedException">bgfx refused; <see cref="BgfxRefusedException.Reason"/> says why.</exception>
    public static TextureHandle AllocTransientTextureCube(
        ushort size,
        bool hasMips,
        ushort numLayers,
        TextureFormat format,
        TextureFlags textureFlags,
        SamplerFlags samplerFlags = SamplerFlags.None
    )
    {
        using var session = Session.Enter();
        var flags = CheckTransientTexture(format, textureFlags, samplerFlags);
        using var call = FrameGate.EnterCall();
        Refusals.Discard();
        return Handles.RegisterTransient(
            Native.bgfx_alloc_transient_texture_cube(
                size,
                (byte)(hasMips ? 1 : 0),
                numLayers,
                format,
                flags
            )
        );
    }

    /// <summary>
    /// Allocates a frame buffer for this frame from textures, transient or not. bgfx hands the same frame buffer out
    /// again, in this frame or a later one, for the same textures.
    /// </summary>
    /// <remarks>
    /// The handle lasts until the next <see cref="Frame"/>, and bgfx frees the frame buffer itself, so
    /// <see cref="Destroy(FrameBufferHandle)"/> throws. A view keeps drawing into it after that frame until the view's
    /// frame buffer is set again or bgfx frees it, so set it on every frame that uses it. bgfx may hold its textures
    /// until then too: a texture attached to one can't be owned by a frame buffer afterwards, and one a frame buffer
    /// owns can't be attached.
    /// </remarks>
    /// <param name="handles">Textures to attach.</param>
    /// <returns>A frame buffer handle valid until the next <see cref="Frame"/>.</returns>
    /// <exception cref="ArgumentException">A handle is not live.</exception>
    /// <exception cref="InvalidOperationException">A frame buffer owns one of the textures.</exception>
    /// <exception cref="BgfxRefusedException">bgfx refused; <see cref="BgfxRefusedException.Reason"/> says why.</exception>
    public static FrameBufferHandle AllocTransientFrameBuffer(ReadOnlySpan<TextureHandle> handles)
    {
        using var session = Session.Enter();
        using var call = FrameGate.EnterCall();
        using var transfer = HandlePool.EnterTransfer();
        var count = Limits.Count8(handles.Length, nameof(handles));
        var natives = stackalloc Native.TextureHandle[handles.Length];
        for (var i = 0; i < handles.Length; i++)
        {
            natives[i] = Handles.Resolve(handles[i], nameof(handles));
            Handles.TexturePool.CheckNotLent(handles[i].Bits);
        }

        Refusals.Discard();
        var frameBuffer = Handles.RegisterTransient(
            Native.bgfx_alloc_transient_frame_buffer_from_handles(count, natives)
        );
        foreach (var handle in handles)
        {
            Handles.TexturePool.HoldTransient(handle.Bits);
        }

        return frameBuffer;
    }

    /// <summary>
    /// Allocates a frame buffer for this frame from attachments, as
    /// <see cref="AllocTransientFrameBuffer(ReadOnlySpan{TextureHandle})"/> does from textures.
    /// </summary>
    /// <param name="attachment">Attachments.</param>
    /// <returns>A frame buffer handle valid until the next <see cref="Frame"/>.</returns>
    /// <exception cref="ArgumentException">An attachment's texture is not live.</exception>
    /// <exception cref="InvalidOperationException">A frame buffer owns one of the textures.</exception>
    /// <exception cref="BgfxRefusedException">bgfx refused; <see cref="BgfxRefusedException.Reason"/> says why.</exception>
    public static FrameBufferHandle AllocTransientFrameBuffer(ReadOnlySpan<Attachment> attachment)
    {
        using var session = Session.Enter();
        using var call = FrameGate.EnterCall();
        using var transfer = HandlePool.EnterTransfer();
        var count = Limits.Count8(attachment.Length, nameof(attachment));
        var natives = stackalloc Native.Attachment[attachment.Length];
        for (var i = 0; i < attachment.Length; i++)
        {
            natives[i] = attachment[i].ToNative();
            Handles.TexturePool.CheckNotLent(attachment[i].Handle.Bits);
        }

        Refusals.Discard();
        var frameBuffer = Handles.RegisterTransient(
            Native.bgfx_alloc_transient_frame_buffer_from_attachment(count, natives)
        );
        foreach (var at in attachment)
        {
            Handles.TexturePool.HoldTransient(at.Handle.Bits);
        }

        return frameBuffer;
    }

    private static ulong CheckTransientTexture(
        TextureFormat format,
        TextureFlags textureFlags,
        SamplerFlags samplerFlags
    )
    {
        Limits.CheckTextureFormat(format, nameof(format));
        var flags = FlagFields.CheckSplit(
            textureFlags,
            samplerFlags,
            nameof(textureFlags),
            nameof(samplerFlags)
        );
        if ((textureFlags & TextureFlags.ReadBack) != 0)
        {
            throw new ArgumentException(
                "A transient texture can't be read back.",
                nameof(textureFlags)
            );
        }

        if (
            (
                textureFlags
                & (TextureFlags.RtMask | TextureFlags.ComputeWrite | TextureFlags.BlitDst)
            ) == 0
        )
        {
            throw new ArgumentException(
                "A transient texture must be a render target, a compute image or a blit destination.",
                nameof(textureFlags)
            );
        }

        return flags;
    }
}
