using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace BgfxNet.Tests;

internal sealed class Noop : IDisposable
{
    private Noop() { }

    public static bool NativePresent
    {
        get
        {
            var dir = AppContext.BaseDirectory;
            return File.Exists(Path.Combine(dir, "libbgfx.so"))
                || File.Exists(Path.Combine(dir, "bgfx.dll"))
                || File.Exists(Path.Combine(dir, "libbgfx.dylib"));
        }
    }

    public static Noop Start(
        BgfxCallback? callback = null,
        nint allocator = 0,
        BgfxNetLimits limits = default,
        CapsFlags? capabilities = null
    )
    {
        Skip.IfNot(NativePresent, "bgfx native library not staged next to the tests.");
        var init = new Init
        {
            Type = RendererType.Noop,
            Allocator = allocator,
            Capabilities = capabilities,
        };
        Bgfx.Init(init, callback, limits);
        return new Noop();
    }

    public void Dispose() => Bgfx.Shutdown();
}
