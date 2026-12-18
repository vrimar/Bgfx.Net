using System.Runtime.InteropServices;

namespace BgfxNet;

internal static unsafe partial class Native
{
    [LibraryImport("bgfx")]
    internal static partial uint bgfx_net_read_texture(
        TextureRegion* src,
        void* data,
        uint capacity,
        uint* completion
    );

    [LibraryImport("bgfx")]
    internal static partial uint bgfx_net_read_buffer(
        BufferRegion* src,
        void* data,
        uint capacity,
        uint* completion
    );

    [LibraryImport("bgfx")]
    internal static partial uint bgfx_net_due_frame();

    [LibraryImport("bgfx")]
    internal static partial uint bgfx_net_destroy_frame_buffer(
        FrameBufferHandle handle,
        TextureHandle* released,
        uint capacity
    );

    [LibraryImport("bgfx")]
    internal static partial TextureHandle bgfx_net_swap_chain_depth(FrameBufferHandle handle);

    [LibraryImport("bgfx")]
    internal static partial TextureHandle bgfx_net_take_released_depth();

    [LibraryImport("bgfx")]
    internal static partial void bgfx_net_release(Memory* mem);

    [LibraryImport("bgfx")]
    internal static partial uint bgfx_net_uniform_freq(UniformHandle handle);

    [LibraryImport("bgfx")]
    internal static partial uint bgfx_net_take_refusal(byte* message, uint capacity);

    [LibraryImport("bgfx")]
    internal static partial void* bgfx_net_callbacks(Callbacks* callbacks);

    [LibraryImport("bgfx")]
    internal static partial int bgfx_net_take_device_lost();

    [LibraryImport("bgfx")]
    internal static partial void bgfx_net_default_fatal(
        byte* filePath,
        ushort line,
        int code,
        byte* text
    );

    [LibraryImport("bgfx")]
    internal static partial void bgfx_net_default_trace(byte* filePath, ushort line, byte* text);

    [LibraryImport("bgfx")]
    internal static partial void bgfx_net_default_screen_shot(
        byte* filePath,
        uint width,
        uint height,
        uint pitch,
        int format,
        void* data,
        uint size,
        byte yflip
    );

    [LibraryImport("bgfx")]
    internal static partial void* bgfx_net_host_buffer_alloc(uint size);

    [LibraryImport("bgfx")]
    internal static partial void* bgfx_net_host_buffer_data(void* header);

    [LibraryImport("bgfx")]
    internal static partial void bgfx_net_host_buffer_retain(void* header);

    [LibraryImport("bgfx")]
    internal static partial int bgfx_net_host_buffer_refs(void* header);

    [LibraryImport("bgfx")]
    internal static partial void bgfx_net_host_buffer_release(void* header);

    [LibraryImport("bgfx")]
    internal static partial void* bgfx_net_host_buffer_release_fn();

    [LibraryImport("bgfx")]
    internal static partial uint bgfx_net_color_palette_size();

    [LibraryImport("bgfx")]
    internal static partial uint bgfx_net_max_frame_buffer_attachments();

    [LibraryImport("bgfx")]
    internal static partial void bgfx_net_dbg_text(ushort x, ushort y, byte attr, byte* text);

    [LibraryImport("bgfx")]
    internal static partial uint bgfx_net_layout(uint* values, uint capacity);
}
