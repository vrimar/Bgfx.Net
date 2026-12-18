namespace BgfxNet;

/// <summary>
/// Writes into memory bgfx owns. The span is valid only for the duration of the call; pass any state through
/// <paramref name="state"/> so a <c>static</c> lambda can fill without allocating. <see cref="Bgfx.Frame"/> and
/// <see cref="Bgfx.Shutdown"/> throw inside it.
/// </summary>
/// <typeparam name="TState">Caller state, passed by value; may be a <c>ref struct</c>.</typeparam>
/// <param name="destination">The block to fill, exactly as large as requested.</param>
/// <param name="state">The state passed alongside the callback.</param>
public delegate void FillAction<TState>(scoped Span<byte> destination, TState state)
    where TState : allows ref struct;
