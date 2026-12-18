namespace BgfxNet;

/// <summary>Base of the exceptions bgfx's own state causes, as opposed to an invalid argument or call.</summary>
public abstract class BgfxException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="message">What happened.</param>
    protected BgfxException(string message)
        : base(message) { }
}

/// <summary>
/// Thrown when bgfx refuses a create, <see cref="Bgfx.Init(in Init, BgfxCallback?, in BgfxNetLimits)"/> or
/// <see cref="Bgfx.Read(in TextureRegion, HostBuffer)"/>; the message carries bgfx's own.
/// </summary>
public sealed class BgfxRefusedException : BgfxException
{
    /// <summary>Creates the exception.</summary>
    /// <param name="reason">Why bgfx refused.</param>
    /// <param name="message">What was refused, and bgfx's message.</param>
    public BgfxRefusedException(BgfxRefusal reason, string message)
        : base(message)
    {
        Reason = reason;
    }

    /// <summary>Why bgfx refused.</summary>
    public BgfxRefusal Reason { get; }
}

/// <summary>Thrown when every slot of one of the pools <see cref="BgfxNetLimits"/> sizes is in use.</summary>
public sealed class BgfxPoolExhaustedException : BgfxException
{
    /// <summary>Creates the exception.</summary>
    /// <param name="limit">The <see cref="BgfxNetLimits"/> field that sizes the pool.</param>
    /// <param name="message">Which pool ran out.</param>
    public BgfxPoolExhaustedException(string limit, string message)
        : base(message)
    {
        Limit = limit;
    }

    /// <summary>The <see cref="BgfxNetLimits"/> field to raise, such as <c>MaxHostBuffers</c>.</summary>
    public string Limit { get; }
}

/// <summary>Thrown by <see cref="Bgfx.Frame"/> after bgfx lost the device and fell back to the Noop renderer.</summary>
public sealed class BgfxDeviceLostException : BgfxException
{
    /// <summary>Creates the exception.</summary>
    public BgfxDeviceLostException()
        : base("bgfx lost the graphics device and continues on the Noop renderer.") { }
}

/// <summary>Why bgfx refused a call, as <see cref="BgfxRefusedException.Reason"/> reports it.</summary>
public enum BgfxRefusal
{
    /// <summary>bgfx recorded no reason.</summary>
    Unspecified = 0,

    /// <summary>A handle pool is full; <see cref="Caps.Limits"/> gives its size.</summary>
    HandleLimit = 1,

    /// <summary>The shader binary is unreadable or garbled.</summary>
    ShaderInvalid = 2,

    /// <summary>The shader was built by a shaderc older than binary version 12.</summary>
    ShaderVersion = 3,

    /// <summary>A compute shader, and the renderer has no compute.</summary>
    ComputeUnsupported = 4,

    /// <summary>The vertex shader's outputs don't match the fragment shader's inputs, or a sampler's dimension differs.</summary>
    ProgramMismatch = 5,

    /// <summary>The texture data is in no format bgfx parses.</summary>
    TextureDataInvalid = 6,

    /// <summary>The renderer doesn't support the texture's size, format or flags.</summary>
    TextureUnsupported = 7,

    /// <summary>The texture data is smaller than the texture's storage.</summary>
    TextureMemoryShort = 8,

    /// <summary>The renderer has no decoder for the codec, or doesn't decode the stream the parameter sets describe.</summary>
    VideoUnsupported = 9,

    /// <summary>The attachments don't make a valid frame buffer, as <see cref="Bgfx.IsFrameBufferValid"/> checks.</summary>
    FrameBufferInvalid = 10,

    /// <summary>The uniform name is not a valid identifier.</summary>
    NameInvalid = 11,

    /// <summary>Init has no window and no Noop renderer, so it runs headless, but was given a back buffer size.</summary>
    InitHeadlessSize = 12,

    /// <summary>No renderer initialized.</summary>
    InitRendererFailed = 13,

    /// <summary>The read source was destroyed.</summary>
    HandleNotLive = 14,

    /// <summary>
    /// The read source has no <see cref="TextureFlags.ReadBack"/>, or no compute or <see cref="BufferFlags.DrawIndirect"/> flag.
    /// </summary>
    ReadNotReadable = 15,

    /// <summary>The read's mip, layer, region or offset lies outside the source, or the region isn't one whole mip.</summary>
    ReadOutOfRange = 16,

    /// <summary>The host buffer is smaller than the data read.</summary>
    ReadCapacity = 17,

    /// <summary>
    /// An update, blit, clear or buffer binding's start, offset, mip, layer or region lies outside its buffer or texture.
    /// </summary>
    OutOfRange = 18,

    /// <summary>The texture was created with data, so it can't be updated.</summary>
    TextureImmutable = 19,

    /// <summary>
    /// The resource's format, flags or samples don't allow the call: a blit between formats, to a texture without
    /// <see cref="TextureFlags.BlitDst"/> or between unaligned buffer ranges, a clear of a depth, compressed or
    /// multisampled texture, an update of a compressed texture not aligned to its blocks, a buffer binding offset that
    /// isn't a multiple of 256, or a <see cref="SwapChain.Depth"/> that isn't a depth render target matching the swap
    /// chain.
    /// </summary>
    Incompatible = 20,

    /// <summary>A uniform of that name exists with another <see cref="UniformType"/>.</summary>
    UniformTypeMismatch = 21,
}
