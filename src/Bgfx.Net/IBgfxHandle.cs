namespace BgfxNet;

/// <summary>
/// A bgfx handle or <see cref="HostBuffer"/>, for code generic over the handle type: with
/// <c>where T : struct, IBgfxHandle&lt;T&gt;</c>, <c>T.Destroy(handle)</c> calls the matching <c>Bgfx.Destroy</c>.
/// </summary>
/// <typeparam name="TSelf">The handle type itself.</typeparam>
public interface IBgfxHandle<TSelf> : IEquatable<TSelf>
    where TSelf : struct, IBgfxHandle<TSelf>
{
    /// <summary>Whether this is a handle at all; says nothing about whether it is still live.</summary>
    bool IsValid { get; }

    /// <summary>Whether <paramref name="handle"/> was created in this session and not destroyed since.</summary>
    /// <param name="handle">The handle to check.</param>
    /// <returns>True while the handle may be passed to bgfx.</returns>
    static abstract bool IsLive(TSelf handle);

    /// <summary>
    /// Destroys <paramref name="handle"/>; throws when it is not live. A shader, program, uniform or vertex layout
    /// holds a reference for each create that returned it and goes with the last, so each owner destroys it once:
    /// destroying it twice drops another owner's reference.
    /// </summary>
    /// <param name="handle">The handle to destroy.</param>
    /// <exception cref="ArgumentException"><paramref name="handle"/> is not live.</exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="handle"/> is a texture a frame buffer owns, or a host buffer inside its own fill; or bgfx is not
    /// initialized.
    /// </exception>
    static abstract void Destroy(TSelf handle);

    /// <summary>
    /// Destroys <paramref name="handle"/> if it is live; returns false instead of throwing when it is not, or, for a
    /// bgfx resource, when called inside a <see cref="BgfxCallback"/> method. As with
    /// <see cref="Destroy"/>, each owner of a shader, program, uniform or vertex layout destroys it once.
    /// </summary>
    /// <param name="handle">The handle to destroy.</param>
    /// <returns>True when the handle was live and its owner's reference is now dropped.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="handle"/> is a texture a frame buffer owns.</exception>
    static abstract bool TryDestroy(TSelf handle);
}
