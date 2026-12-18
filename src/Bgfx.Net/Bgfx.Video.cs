namespace BgfxNet;

/// <summary>Chroma subsampling, as <see cref="Bgfx.IsVideoCodecValid"/> takes it.</summary>
public enum VideoChroma : byte
{
    /// <summary>4:2:0.</summary>
    Yuv420 = 0,

    /// <summary>4:2:2.</summary>
    Yuv422 = 2,

    /// <summary>4:4:4.</summary>
    Yuv444 = 4,
}

public static unsafe partial class Bgfx
{
    /// <summary>
    /// Creates a texture the renderer decodes video into. Needs <see cref="Init.VideoDecode"/> and a codec the
    /// renderer reports in <see cref="Caps.Codecs"/>; throws <see cref="BgfxRefusedException"/> with
    /// <see cref="BgfxRefusal.VideoUnsupported"/> when either is missing or the parameter sets describe a stream it
    /// does not decode.
    /// </summary>
    /// <param name="width">Width of the decoded frames.</param>
    /// <param name="height">Height of the decoded frames.</param>
    /// <param name="format">Format the renderer decodes into.</param>
    /// <param name="codec">Codec of the stream.</param>
    /// <param name="parameterSets">Codec parameter sets, for H.264 the SPS and PPS NAL units in Annex B form.</param>
    /// <param name="initFlags">Decoder lifetime flags.</param>
    /// <param name="cachedAuBytes">
    /// Soft cap in bytes on the queue of access units waiting to decode; 0 for the default. Ignored with
    /// <see cref="VideoDecoderInitFlags.Retain"/>.
    /// </param>
    /// <param name="textureFlags">Texture flags.</param>
    /// <param name="samplerFlags">Sampler flags.</param>
    /// <returns>The video texture; feed it with <see cref="UpdateVideoTexture"/>.</returns>
    /// <exception cref="BgfxRefusedException">bgfx refused; <see cref="BgfxRefusedException.Reason"/> says why.</exception>
    public static TextureHandle CreateVideoTexture(
        ushort width,
        ushort height,
        TextureFormat format,
        VideoCodec codec,
        ReadOnlySpan<byte> parameterSets,
        VideoDecoderInitFlags initFlags = VideoDecoderInitFlags.None,
        uint cachedAuBytes = 0,
        TextureFlags textureFlags = TextureFlags.None,
        SamplerFlags samplerFlags = SamplerFlags.None
    )
    {
        using var session = Session.Enter();
        Limits.CheckTextureFormat(format, nameof(format));
        var flags = FlagFields.CheckSplit(
            textureFlags,
            samplerFlags,
            nameof(textureFlags),
            nameof(samplerFlags)
        );
        Limits.CheckEnum((uint)codec, (uint)VideoCodec.Count, nameof(codec));
        var mem = Upload.VideoInit(codec, parameterSets, initFlags, cachedAuBytes);
        Refusals.Discard();
        return Handles.RegisterVideoTexture(
            Native.bgfx_create_texture_2d(width, height, 0, 1, format, flags, mem, 0)
        );
    }

    /// <summary>
    /// Feeds a video texture: <paramref name="bitstream"/> holds the access units back to back, and
    /// <paramref name="accessUnits"/> their sizes, which must add up to the bitstream's length. With neither,
    /// this only advances presentation to <paramref name="presentationTimeUs"/>.
    /// </summary>
    public static void UpdateVideoTexture(
        TextureHandle handle,
        long presentationTimeUs,
        ReadOnlySpan<byte> bitstream = default,
        ReadOnlySpan<VideoDecoderAu> accessUnits = default,
        VideoDecodeFrameFlags flags = VideoDecodeFrameFlags.None
    )
    {
        using var session = Session.Enter();
        ulong total = 0;
        foreach (var au in accessUnits)
        {
            total += au.Size;
        }

        if (total != (ulong)bitstream.Length)
        {
            throw new ArgumentException(
                $"Access units add up to {total} bytes; the bitstream holds {bitstream.Length}.",
                nameof(accessUnits)
            );
        }

        using var call = FrameGate.EnterCall();
        var texture = Handles.ResolveVideoTarget(handle, nameof(handle));
        var mem = Upload.VideoFrame(presentationTimeUs, bitstream, accessUnits, flags);
        Native.bgfx_update_texture_2d(texture, 0, 0, 0, 0, 1, 1, mem, ushort.MaxValue);
    }
}
