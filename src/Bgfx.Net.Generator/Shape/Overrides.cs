namespace Bgfx.Net.Generator.Shape;

internal static class Overrides
{
    private const string ExternalRemarks =
        "Wraps a texture the backend already created instead of creating one. bgfx uses `_external` as given: a value that is not a live texture of the backend renderer is undefined behaviour in the native renderer.";
    private const string ExternalDoc =
        "Backend texture to wrap, as its native handle or pointer value.";

    public static readonly IReadOnlyList<FuncEntry> Functions =
    [
        new("init_ctor", "7a5a8165", FuncMode.NativeOnly),
        new("init", "182afeec", FuncMode.NativeOnly),
        new("shutdown", "00e6e634", FuncMode.NativeOnly),
        new("reset", "7346df91", FuncMode.NativeOnly),
        new("frame", "b694981b", FuncMode.NativeOnly),
        new("get_stats", "41000523", FuncMode.NativeOnly),
        new("get_internal_data", "53055200", FuncMode.NativeOnly),
        new("alloc", "e900a4cd", FuncMode.NativeOnly),
        new("copy", "72245520", FuncMode.NativeOnly),
        new("make_ref_release", "7fd62725", FuncMode.NativeOnly),
        new("dbg_text_printf", "ec2eec2e", FuncMode.NotEmitted),
        new("dbg_text_image", "a8715b0f", FuncMode.NativeOnly),
        new("encoder_begin", "a25f96a1", FuncMode.NativeOnly),
        new("encoder_end", "fa9b1781", FuncMode.NativeOnly),
        new("alloc_transient_index_buffer", "765f2e35", FuncMode.NativeOnly),
        new("alloc_transient_vertex_buffer", "2501b4ca", FuncMode.NativeOnly),
        new("alloc_transient_buffers", "f286d851", FuncMode.NativeOnly),
        new("alloc_instance_data_buffer", "56df7eba", FuncMode.NativeOnly),
        new("get_avail_transient_vertex_buffer", "b6fb470d", FuncMode.NativeOnly),
        new("get_avail_transient_index_buffer", "f8fe8a80", FuncMode.Generated),
        new("get_avail_instance_data_buffer", "59da0d0c", FuncMode.NativeOnly),
        new("set_transient_index_buffer", "ceea3028", FuncMode.NativeOnly, EncoderTwin: true),
        new(
            "set_transient_vertex_buffer_with_layout",
            "1d24775c",
            FuncMode.NativeOnly,
            EncoderTwin: true
        ),
        new("set_instance_data_buffer", "134ed2ab", FuncMode.NativeOnly, EncoderTwin: true),
        new("set_uniform_ref", "2c237c21", FuncMode.NativeOnly, EncoderTwin: true),
        new("vertex_layout_add", "c7cb9b1c", FuncMode.NativeOnly),
        new("vertex_layout_skip", "a743acf5", FuncMode.NativeOnly),
        new("vertex_pack", "5cb103f1", FuncMode.NativeOnly),
        new("vertex_unpack", "76d4e029", FuncMode.NativeOnly),
        new("vertex_convert", "1d98eec7", FuncMode.NativeOnly),
        new("topology_convert", "981cf671", FuncMode.NativeOnly),
        new("topology_sort_tri_list", "03b71e43", FuncMode.NativeOnly),
        new("alloc_transform", "a4eb2245", FuncMode.NativeOnly, EncoderTwin: true),
        new("create_frame_buffer", "21c8f8ad", FuncMode.NativeOnly),
        new("create_frame_buffer_scaled", "a9e99939", FuncMode.NativeOnly),
        new("create_frame_buffer_from_handles", "2a418ea7", FuncMode.NativeOnly),
        new("create_frame_buffer_from_attachment", "1b09198a", FuncMode.NativeOnly),
        new("destroy_frame_buffer", "bb11dee2", FuncMode.NativeOnly),
        new("create_program", "9f90736c", FuncMode.NativeOnly),
        new("create_compute_program", "ba8870fd", FuncMode.NativeOnly),
        new("get_shader_uniforms", "45990061", FuncMode.NativeOnly),
        new("set_view_order", "436c64d5", FuncMode.NativeOnly),
        new("read_buffer", "7b68a19f", FuncMode.NativeOnly),
        new("read_texture", "f6b5e7d8", FuncMode.NativeOnly),
        new("get_direct_access_ptr", "92e6319f", FuncMode.NativeOnly),
        new("make_ref", "72245520", FuncMode.NativeOnly),
        new("set_vertex_buffer", "4a6f6480", FuncMode.NativeOnly, EncoderTwin: true),
        new("set_dynamic_vertex_buffer", "f37e3842", FuncMode.NativeOnly, EncoderTwin: true),
        new("set_transient_vertex_buffer", "1a887ae3", FuncMode.NativeOnly, EncoderTwin: true),
        new("alloc_transient_texture_2d", "f5614c12", FuncMode.NativeOnly),
        new("alloc_transient_texture_3d", "90bd37f2", FuncMode.NativeOnly),
        new("alloc_transient_texture_cube", "4e44b162", FuncMode.NativeOnly),
        new("alloc_transient_frame_buffer_from_handles", "5cf3cd93", FuncMode.NativeOnly),
        new("alloc_transient_frame_buffer_from_attachment", "4ac7a16c", FuncMode.NativeOnly),
        new("dbg_text_vprintf", "18ef4080", FuncMode.NotEmitted),
        new(
            "get_renderer_name",
            "9c89b9aa",
            FuncMode.Generated,
            Guard: Guard.ContextFree,
            Return: new ReturnRule.Utf8()
        ),
        new(
            "get_caps",
            "f42902b1",
            FuncMode.Generated,
            Guard: Guard.Unlocked,
            Return: new ReturnRule.Copy()
        ),
        new("get_renderer_type", "85770d0b", FuncMode.Generated, Guard: Guard.Unlocked),
        new(
            "get_supported_renderers",
            "22ff9345",
            FuncMode.Generated,
            [new OutSpanRule("_enum", "_max")],
            Guard.ContextFree
        ),
        new(
            "render_frame",
            "1054dbce",
            FuncMode.Generated,
            Guard: Guard.RenderThread,
            Return: new ReturnRule.Through("Threads.LatchRenderThread")
        ),
        new("calc_texture_size", "fb1a0ca5", FuncMode.Generated, Guard: Guard.ContextFree),
        new(
            "set_debug",
            "ca9988b3",
            FuncMode.Generated,
            [new FlagsRule("_debug", "DebugFlags")],
            Guard.ApiThread
        ),
        new("dbg_text_clear", "aff24177", FuncMode.Generated, Guard: Guard.ApiThread),
        new(
            "request_screen_shot",
            "46208729",
            FuncMode.Generated,
            [new OptionalHandleRule("_handle"), new StringRule("_filePath", null, MaxBytes: 1023)],
            Guard.ApiThread
        ),
        new(
            "set_view_frame_buffer",
            "9668d442",
            FuncMode.Generated,
            [new OptionalHandleRule("_handle")]
        ),
        new(
            "create_index_buffer",
            "05baecfa",
            FuncMode.Generated,
            [new MemoryRule("_mem", Texture: false), new FlagsRule("_flags", "BufferFlags")],
            Return: new ReturnRule.Register()
        ),
        new("destroy_index_buffer", "0dc1974d", FuncMode.Generated, [new DestroyRule("_handle")]),
        new(
            "create_dynamic_index_buffer_mem",
            "8a3fed3c",
            FuncMode.Generated,
            [new MemoryRule("_mem", Texture: false), new FlagsRule("_flags", "BufferFlags")],
            Return: new ReturnRule.Register()
        ),
        new(
            "create_vertex_buffer",
            "6cc10843",
            FuncMode.Generated,
            [new MemoryRule("_mem", Texture: false), new FlagsRule("_flags", "BufferFlags")],
            Return: new ReturnRule.Register()
        ),
        new("destroy_vertex_buffer", "5d20fe51", FuncMode.Generated, [new DestroyRule("_handle")]),
        new(
            "create_vertex_layout",
            "fcd560f0",
            FuncMode.Generated,
            Return: new ReturnRule.Register()
        ),
        new(
            "destroy_vertex_layout",
            "ce646635",
            FuncMode.Generated,
            [new DestroyRule("_layoutHandle")]
        ),
        new(
            "create_dynamic_vertex_buffer_mem",
            "f46dc4d9",
            FuncMode.Generated,
            [new MemoryRule("_mem", Texture: false), new FlagsRule("_flags", "BufferFlags")],
            Return: new ReturnRule.Register()
        ),
        new(
            "create_dynamic_index_buffer",
            "be46aa3d",
            FuncMode.Generated,
            [new FlagsRule("_flags", "BufferFlags")],
            Return: new ReturnRule.Register(),
            TryTwin: true
        ),
        new(
            "create_dynamic_vertex_buffer",
            "1e9d0a7a",
            FuncMode.Generated,
            [new FlagsRule("_flags", "BufferFlags")],
            Return: new ReturnRule.Register(),
            TryTwin: true
        ),
        new(
            "destroy_dynamic_index_buffer",
            "456255d7",
            FuncMode.Generated,
            [new DestroyRule("_handle")]
        ),
        new(
            "destroy_dynamic_vertex_buffer",
            "3d96cc4b",
            FuncMode.Generated,
            [new DestroyRule("_handle")]
        ),
        new(
            "create_indirect_buffer",
            "aff8254b",
            FuncMode.Generated,
            Return: new ReturnRule.Register()
        ),
        new(
            "destroy_indirect_buffer",
            "7f223611",
            FuncMode.Generated,
            [new DestroyRule("_handle")]
        ),
        new(
            "update_dynamic_index_buffer",
            "a6b0c208",
            FuncMode.Generated,
            [new MemoryRule("_mem", Texture: false)],
            Return: new ReturnRule.Refusable()
        ),
        new(
            "update_dynamic_vertex_buffer",
            "f13ab6ec",
            FuncMode.Generated,
            [new MemoryRule("_mem", Texture: false)],
            Return: new ReturnRule.Refusable()
        ),
        new(
            "create_shader",
            "dddb3bc6",
            FuncMode.Generated,
            [new MemoryRule("_mem", Texture: false)],
            Return: new ReturnRule.Register()
        ),
        new("destroy_shader", "88a4910b", FuncMode.Generated, [new DestroyRule("_handle")]),
        new("destroy_program", "ea7e3ed0", FuncMode.Generated, [new DestroyRule("_handle")]),
        new(
            "set_index_buffer_name",
            "69198d15",
            FuncMode.Generated,
            [new StringRule("_name", "_len")]
        ),
        new(
            "set_vertex_buffer_name",
            "5bb7d929",
            FuncMode.Generated,
            [new StringRule("_name", "_len")]
        ),
        new("set_shader_name", "ecbd9f53", FuncMode.Generated, [new StringRule("_name", "_len")]),
        new("set_texture_name", "225367b7", FuncMode.Generated, [new StringRule("_name", "_len")]),
        new(
            "set_frame_buffer_name",
            "031c6dc4",
            FuncMode.Generated,
            [new StringRule("_name", "_len")]
        ),
        new(
            "set_view_name",
            "74c89c18",
            FuncMode.Generated,
            [new StringRule("_name", "_len", MaxBytes: 248)]
        ),
        new(
            "is_texture_valid",
            "8ed0808d",
            FuncMode.Generated,
            [
                new SplitFlagsRule("_flags", "TextureFlags", "SamplerFlags"),
                new AnyValueRule("_format"),
                new AnyValueRule("_flags"),
            ],
            Guard.Unlocked
        ),
        new(
            "is_video_codec_valid",
            "13b4f4cb",
            FuncMode.Generated,
            [new EnumRule("_chroma", "VideoChroma")],
            Guard.Unlocked
        ),
        new(
            "is_frame_buffer_valid",
            "8eeca81e",
            FuncMode.Generated,
            [new InSpanRule("_attachment", "_num")]
        ),
        new(
            "create_texture",
            "aec2abe3",
            FuncMode.Generated,
            [
                new MemoryRule("_mem", Texture: true),
                new SplitFlagsRule("_flags", "TextureFlags", "SamplerFlags"),
                new OptionalOutRule("_info"),
            ],
            Return: new ReturnRule.Register()
        ),
        new(
            "create_texture_2d",
            "6462c2b4",
            FuncMode.Generated,
            [
                new MemoryRule("_mem", Texture: true),
                new SplitFlagsRule("_flags", "TextureFlags", "SamplerFlags"),
                new TwinFixedRule("_mem", "null"),
                new SplitArgRule(
                    "_external",
                    "External",
                    ExternalRemarks,
                    Requires: ["TextureExternal"]
                ),
                new DocRule("_external", ExternalDoc),
            ],
            Return: new ReturnRule.Register(),
            TryTwin: true
        ),
        new(
            "create_texture_2d_scaled",
            "f327484a",
            FuncMode.Generated,
            [new SplitFlagsRule("_flags", "TextureFlags", "SamplerFlags")],
            Return: new ReturnRule.Register()
        ),
        new(
            "create_texture_3d",
            "64a001d4",
            FuncMode.Generated,
            [
                new MemoryRule("_mem", Texture: true),
                new SplitFlagsRule("_flags", "TextureFlags", "SamplerFlags"),
                new TwinFixedRule("_mem", "null"),
                new SplitArgRule(
                    "_external",
                    "External",
                    ExternalRemarks,
                    Requires: ["TextureExternal"]
                ),
                new DocRule("_external", ExternalDoc),
            ],
            Return: new ReturnRule.Register()
        ),
        new(
            "create_texture_cube",
            "647dd9e4",
            FuncMode.Generated,
            [
                new MemoryRule("_mem", Texture: true),
                new SplitFlagsRule("_flags", "TextureFlags", "SamplerFlags"),
                new TwinFixedRule("_mem", "null"),
                new SplitArgRule(
                    "_external",
                    "External",
                    ExternalRemarks,
                    Requires: ["TextureExternal"]
                ),
                new DocRule("_external", ExternalDoc),
            ],
            Return: new ReturnRule.Register()
        ),
        new(
            "destroy_texture",
            "916798ef",
            FuncMode.Generated,
            [
                new DestroyRule(
                    "_handle",
                    BgfxOwned: "A frame buffer owns the texture, which goes when the last frame buffer holding it is destroyed, or the texture is transient, which bgfx frees."
                ),
            ]
        ),
        new(
            "update_texture_2d",
            "8db29367",
            FuncMode.Generated,
            [new UpdateTargetRule("_handle"), new MemoryRule("_mem", Texture: false)],
            Return: new ReturnRule.Refusable()
        ),
        new(
            "update_texture_3d",
            "a723588b",
            FuncMode.Generated,
            [new UpdateTargetRule("_handle"), new MemoryRule("_mem", Texture: false)],
            Return: new ReturnRule.Refusable()
        ),
        new(
            "update_texture_cube",
            "02d1559c",
            FuncMode.Generated,
            [
                new UpdateTargetRule("_handle"),
                new IndexRule("_side", "CubeSides"),
                new MemoryRule("_mem", Texture: false),
            ],
            Return: new ReturnRule.Refusable()
        ),
        new("clear_texture", "1153b33b", FuncMode.Generated, Return: new ReturnRule.Refusable()),
        new(
            "get_texture",
            "1b7e5bb4",
            FuncMode.Generated,
            [
                new IndexRule("_attachment", "FrameBufferAttachments"),
                new DocRule("_attachment", "Attachment index."),
            ],
            Return: new ReturnRule.Wrap()
        ),
        new(
            "create_frame_buffer_from_swap_chain",
            "41b3ce9d",
            FuncMode.Generated,
            Return: new ReturnRule.Register(),
            Requires: ["SwapChain"]
        ),
        new("update_swap_chain", "c6d37de9", FuncMode.NativeOnly),
        new(
            "create_uniform",
            "c90268e3",
            FuncMode.Generated,
            [new StringRule("_name", null, MaxBytes: 254)],
            Return: new ReturnRule.Register()
        ),
        new(
            "create_uniform_with_freq",
            "7ddbd6c5",
            FuncMode.Generated,
            [new StringRule("_name", null, MaxBytes: 254)],
            Return: new ReturnRule.Register()
        ),
        new("destroy_uniform", "a2b7c778", FuncMode.Generated, [new DestroyRule("_handle")]),
        new("get_uniform_info", "c681d02c", FuncMode.Generated),
        new(
            "create_occlusion_query",
            "74ad9c60",
            FuncMode.Generated,
            Return: new ReturnRule.Register()
        ),
        new("get_result", "158587ca", FuncMode.Generated, [new OptionalOutRule("_result")]),
        new(
            "destroy_occlusion_query",
            "d5f95586",
            FuncMode.Generated,
            [new DestroyRule("_handle")]
        ),
        new(
            "set_palette_color",
            "f8b74a3e",
            FuncMode.Generated,
            [new IndexRule("_index", "ColorPalette")]
        ),
        new(
            "set_palette_color_rgba32f",
            "540766db",
            FuncMode.Generated,
            [new IndexRule("_index", "ColorPalette")]
        ),
        new(
            "set_palette_color_rgba8",
            "480c82e5",
            FuncMode.Generated,
            [new IndexRule("_index", "ColorPalette")]
        ),
        new("set_view_rect", "3728e6e6", FuncMode.Generated),
        new("set_view_rect_ratio", "62d76ece", FuncMode.Generated),
        new("set_view_scissor", "392f46ae", FuncMode.Generated),
        new("set_view_depth_bias", "e6936fab", FuncMode.Generated),
        new("set_view_sample_mask", "48913b7a", FuncMode.Generated),
        new("set_view_mode", "fc6792b0", FuncMode.Generated),
        new("set_view_shading_rate", "bec2a922", FuncMode.Generated),
        new("reset_view", "3b9a58d6", FuncMode.Generated),
        new(
            "set_view_clear",
            "db46f1e3",
            FuncMode.Generated,
            [new FlagsRule("_flags", "ClearFlags"), new UnitRangeRule("_depth")]
        ),
        new(
            "set_view_clear_mrt",
            "72067a63",
            FuncMode.Generated,
            [
                new FlagsRule("_flags", "ClearFlags"),
                new UnitRangeRule("_depth"),
                new IndexRule("_c0", "ColorPalette"),
                new IndexRule("_c1", "ColorPalette"),
                new IndexRule("_c2", "ColorPalette"),
                new IndexRule("_c3", "ColorPalette"),
                new IndexRule("_c4", "ColorPalette"),
                new IndexRule("_c5", "ColorPalette"),
                new IndexRule("_c6", "ColorPalette"),
                new IndexRule("_c7", "ColorPalette"),
            ],
            Name: "SetViewClearMrt"
        ),
        new(
            "set_view_transform",
            "db4ecdfc",
            FuncMode.Generated,
            [new MatrixRule("_view", null), new MatrixRule("_proj", null)]
        ),
        new(
            "set_view_uniform",
            "16370301",
            FuncMode.Generated,
            [new UniformValueRule("_value", "_num", "_handle", "View")]
        ),
        new(
            "set_frame_uniform",
            "2c237c21",
            FuncMode.Generated,
            [new UniformValueRule("_value", "_num", "_handle", "Frame")]
        ),
        new(
            "set_marker",
            "5bc7eef8",
            FuncMode.Generated,
            [new StringRule("_name", "_len", MaxBytes: 1022)],
            EncoderTwin: true
        ),
        new(
            "set_state",
            "0d2d597d",
            FuncMode.Generated,
            [new FlagsRule("_state", "StateFlags"), new IndependentBlendRule("_rgba", "_state")],
            EncoderTwin: true
        ),
        new("set_condition", "c0a4591c", FuncMode.Generated, EncoderTwin: true),
        new(
            "set_stencil",
            "1c2d0606",
            FuncMode.Generated,
            [
                new FlagsRule("_fstencil", "StencilFlags"),
                new FlagsRule("_bstencil", "StencilFlags"),
            ],
            EncoderTwin: true
        ),
        new("set_sample_mask", "0abf445a", FuncMode.Generated, EncoderTwin: true),
        new(
            "set_scissor",
            "5a7d7524",
            FuncMode.Generated,
            Return: new ReturnRule.Cache("ScissorCache"),
            EncoderTwin: true
        ),
        new(
            "set_scissor_cached",
            "1e3ecd80",
            FuncMode.Generated,
            [new CacheRule("_cache", "ScissorCache", null)],
            EncoderTwin: true
        ),
        new(
            "set_depth_control",
            "e33855cd",
            FuncMode.Generated,
            Return: new ReturnRule.Cache("DepthControlCache"),
            EncoderTwin: true
        ),
        new(
            "set_depth_control_cached",
            "1e3ecd80",
            FuncMode.Generated,
            [new CacheRule("_cache", "DepthControlCache", null)],
            EncoderTwin: true
        ),
        new(
            "set_transform",
            "48a23dbf",
            FuncMode.Generated,
            [new MatrixRule("_mtx", "_num")],
            Return: new ReturnRule.Cache("TransformCache", "_num"),
            EncoderTwin: true
        ),
        new(
            "set_transform_cached",
            "36120ee4",
            FuncMode.Generated,
            [new CacheRule("_cache", "TransformCache", "_num")],
            EncoderTwin: true
        ),
        new(
            "set_uniform",
            "2c237c21",
            FuncMode.Generated,
            [new UniformValueRule("_value", "_num", "_handle", "Draw")],
            EncoderTwin: true
        ),
        new(
            "set_index_buffer",
            "0217317d",
            FuncMode.Generated,
            [new DefaultRule("_firstIndex", "0"), new DefaultRule("_numIndices", "UINT32_MAX")],
            EncoderTwin: true
        ),
        new(
            "set_dynamic_index_buffer",
            "6a921cc7",
            FuncMode.Generated,
            [new DefaultRule("_firstIndex", "0"), new DefaultRule("_numIndices", "UINT32_MAX")],
            EncoderTwin: true
        ),
        new(
            "set_vertex_buffer_with_layout",
            "9c67ffbb",
            FuncMode.Generated,
            [
                new IndexRule("_stream", "MaxVertexStreams"),
                new DefaultRule("_startVertex", "0"),
                new DefaultRule("_numVertices", "UINT32_MAX"),
            ],
            EncoderTwin: true
        ),
        new(
            "set_dynamic_vertex_buffer_with_layout",
            "7a1d3da1",
            FuncMode.Generated,
            [
                new IndexRule("_stream", "MaxVertexStreams"),
                new DefaultRule("_startVertex", "0"),
                new DefaultRule("_numVertices", "UINT32_MAX"),
            ],
            Return: new ReturnRule.Refusable(),
            EncoderTwin: true
        ),
        new("set_vertex_count", "0abf445a", FuncMode.Generated, EncoderTwin: true),
        new(
            "set_instance_data_from_vertex_buffer",
            "83a008a1",
            FuncMode.Generated,
            Return: new ReturnRule.Refusable(),
            EncoderTwin: true
        ),
        new(
            "set_instance_data_from_dynamic_vertex_buffer",
            "54a86f5b",
            FuncMode.Generated,
            Return: new ReturnRule.Refusable(),
            EncoderTwin: true
        ),
        new("set_instance_count", "0abf445a", FuncMode.Generated, EncoderTwin: true),
        new(
            "set_texture",
            "af8c2c80",
            FuncMode.Generated,
            [
                new IndexRule("_stage", "MaxTextureSamplers"),
                new OptionalHandleRule("_handle"),
                new FlagsRule("_flags", "SamplerFlags"),
            ],
            EncoderTwin: true
        ),
        new(
            "set_texture_view",
            "7ac6fe74",
            FuncMode.Generated,
            [
                new IndexRule("_stage", "MaxTextureSamplers"),
                new OptionalHandleRule("_handle"),
                new FlagsRule("_flags", "SamplerFlags"),
            ],
            EncoderTwin: true
        ),
        new("touch", "3b9a58d6", FuncMode.Generated, EncoderTwin: true),
        new(
            "submit",
            "45517b55",
            FuncMode.Generated,
            [new OptionalHandleRule("_program"), new FlagsRule("_flags", "DiscardFlags")],
            EncoderTwin: true
        ),
        new(
            "submit_occlusion_query",
            "87897671",
            FuncMode.Generated,
            [
                new OptionalHandleRule("_program"),
                new OptionalHandleRule("_occlusionQuery"),
                new FlagsRule("_flags", "DiscardFlags"),
            ],
            EncoderTwin: true
        ),
        new(
            "submit_indirect",
            "abfd1cb0",
            FuncMode.Generated,
            [new OptionalHandleRule("_program"), new FlagsRule("_flags", "DiscardFlags")],
            EncoderTwin: true,
            Requires: ["DrawIndirect"]
        ),
        new(
            "submit_indirect_count",
            "49f2910d",
            FuncMode.Generated,
            [new OptionalHandleRule("_program"), new FlagsRule("_flags", "DiscardFlags")],
            EncoderTwin: true,
            Requires: ["DrawIndirect", "DrawIndirectCount"]
        ),
        new(
            "set_compute_index_buffer",
            "523c078f",
            FuncMode.Generated,
            [new IndexRule("_stage", "MaxComputeBindings")],
            Return: new ReturnRule.Refusable(),
            EncoderTwin: true
        ),
        new(
            "set_compute_vertex_buffer",
            "70226681",
            FuncMode.Generated,
            [new IndexRule("_stage", "MaxComputeBindings")],
            Return: new ReturnRule.Refusable(),
            EncoderTwin: true
        ),
        new(
            "set_compute_dynamic_index_buffer",
            "f60fad6d",
            FuncMode.Generated,
            [new IndexRule("_stage", "MaxComputeBindings")],
            Return: new ReturnRule.Refusable(),
            EncoderTwin: true
        ),
        new(
            "set_compute_dynamic_vertex_buffer",
            "762d3f47",
            FuncMode.Generated,
            [new IndexRule("_stage", "MaxComputeBindings")],
            Return: new ReturnRule.Refusable(),
            EncoderTwin: true
        ),
        new(
            "set_compute_indirect_buffer",
            "46fc5275",
            FuncMode.Generated,
            [new IndexRule("_stage", "MaxComputeBindings")],
            EncoderTwin: true
        ),
        new(
            "set_image",
            "35b03428",
            FuncMode.Generated,
            [
                new IndexRule("_stage", "MaxComputeBindings"),
                new OptionalHandleRule("_handle"),
                new UnboundFormatRule("_format", "_handle"),
            ],
            EncoderTwin: true
        ),
        new(
            "set_image_view",
            "325aca6c",
            FuncMode.Generated,
            [
                new IndexRule("_stage", "MaxComputeBindings"),
                new OptionalHandleRule("_handle"),
                new UnboundFormatRule("_format", "_handle"),
            ],
            EncoderTwin: true
        ),
        new(
            "dispatch",
            "6ce13b55",
            FuncMode.Generated,
            [new OptionalHandleRule("_program"), new FlagsRule("_flags", "DiscardFlags")],
            EncoderTwin: true,
            Requires: ["Compute"]
        ),
        new(
            "dispatch_indirect",
            "07eedb6e",
            FuncMode.Generated,
            [new OptionalHandleRule("_program"), new FlagsRule("_flags", "DiscardFlags")],
            EncoderTwin: true,
            Requires: ["Compute"]
        ),
        new(
            "discard",
            "34ca9e83",
            FuncMode.Generated,
            [new FlagsRule("_flags", "DiscardFlags")],
            EncoderTwin: true
        ),
        new(
            "blit",
            "5a7514b2",
            FuncMode.Generated,
            Return: new ReturnRule.Refusable(),
            EncoderTwin: true
        ),
        new(
            "blit_buffer",
            "08a57c14",
            FuncMode.Generated,
            Return: new ReturnRule.Refusable(),
            EncoderTwin: true
        ),
        new(
            "blit_to_buffer",
            "db54a479",
            FuncMode.Generated,
            Return: new ReturnRule.Refusable(),
            EncoderTwin: true
        ),
        new(
            "blit_from_buffer",
            "67c700cd",
            FuncMode.Generated,
            Return: new ReturnRule.Refusable(),
            EncoderTwin: true
        ),
        new(
            "attachment_init",
            "94f6a009",
            FuncMode.Generated,
            [new FlagsRule("_flags", "AttachmentFlags")],
            Guard.ContextFree
        ),
        new("texture_region_init", "91e0e1ef", FuncMode.Generated, Guard: Guard.ContextFree),
        new("buffer_region_init_texture", "fc484748", FuncMode.Generated),
        new("buffer_region_init_buffer", "aa842160", FuncMode.Generated, Guard: Guard.ContextFree),
        new("vertex_layout_begin", "f59b8459", FuncMode.Generated, Guard: Guard.ContextFree),
        new("vertex_layout_decode", "2ee01b62", FuncMode.Generated, Guard: Guard.ContextFree),
        new("vertex_layout_has", "3f2d8d17", FuncMode.Generated, Guard: Guard.ContextFree),
        new(
            "vertex_layout_end",
            "00e6e634",
            FuncMode.Generated,
            Guard: Guard.ContextFree,
            Return: new ReturnRule.This()
        ),
        new("vertex_layout_get_offset", "3e8df3e3", FuncMode.Generated, Guard: Guard.ContextFree),
        new("vertex_layout_get_stride", "3e8223be", FuncMode.Generated, Guard: Guard.ContextFree),
        new("vertex_layout_get_size", "d631e0d2", FuncMode.Generated, Guard: Guard.ContextFree),
    ];

    public static readonly IReadOnlyList<StructEntry> Structs =
    [
        new("bgfx_caps_gpu_t", "be1486bd", StructMode.ReadOnly, []),
        new("bgfx_caps_limits_t", "8ecf47cd", StructMode.ReadOnly, []),
        new(
            "bgfx_caps_t",
            "b1f756d7",
            StructMode.ReadOnly,
            [
                new FlagsRule("supported", "CapsFlags"),
                new FlagsRule("formats", "CapsFormatFlags"),
                new FlagsRule("codecs", "CapsVideoCodecFlags"),
            ]
        ),
        new("bgfx_internal_data_t", "071bdfce", StructMode.Internal, []),
        new(
            "bgfx_platform_data_t",
            "6ab5e2fa",
            StructMode.Mutable,
            [new NativeHandleRule("context"), new NativeHandleRule("queue")]
        ),
        new(
            "bgfx_swap_chain_t",
            "b1326467",
            StructMode.Mutable,
            [
                new NativeHandleRule("nwh"),
                new NativeHandleRule("ndt"),
                new FlagsRule("flags", "SwapChainFlags"),
                new NullableRule("formatColor", "TextureFormat::Count"),
                new NullableRule("colorSpace", "ColorSpace::Count"),
                new NullableRule("formatDepthStencil", "TextureFormat::Count"),
                new OptionalHandleRule("depth"),
                new ZeroDefaultRule("numBackBuffers"),
            ]
        ),
        new(
            "bgfx_init_limits_t",
            "07ae9e2b",
            StructMode.Mutable,
            [
                new ZeroDefaultRule("maxEncoders"),
                new ZeroDefaultRule("numDrawCalls"),
                new NullableRule("numDrawCallPeakFrames"),
                new ZeroDefaultRule("minViews"),
                new ZeroDefaultRule("minResourceCbSize"),
                new ZeroDefaultRule("minTransientVbSize"),
                new ZeroDefaultRule("minTransientIbSize"),
                new ZeroDefaultRule("minUniformBufferSize"),
                new ZeroDefaultRule("minUniformCacheSize"),
                new NullableRule("numTransientKeepFrames"),
            ]
        ),
        new(
            "bgfx_init_t",
            "a8bb9027",
            StructMode.Mutable,
            [
                new NullableRule("type"),
                new NullableRule("backendType"),
                new FlagsRule("capabilities", "CapsFlags"),
                new NullableRule("capabilities"),
                new NullableRule("debug"),
                new FlagsRule("diagnostics", "DiagnosticFlags"),
                new NullableRule("profile"),
                new NullableRule("fallback"),
                new FlagsRule("reset", "ResetFlags"),
                new HiddenRule("callback"),
                new NativeHandleRule("allocator"),
            ]
        ),
        new("bgfx_memory_t", "2704c314", StructMode.Internal, []),
        new("bgfx_transient_index_buffer_t", "aeca5bf7", StructMode.Internal, []),
        new("bgfx_transient_vertex_buffer_t", "204b2f36", StructMode.Internal, []),
        new("bgfx_instance_data_buffer_t", "cbfde189", StructMode.Internal, []),
        new("bgfx_video_decoder_init_t", "d7ccb23b", StructMode.Internal, []),
        new("bgfx_video_decoder_frame_t", "8fb408ef", StructMode.Internal, []),
        new("bgfx_transform_t", "ddb86eb1", StructMode.Internal, []),
        new("bgfx_texture_region_t", "50159a15", StructMode.Mutable, []),
        new("bgfx_buffer_region_t", "81ff5fe1", StructMode.Mutable, []),
        new("bgfx_texture_info_t", "ae74d6b1", StructMode.ReadOnly, []),
        new("bgfx_video_decoder_au_t", "0b68554f", StructMode.Mutable, []),
        new("bgfx_uniform_info_t", "79761bb4", StructMode.ReadOnly, []),
        new(
            "bgfx_attachment_t",
            "c5b93fd8",
            StructMode.Mutable,
            [
                new NullableRule("access", "Access::Write"),
                new ZeroDefaultRule("numLayers", "1"),
                new FlagsRule("flags", "AttachmentFlags"),
                new NullableRule("flags", "BGFX_ATTACHMENT_AUTO_GEN_MIPS"),
            ]
        ),
        new("bgfx_view_stats_t", "592f0cd1", StructMode.ReadOnly, []),
        new("bgfx_encoder_stats_t", "a37592cd", StructMode.ReadOnly, []),
        new(
            "bgfx_stats_t",
            "b475f38e",
            StructMode.ReadOnly,
            [new OmitRule("viewStats"), new OmitRule("encoderStats")]
        ),
        new("bgfx_vertex_layout_t", "85788cdb", StructMode.ReadOnly, []),
    ];

    public static readonly IReadOnlyList<FlagRename> FlagRenames =
    [
        new("Stencil", "None", "Default"),
    ];

    public static readonly IReadOnlyList<Lifetime> Lifetimes =
    [
        new("TextureHandle", "MaxTextures", RefCounted: false),
        new("ShaderHandle", "MaxShaders", RefCounted: true, Registrar: "RegisterShader"),
        new("ProgramHandle", "MaxPrograms", RefCounted: true),
        new("UniformHandle", "MaxUniforms", RefCounted: true, Registrar: "RegisterUniform"),
        new("VertexLayoutHandle", "MaxVertexLayouts", RefCounted: true),
        new("IndexBufferHandle", "MaxIndexBuffers", RefCounted: false),
        new("VertexBufferHandle", "MaxVertexBuffers", RefCounted: false),
        new("DynamicIndexBufferHandle", "MaxDynamicIndexBuffers", RefCounted: false),
        new("DynamicVertexBufferHandle", "MaxDynamicVertexBuffers", RefCounted: false),
        new("IndirectBufferHandle", "MaxVertexBuffers", RefCounted: false),
        new("FrameBufferHandle", "MaxFrameBuffers", RefCounted: false),
        new("OcclusionQueryHandle", "MaxOcclusionQueries", RefCounted: false),
    ];
}
