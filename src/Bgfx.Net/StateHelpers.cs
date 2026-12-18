namespace BgfxNet;

public static partial class Bgfx
{
    /// <summary>Additive blending.</summary>
    public const StateFlags StateBlendAdd = (StateFlags)(
        (ulong)StateFlags.BlendOne
        | ((ulong)StateFlags.BlendOne << 4)
        | ((ulong)StateFlags.BlendOne << 8)
        | ((ulong)StateFlags.BlendOne << 12)
    );

    /// <summary>Alpha blending.</summary>
    public const StateFlags StateBlendAlpha = (StateFlags)(
        (ulong)StateFlags.BlendSrcAlpha
        | ((ulong)StateFlags.BlendInvSrcAlpha << 4)
        | ((ulong)StateFlags.BlendSrcAlpha << 8)
        | ((ulong)StateFlags.BlendInvSrcAlpha << 12)
    );

    /// <summary>Selects the darker color.</summary>
    public const StateFlags StateBlendDarken =
        StateBlendAdd
        | (StateFlags)(
            (ulong)StateFlags.BlendEquationMin | ((ulong)StateFlags.BlendEquationMin << 3)
        );

    /// <summary>Selects the lighter color.</summary>
    public const StateFlags StateBlendLighten =
        StateBlendAdd
        | (StateFlags)(
            (ulong)StateFlags.BlendEquationMax | ((ulong)StateFlags.BlendEquationMax << 3)
        );

    /// <summary>Multiplies colors.</summary>
    public const StateFlags StateBlendMultiply = (StateFlags)(
        (ulong)StateFlags.BlendDstColor
        | ((ulong)StateFlags.BlendZero << 4)
        | ((ulong)StateFlags.BlendDstColor << 8)
        | ((ulong)StateFlags.BlendZero << 12)
    );

    /// <summary>Premultiplied-alpha blending: ONE, INV_SRC_ALPHA.</summary>
    public const StateFlags StateBlendNormal = (StateFlags)(
        (ulong)StateFlags.BlendOne
        | ((ulong)StateFlags.BlendInvSrcAlpha << 4)
        | ((ulong)StateFlags.BlendOne << 8)
        | ((ulong)StateFlags.BlendInvSrcAlpha << 12)
    );

    /// <summary>Multiplies the inverse of the blend and base colors.</summary>
    public const StateFlags StateBlendScreen = (StateFlags)(
        (ulong)StateFlags.BlendOne
        | ((ulong)StateFlags.BlendInvSrcColor << 4)
        | ((ulong)StateFlags.BlendOne << 8)
        | ((ulong)StateFlags.BlendInvSrcColor << 12)
    );

    /// <summary>Darkens the base color by the blend color.</summary>
    public const StateFlags StateBlendLinearBurn =
        (StateFlags)(
            (ulong)StateFlags.BlendDstColor
            | ((ulong)StateFlags.BlendInvDstColor << 4)
            | ((ulong)StateFlags.BlendDstColor << 8)
            | ((ulong)StateFlags.BlendInvDstColor << 12)
        )
        | (StateFlags)(
            (ulong)StateFlags.BlendEquationSub | ((ulong)StateFlags.BlendEquationSub << 3)
        );

    /// <summary>Blend function with separate color and alpha factors; pass <c>StateFlags.Blend*</c> values.</summary>
    public static StateFlags StateBlendFuncSeparate(
        StateFlags srcRgb,
        StateFlags dstRgb,
        StateFlags srcA,
        StateFlags dstA
    ) =>
        (StateFlags)(
            ((ulong)srcRgb | ((ulong)dstRgb << 4)) | (((ulong)srcA | ((ulong)dstA << 4)) << 8)
        );

    /// <summary>Blend function; pass <c>StateFlags.Blend*</c> values.</summary>
    public static StateFlags StateBlendFunc(StateFlags src, StateFlags dst) =>
        StateBlendFuncSeparate(src, dst, src, dst);

    /// <summary>Blend equation with separate color and alpha equations; pass <c>StateFlags.BlendEquation*</c> values.</summary>
    public static StateFlags StateBlendEquationSeparate(
        StateFlags equationRgb,
        StateFlags equationA
    ) => (StateFlags)((ulong)equationRgb | ((ulong)equationA << 3));

    /// <summary>Blend equation; pass a <c>StateFlags.BlendEquation*</c> value.</summary>
    public static StateFlags StateBlendEquation(StateFlags equation) =>
        StateBlendEquationSeparate(equation, equation);

    /// <summary>
    /// Independent blend for render target <paramref name="target"/> (1 to 3), passed as <c>rgba</c> to
    /// <see cref="SetState"/> with <see cref="StateFlags.BlendIndependent"/>. <paramref name="src"/> and
    /// <paramref name="dst"/> take one <c>StateFlags.Blend*</c> factor each, and <paramref name="equation"/> one
    /// <c>StateFlags.BlendEquation*</c> value; render target 3 has no room for <see cref="StateFlags.BlendEquationMax"/>.
    /// </summary>
    public static uint StateBlendFuncRt(
        int target,
        StateFlags src,
        StateFlags dst,
        StateFlags equation = StateFlags.BlendEquationAdd
    )
    {
        if (target is < 1 or > 3)
        {
            throw new ArgumentOutOfRangeException(
                nameof(target),
                target,
                "Independent blend covers render targets 1 to 3."
            );
        }

        var value =
            BlendField(src, StateBits.BlendShift, 0xf, "Blend", nameof(src))
            | (BlendField(dst, StateBits.BlendShift, 0xf, "Blend", nameof(dst)) << 4)
            | (
                BlendField(
                    equation,
                    StateBits.BlendEquationShift,
                    0x7,
                    "BlendEquation",
                    nameof(equation)
                ) << 8
            );
        var rgba = (ulong)value << (11 * (target - 1));
        if (rgba > uint.MaxValue)
        {
            throw new ArgumentOutOfRangeException(
                nameof(equation),
                equation,
                "Render target 3 has room for blend equations up to BlendEquationMin only."
            );
        }

        return (uint)rgba;
    }

    private static ulong BlendField(
        StateFlags value,
        int shift,
        ulong mask,
        string kind,
        string name
    )
    {
        if (((ulong)value & ~(mask << shift)) != 0)
        {
            throw new ArgumentOutOfRangeException(
                name,
                value,
                $"Must be a single StateFlags.{kind}* value."
            );
        }

        FlagFields.Check(value, name);
        return (ulong)value >> shift;
    }
}
