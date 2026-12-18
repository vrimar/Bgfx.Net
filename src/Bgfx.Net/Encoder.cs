namespace BgfxNet;

/// <summary>
/// Submits draw calls from one thread. Begin one with <see cref="Bgfx.TryBegin(out Encoder, bool)"/> and end it
/// with <see cref="Dispose"/> before that thread calls <see cref="Bgfx.Frame"/>. Copies share one encoder; ending
/// any of them ends it, and ending it again does nothing.
/// </summary>
public unsafe ref partial struct Encoder
{
    private readonly void* _encoder;
    private readonly ulong _bits;

    internal Encoder(void* encoder, ulong bits)
    {
        _encoder = encoder;
        _bits = bits;
    }

    /// <summary>
    /// Ends the encoder. Later calls on it, or on any copy, throw, except on bgfx's main encoder, which stays usable
    /// on the API thread; a second <c>Dispose</c> does nothing.
    /// </summary>
    public readonly void Dispose() => Encoders.End(_encoder, _bits);

    private readonly void* Validate() => Encoders.Validate(_encoder, _bits);
}

public static unsafe partial class Bgfx
{
    /// <summary>
    /// Begins an encoder for the calling thread. On the API thread without <paramref name="forceNewEncoder"/>,
    /// and always on browser, this is bgfx's main encoder. Returns false when every encoder is taken until the next
    /// <see cref="Frame"/>, and waits while another thread is in <see cref="Frame"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Called while <see cref="Frame"/> waits for an encoder the calling thread holds.
    /// </exception>
    public static bool TryBegin(out Encoder encoder, bool forceNewEncoder = false)
    {
        using var session = Session.Enter();
        return Encoders.TryBegin(out encoder, forceNewEncoder);
    }
}
