using System.Diagnostics.CodeAnalysis;

namespace BgfxNet;

/// <summary>Matrices bgfx cached this frame, from <c>SetTransform</c> or <c>AllocTransform</c>.</summary>
public readonly struct TransformCache
{
    private readonly ulong _stamp;

    internal TransformCache(uint index, ushort count)
    {
        Index = index;
        Count = count;
        _stamp = Transients.Current;
    }

    internal uint Index { get; }

    /// <summary>Number of matrices cached.</summary>
    public ushort Count { get; }

    internal void Check(ushort num)
    {
        if (num > Count)
        {
            throw new ArgumentOutOfRangeException(
                nameof(num),
                num,
                $"The cache holds {Count} matrices."
            );
        }

        if (Count != 0 && !Transients.IsCurrent(_stamp))
        {
            CacheStamp.ThrowStale();
        }
    }
}

/// <summary>A scissor rectangle bgfx cached this frame; <c>default</c> means none.</summary>
public readonly struct ScissorCache
{
    private readonly ushort _indexPlusOne;
    private readonly ulong _stamp;

    internal ScissorCache(ushort index)
    {
        _indexPlusOne = (ushort)(index + 1);
        _stamp = Transients.Current;
    }

    internal ushort Index => (ushort)(_indexPlusOne - 1);

    internal void Check() => CacheStamp.Check(_indexPlusOne, _stamp);
}

/// <summary>A depth control state bgfx cached this frame; <c>default</c> means none.</summary>
public readonly struct DepthControlCache
{
    private readonly ushort _indexPlusOne;
    private readonly ulong _stamp;

    internal DepthControlCache(ushort index)
    {
        _indexPlusOne = (ushort)(index + 1);
        _stamp = Transients.Current;
    }

    internal ushort Index => (ushort)(_indexPlusOne - 1);

    internal void Check() => CacheStamp.Check(_indexPlusOne, _stamp);
}

internal static class CacheStamp
{
    internal static void Check(ushort indexPlusOne, ulong stamp)
    {
        if (indexPlusOne != 0 && !Transients.IsCurrent(stamp))
        {
            ThrowStale();
        }
    }

    [DoesNotReturn]
    internal static void ThrowStale() =>
        throw new InvalidOperationException("The cache belongs to a frame that has ended.");
}
