using CoreAnimation;
using UIKit;

namespace BgfxNet.IosSmoke;

internal static class Smoke
{
    private const uint ClearColor = 0x303080ff;

    private static readonly string ResultPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        "smoke.txt"
    );

    public static void Run(UIView view)
    {
        File.WriteAllText(ResultPath, "");
        try
        {
            Log($"noop={Render(RendererType.Noop, 0, 64, 64)}");

            var scale = view.ContentScaleFactor;
            var layer = new CAMetalLayer { Frame = view.Bounds, ContentsScale = scale };
            view.Layer.AddSublayer(layer);
            var width = (uint)(view.Bounds.Width * scale);
            var height = (uint)(view.Bounds.Height * scale);
            Log($"metal={Render(RendererType.Metal, layer.Handle.Handle, width, height)}");
        }
        catch (Exception e)
        {
            Log($"error={e}");
        }

        Log("done");
        Environment.Exit(0);
    }

    private static string Render(RendererType type, nint nwh, uint width, uint height)
    {
        Bgfx.RenderFrame(-1);

        var init = new Init { Type = type };
        init.SwapChain.Nwh = nwh;
        init.SwapChain.Width = width;
        init.SwapChain.Height = height;

        Bgfx.Init(init, new BgfxCallback());

        try
        {
            var actual = Bgfx.GetRendererType();
            Bgfx.SetViewClear(0, ClearFlags.Color | ClearFlags.Depth, ClearColor, 1.0f, 0);
            Bgfx.SetViewRect(0, 0, 0, (ushort)width, (ushort)height, 0.0f, 1.0f);
            for (var i = 0; i < 3; i++)
            {
                Bgfx.Touch(0);
                Bgfx.Frame();
            }

            var readback = type == RendererType.Noop ? "skipped" : ReadBack();
            return $"ok renderer={actual} readback={readback}";
        }
        finally
        {
            Bgfx.Shutdown();
        }
    }

    private static string ReadBack()
    {
        const ushort Size = 4;
        var target = Bgfx.CreateTexture2D(
            Size,
            Size,
            false,
            1,
            TextureFormat.BGRA8,
            TextureFlags.Rt
        );
        var frameBuffer = Bgfx.CreateFrameBuffer([target], destroyTexture: true);
        var copy = Bgfx.CreateTexture2D(
            Size,
            Size,
            false,
            1,
            TextureFormat.BGRA8,
            TextureFlags.BlitDst | TextureFlags.ReadBack
        );
        var pixels = Bgfx.CreateHostBuffer(Size * Size * 4);
        try
        {
            Bgfx.SetViewFrameBuffer(1, frameBuffer);
            Bgfx.SetViewRect(1, 0, 0, Size, Size);
            Bgfx.SetViewClear(1, ClearFlags.Color, ClearColor);
            Bgfx.Touch(1);
            Bgfx.Blit(
                2,
                new TextureRegion { Handle = copy },
                new TextureRegion { Handle = target }
            );
            Bgfx.Read(new TextureRegion { Handle = copy }, pixels);

            Span<byte> bgra = stackalloc byte[Size * Size * 4];
            for (var frame = 0; frame < 10; frame++)
            {
                Bgfx.Frame();
                if (pixels.TryCopyTo(bgra))
                {
                    return $"{bgra[2]:x2}{bgra[1]:x2}{bgra[0]:x2}{bgra[3]:x2}";
                }

                if (pixels.ReadStatus == ReadStatus.Failed)
                {
                    return "failed";
                }
            }

            return "timeout";
        }
        finally
        {
            Bgfx.Destroy(pixels);
            Bgfx.Destroy(copy);
            Bgfx.Destroy(frameBuffer);
        }
    }

    private static void Log(string line)
    {
        Console.WriteLine("SMOKE " + line);
        File.AppendAllText(ResultPath, line + "\n");
    }
}
