using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace BgfxNet;

public static partial class Bgfx
{
    /// <summary>
    /// Imports the <c>GPUDevice</c> the page stored in <c>Module.preinitializedWebGPUDevice</c> as a
    /// <c>WGPUDevice</c> for <see cref="PlatformData.Context"/>, or returns zero when the page set none.
    /// </summary>
    /// <remarks>
    /// Without JSPI or Asyncify, bgfx cannot wait for its own adapter and device requests in the browser,
    /// so the page resolves the device before the runtime starts and bgfx renders on it. The page chooses
    /// the device's features and limits, and handles its loss; bgfx installs no callbacks on it.
    /// </remarks>
    [SupportedOSPlatform("browser")]
    public static nint ImportPageWebGpuDevice() => Native.bgfx_net_webgpu_page_device();
}

internal static partial class Native
{
    [LibraryImport("bgfx")]
    internal static partial nint bgfx_net_webgpu_page_device();
}
