namespace BgfxNet;

/// <summary>Where the last read into a <see cref="HostBuffer"/> stands.</summary>
public enum ReadStatus
{
    /// <summary>No read was issued into the buffer.</summary>
    None,

    /// <summary>bgfx has not finished the read; the buffer refuses writes until it has.</summary>
    Pending,

    /// <summary>The buffer holds the read's result.</summary>
    Done,

    /// <summary>The backend could not read the source; the buffer holds no result.</summary>
    Failed,
}

/// <summary>
/// Native memory bgfx may keep using after a call returns: a <see cref="Bgfx.Read(in TextureRegion, HostBuffer)"/>
/// destination, a <see cref="Bgfx.SetUniformRef(UniformHandle, HostBuffer, uint, ushort)"/> source, or the source
/// of a referencing upload. While bgfx holds it, <see cref="Write"/> and <see cref="Fill{TState}"/> throw, and
/// <see cref="Bgfx.Destroy(HostBuffer)"/> defers the free until bgfx lets go. While one thread fills it, other
/// threads' writes, fills, copies, references, reads into it and <see cref="Bgfx.Destroy(HostBuffer)"/> throw
/// instead of waiting, and <see cref="Bgfx.TryDestroy(HostBuffer)"/> frees it once the fill returns.
/// </summary>
public readonly struct HostBuffer : IBgfxHandle<HostBuffer>
{
    private readonly ulong _bits;

    internal HostBuffer(ulong bits) => _bits = bits;

    internal ulong Bits => _bits;

    /// <summary>Whether this is a buffer at all; says nothing about whether it is still live.</summary>
    public bool IsValid => Slots.Index(_bits) >= 0;

    /// <summary>Size in bytes.</summary>
    public uint Size => HostBuffers.Size(this);

    /// <summary>Whether no read into this buffer is still pending; <see cref="ReadStatus"/> says how the last one ended.</summary>
    public bool IsReady => HostBuffers.Status(this) != ReadStatus.Pending;

    /// <summary>
    /// Where the last read into this buffer stands. It stays until the next
    /// <see cref="Bgfx.Read(in TextureRegion, HostBuffer)"/>; a read bgfx refuses leaves it as it was.
    /// </summary>
    public ReadStatus ReadStatus => HostBuffers.Status(this);

    /// <summary>Copies <paramref name="data"/> in at <paramref name="offset"/>. Throws while bgfx holds the buffer.</summary>
    public void Write(ReadOnlySpan<byte> data, uint offset = 0) =>
        HostBuffers.Write(this, data, offset);

    /// <summary>Fills the whole buffer in place. Throws while bgfx holds the buffer.</summary>
    public void Fill<TState>(FillAction<TState> fill, TState state)
        where TState : allows ref struct => HostBuffers.Fill(this, fill, state);

    /// <summary>
    /// Copies <paramref name="destination"/>.Length bytes starting at <paramref name="offset"/>. Returns false instead
    /// while a read into the buffer is <see cref="ReadStatus.Pending"/>, or after it <see cref="ReadStatus.Failed"/>.
    /// </summary>
    public bool TryCopyTo(Span<byte> destination, uint offset = 0) =>
        HostBuffers.TryCopyTo(this, destination, offset);

    /// <summary>Whether <paramref name="other"/> is the same buffer, generation included.</summary>
    public bool Equals(HostBuffer other) => _bits == other._bits;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is HostBuffer other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => _bits.GetHashCode();

    /// <summary>Whether <paramref name="left"/> and <paramref name="right"/> are the same buffer, generation included.</summary>
    public static bool operator ==(HostBuffer left, HostBuffer right) => left._bits == right._bits;

    /// <summary>Whether <paramref name="left"/> and <paramref name="right"/> are different buffers.</summary>
    public static bool operator !=(HostBuffer left, HostBuffer right) => left._bits != right._bits;

    static bool IBgfxHandle<HostBuffer>.IsLive(HostBuffer handle) => Bgfx.IsLive(handle);

    static void IBgfxHandle<HostBuffer>.Destroy(HostBuffer handle) => Bgfx.Destroy(handle);

    static bool IBgfxHandle<HostBuffer>.TryDestroy(HostBuffer handle) => Bgfx.TryDestroy(handle);
}
