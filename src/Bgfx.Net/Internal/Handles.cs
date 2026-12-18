using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace BgfxNet;

internal static unsafe partial class Handles
{
    private const ushort MaxUniformElements = 1023;

    private static readonly Lock s_uniformShapeLock = new();

    private static int[] s_uniformShape = [];

    internal static void Allocate(in CapsLimits limits)
    {
        AllocatePools(limits);
        s_uniformShape = new int[limits.MaxUniforms];
    }

    internal static UniformHandle RegisterUniform(
        Native.UniformHandle handle,
        [CallerMemberName] string api = ""
    )
    {
        var uniform = Register(handle, api);
        RecordUniformShape(handle);
        return uniform;
    }

    internal static ShaderHandle RegisterShader(
        Native.ShaderHandle handle,
        [CallerMemberName] string api = ""
    )
    {
        var shader = Register(handle, api);

        // bgfx grows a uniform this shader declares larger than it was created.
        var count = Native.bgfx_get_shader_uniforms(handle, null, 0);
        var uniforms = stackalloc Native.UniformHandle[count];
        Native.bgfx_get_shader_uniforms(handle, uniforms, count);
        for (var i = 0; i < count; i++)
        {
            RecordUniformShape(uniforms[i]);
        }

        return shader;
    }

    internal static ushort CheckUniformValue(
        Native.UniformHandle handle,
        ulong bytes,
        ushort num,
        UniformFreq freq,
        string name
    )
    {
        var shape = Volatile.Read(ref s_uniformShape[handle.Idx]);
        if ((UniformFreq)(shape >>> 24) != freq)
        {
            ThrowUniform(
                $"The uniform is set per {(UniformFreq)(shape >>> 24)}, not per {freq}.",
                name
            );
        }

        var declared = (ushort)shape;
        var count = num == ushort.MaxValue ? declared : num;
        if (count > declared)
        {
            ThrowUniform(
                $"The uniform was created with {declared} elements; {count} were passed.",
                name
            );
        }

        if (count > MaxUniformElements)
        {
            ThrowUniform(
                $"bgfx sets at most {MaxUniformElements} elements at once; {count} were passed.",
                name
            );
        }

        var needed = (ulong)count * UniformTypeSize((UniformType)((shape >> 16) & 0xff));
        if (bytes < needed)
        {
            ThrowUniform(
                $"The uniform needs {needed} bytes for {count} elements; {bytes} were passed.",
                name
            );
        }

        return count;
    }

    internal static uint UniformTypeSize(UniformType type) =>
        type switch
        {
            UniformType.Sampler => 4,
            UniformType.Vec4 => 16,
            UniformType.Mat3 => 36,
            UniformType.Mat4 => 64,
            _ => 0,
        };

    internal static TextureHandle RegisterVideoTexture(
        Native.TextureHandle handle,
        [CallerMemberName] string api = ""
    )
    {
        var texture = Register(handle, api);
        TexturePool.Mark(handle.Idx);
        return texture;
    }

    internal static Native.TextureHandle ResolveUpdateTarget(TextureHandle handle, string param)
    {
        var idx = TexturePool.Resolve(handle.Bits, param);
        if (TexturePool.IsMarked(idx))
        {
            throw new ArgumentException(
                "A video texture takes frames from UpdateVideoTexture, not texels.",
                param
            );
        }

        return new() { Idx = idx };
    }

    internal static Native.TextureHandle ResolveVideoTarget(TextureHandle handle, string param)
    {
        var idx = TexturePool.Resolve(handle.Bits, param);
        if (!TexturePool.IsMarked(idx))
        {
            throw new ArgumentException(
                "Frames go only to a texture from CreateVideoTexture.",
                param
            );
        }

        return new() { Idx = idx };
    }

    internal static FrameBufferHandle RegisterFrameBuffer(
        Native.FrameBufferHandle handle,
        bool destroyTextures,
        [CallerMemberName] string api = ""
    )
    {
        var frameBuffer = Register(handle, api);
        if (destroyTextures)
        {
            LendAttachments(handle);
        }

        return frameBuffer;
    }

    internal static bool TryRegisterFrameBuffer(
        Native.FrameBufferHandle native,
        bool destroyTextures,
        out FrameBufferHandle handle
    )
    {
        if (!TryRegister(native, out handle))
        {
            return false;
        }

        if (destroyTextures)
        {
            LendAttachments(native);
        }

        return true;
    }

    internal static FrameBufferHandle RegisterOwningFrameBuffer(
        Native.FrameBufferHandle handle,
        [CallerMemberName] string api = ""
    )
    {
        var frameBuffer = Register(handle, api);
        TexturePool.Lend(Register(Native.bgfx_get_texture(handle, 0)).Bits);
        return frameBuffer;
    }

    internal static TextureHandle RegisterTransient(
        Native.TextureHandle handle,
        [CallerMemberName] string api = ""
    )
    {
        if (handle.Idx == ushort.MaxValue)
        {
            Refusals.Throw(api);
        }

        return new(TexturePool.RegisterTransient(handle.Idx));
    }

    internal static FrameBufferHandle RegisterTransient(
        Native.FrameBufferHandle handle,
        [CallerMemberName] string api = ""
    )
    {
        if (handle.Idx == ushort.MaxValue)
        {
            Refusals.Throw(api);
        }

        return new(FrameBufferPool.RegisterTransient(handle.Idx));
    }

    internal static void RetireTransients()
    {
        TexturePool.RetireTransients();
        FrameBufferPool.RetireTransients();
    }

    internal static void DestroyFrameBuffer(FrameBufferHandle handle, string param) =>
        ReleaseFrameBuffer(Destroy(handle, param));

    internal static bool TryDestroyFrameBuffer(FrameBufferHandle handle)
    {
        if (!TryDestroy(handle, out var native))
        {
            return false;
        }

        ReleaseFrameBuffer(native);
        return true;
    }

    private static void ReleaseFrameBuffer(Native.FrameBufferHandle native)
    {
        var count = (int)Limits.FrameBufferAttachments;

        // Read before the destroy: once bgfx frees a released index, a new texture can take it.
        Span<ulong> held = stackalloc ulong[count + 1];
        for (byte i = 0; i < count; i++)
        {
            held[i] = TexturePool.Find(Native.bgfx_get_texture(native, i).Idx);
        }

        held[count] = TexturePool.Find(Native.bgfx_net_swap_chain_depth(native).Idx);

        var released = stackalloc Native.TextureHandle[count];
        var numReleased = Native.bgfx_net_destroy_frame_buffer(native, released, (uint)count);
        for (var i = 0; i < numReleased; i++)
        {
            foreach (var bits in held)
            {
                if (Slots.Index(bits) == released[i].Idx)
                {
                    TexturePool.RetireReleased(bits);
                }
            }
        }
    }

    internal static ulong SwapChainDepth(Native.FrameBufferHandle handle)
    {
        Native.bgfx_net_take_released_depth();
        return TexturePool.Find(Native.bgfx_net_swap_chain_depth(handle).Idx);
    }

    internal static void RetireReleasedDepth(ulong held)
    {
        if (Native.bgfx_net_take_released_depth().Idx == Slots.Index(held))
        {
            TexturePool.RetireReleased(held);
        }
    }

    private static void LendAttachments(Native.FrameBufferHandle handle)
    {
        for (byte i = 0; i < Limits.FrameBufferAttachments; i++)
        {
            TexturePool.Lend(TexturePool.Find(Native.bgfx_get_texture(handle, i).Idx));
        }
    }

    private static void RecordUniformShape(Native.UniformHandle handle)
    {
        lock (s_uniformShapeLock)
        {
            UniformInfo info;
            Native.bgfx_get_uniform_info(handle, &info);
            var freq = (int)Native.bgfx_net_uniform_freq(handle);
            Volatile.Write(
                ref s_uniformShape[handle.Idx],
                (freq << 24) | ((int)info.Type << 16) | info.Num
            );
        }
    }

    [DoesNotReturn]
    private static void ThrowUniform(string message, string name) =>
        throw new ArgumentException(message, name);
}
