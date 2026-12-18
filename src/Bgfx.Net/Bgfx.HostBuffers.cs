namespace BgfxNet;

public static unsafe partial class Bgfx
{
    /// <summary>Allocates a host buffer of <paramref name="size"/> bytes, at least one.</summary>
    public static HostBuffer CreateHostBuffer(uint size)
    {
        using var session = Session.EnterUnlocked();
        return HostBuffers.Create(size);
    }

    /// <summary>Destroys a host buffer; the memory is freed once bgfx no longer holds it.</summary>
    /// <exception cref="ArgumentException"><paramref name="buffer"/> is not live.</exception>
    public static void Destroy(HostBuffer buffer)
    {
        using var session = Session.EnterUnlocked();
        HostBuffers.Destroy(buffer);
    }

    /// <summary>
    /// Destroys a host buffer if it is still live, from any thread; returns false when it was already destroyed or
    /// bgfx shut down, which freed it. A buffer being filled is freed when its fill returns. For finalizers, which
    /// must not throw.
    /// </summary>
    public static bool TryDestroy(HostBuffer buffer) => HostBuffers.TryDestroy(buffer);

    /// <summary>Whether <paramref name="buffer"/> was created in this session and not destroyed since.</summary>
    public static bool IsLive(HostBuffer buffer) => HostBuffers.IsLive(buffer);

    /// <summary>
    /// Reads one whole mip of a <see cref="TextureFlags.ReadBack"/> texture into <paramref name="destination"/>.
    /// bgfx checks the region, and the buffer's size against the larger of the texture's requested and stored
    /// formats; poll <see cref="HostBuffer.TryCopyTo"/> for the result, and <see cref="HostBuffer.ReadStatus"/> for how
    /// the read ended.
    /// </summary>
    /// <returns>Frame number at which the result is due.</returns>
    /// <exception cref="BgfxRefusedException">bgfx refused the read; <see cref="BgfxRefusedException.Reason"/> says why.</exception>
    public static uint Read(in TextureRegion source, HostBuffer destination)
    {
        using var session = Session.Enter();
        using var call = FrameGate.EnterCall();
        var region = source.ToNative();
        return HostBuffers.ReadTexture(destination, &region);
    }

    /// <summary>Reads a compute or indirect buffer region into <paramref name="destination"/>.</summary>
    /// <returns>Frame number at which the result is due.</returns>
    /// <exception cref="BgfxRefusedException">bgfx refused the read; <see cref="BgfxRefusedException.Reason"/> says why.</exception>
    public static uint Read(in BufferRegion source, HostBuffer destination)
    {
        using var session = Session.Enter();
        using var call = FrameGate.EnterCall();
        var region = source.ToNative();
        return HostBuffers.ReadBuffer(destination, &region);
    }

    /// <summary>
    /// Sets a uniform from <paramref name="source"/> without copying; bgfx reads it when the frame renders, so the
    /// buffer is held, and refuses writes, for two frames.
    /// </summary>
    public static void SetUniformRef(
        UniformHandle handle,
        HostBuffer source,
        uint offset = 0,
        ushort num = ushort.MaxValue
    )
    {
        Threads.CheckApiThread();
        var uniform = Handles.Resolve(handle, nameof(handle));
        var data = HostBuffers.ReferenceUniform(source, uniform, offset, ref num);
        Native.bgfx_set_uniform_ref(uniform, data, num);
    }
}

public unsafe ref partial struct Encoder
{
    /// <summary>
    /// Sets a uniform from <paramref name="source"/> without copying; bgfx reads it when the frame renders, so the
    /// buffer is held, and refuses writes, for two frames.
    /// </summary>
    public readonly void SetUniformRef(
        UniformHandle handle,
        HostBuffer source,
        uint offset = 0,
        ushort num = ushort.MaxValue
    )
    {
        var encoder = Validate();
        var uniform = Handles.Resolve(handle, nameof(handle));
        var data = HostBuffers.ReferenceUniform(source, uniform, offset, ref num);
        Native.bgfx_encoder_set_uniform_ref(encoder, uniform, data, num);
    }
}
