namespace BgfxNet;

/// <summary>
/// Sizes of the fixed pools Bgfx.Net allocates at <see cref="Bgfx.Init(in Init, BgfxCallback?, in BgfxNetLimits)"/>.
/// They never grow: running out throws. Zero selects the default; the most is 65535, and a negative size throws.
/// </summary>
public struct BgfxNetLimits
{
    /// <summary>Default for both limits.</summary>
    public const int DefaultSize = 1024;

    /// <summary>Most <see cref="HostBuffer"/>s alive at once. Default 1024.</summary>
    public int MaxHostBuffers;

    /// <summary>Most reads and uniform references bgfx may hold at once. Default 1024.</summary>
    public int MaxPendingFences;
}
