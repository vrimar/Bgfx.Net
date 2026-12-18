using System.Runtime.InteropServices;
using BgfxNet;
using Silk.NET.SDL;

// Minimal SDL2 + bgfx integration sample.
//
// Opens an OS window via SDL2, hands its native handle to bgfx, and runs a
// clear-color frame loop until the window is closed. Defaults to bgfx's
// auto-selected renderer; pass `--renderer <name>` to force one — e.g. Noop,
// Vulkan, OpenGL, Direct3D11, Direct3D12, Metal. Pass `--frames N` to exit
// automatically after N frames (useful for smoke runs in CI).

const ushort Width = 1280;
const ushort Height = 720;

var (rendererOverride, maxFrames) = ParseArgs(args);

using var sdl = Sdl.GetApi();

if (sdl.Init(Sdl.InitVideo) != 0)
{
    throw new InvalidOperationException($"SDL_Init failed: {sdl.GetErrorS()}");
}

return RunUnsafe(sdl, rendererOverride, maxFrames);

static unsafe int RunUnsafe(Sdl sdl, RendererType? rendererOverride, int maxFrames)
{
    var title = "Bgfx.Net + SDL2"u8;
    Window* window;
    fixed (byte* titlePtr = title)
    {
        window = sdl.CreateWindow(
            titlePtr,
            Sdl.WindowposCentered,
            Sdl.WindowposCentered,
            Width,
            Height,
            (uint)(WindowFlags.Shown | WindowFlags.Resizable)
        );
    }
    if (window is null)
    {
        sdl.Quit();
        throw new InvalidOperationException($"SDL_CreateWindow failed: {sdl.GetErrorS()}");
    }

    try
    {
        var init = new Init();
        if (rendererOverride is { } t)
            init.Type = t;
        FillNativeHandles(sdl, window, ref init);
        init.SwapChain.Width = Width;
        init.SwapChain.Height = Height;
        init.Reset = ResetFlags.Vsync;

        Bgfx.Init(init);

        try
        {
            Console.WriteLine($"bgfx renderer: {Bgfx.GetRendererType()}");

            Bgfx.SetDebug(DebugFlags.Text);
            Bgfx.SetViewClear(0, ClearFlags.Color | ClearFlags.Depth, 0x303080ff, 1.0f, 0);
            Bgfx.SetViewRect(0, 0, 0, Width, Height, 0.0f, 1.0f);

            var frames = 0;
            var running = true;
            var ev = default(Event);
            var currentW = (uint)Width;
            var currentH = (uint)Height;

            while (running)
            {
                while (sdl.PollEvent(ref ev) != 0)
                {
                    if ((EventType)ev.Type == EventType.Quit)
                    {
                        running = false;
                    }
                    else if (
                        (EventType)ev.Type == EventType.Windowevent
                        && (WindowEventID)ev.Window.Event == WindowEventID.SizeChanged
                    )
                    {
                        currentW = (uint)ev.Window.Data1;
                        currentH = (uint)ev.Window.Data2;
                        Bgfx.Reset(
                            init.Reset,
                            new SwapChain { Width = currentW, Height = currentH }
                        );
                        Bgfx.SetViewRect(0, 0, 0, (ushort)currentW, (ushort)currentH, 0.0f, 1.0f);
                    }
                }

                Bgfx.Touch(0);
                Bgfx.DbgTextClear(0, false);
                Bgfx.DbgTextPrintf(1, 1, 0x4f, "Bgfx.Net + SDL2 sample");
                Bgfx.DbgTextPrintf(
                    1,
                    2,
                    0x6f,
                    $"Renderer: {Bgfx.GetRendererType()}  ({currentW}x{currentH})"
                );
                Bgfx.Frame();

                frames++;
                if (maxFrames > 0 && frames >= maxFrames)
                    running = false;
            }
        }
        finally
        {
            Bgfx.Shutdown();
        }
    }
    finally
    {
        sdl.DestroyWindow(window);
        sdl.Quit();
    }

    return 0;
}

static (RendererType? Renderer, int MaxFrames) ParseArgs(string[] args)
{
    RendererType? renderer = null;
    var maxFrames = 0;
    for (var i = 0; i < args.Length - 1; i++)
    {
        switch (args[i])
        {
            case "--renderer"
            or "-r" when Enum.TryParse<RendererType>(args[i + 1], ignoreCase: true, out var r):
                renderer = r;
                break;
            case "--frames" or "-f" when int.TryParse(args[i + 1], out var n) && n > 0:
                maxFrames = n;
                break;
        }
    }
    return (renderer, maxFrames);
}

static unsafe void FillNativeHandles(Sdl sdl, Window* window, ref Init init)
{
    var info = default(SysWMInfo);
    sdl.GetVersion(&info.Version);
    if (!sdl.GetWindowWMInfo(window, &info))
    {
        throw new InvalidOperationException($"SDL_GetWindowWMInfo failed: {sdl.GetErrorS()}");
    }

    if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
    {
        init.SwapChain.Nwh = info.Info.Win.Hwnd;
    }
    else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
    {
        init.SwapChain.Nwh = (nint)info.Info.Cocoa.Window;
    }
    else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
    {
        // bgfx picks X11 vs Wayland from PlatformData.Type. SDL2 reports which
        // backend it actually used via info.Subsystem.
        if (info.Subsystem == SysWMType.Wayland)
        {
            init.SwapChain.Ndt = (nint)info.Info.Wayland.Display;
            init.SwapChain.Nwh = (nint)info.Info.Wayland.Surface;
            init.PlatformData.Type = NativeWindowHandleType.Wayland;
        }
        else
        {
            init.SwapChain.Ndt = (nint)info.Info.X11.Display;
            init.SwapChain.Nwh = (nint)info.Info.X11.Window;
            init.PlatformData.Type = NativeWindowHandleType.Default;
        }
    }
    else
    {
        throw new PlatformNotSupportedException();
    }
}
