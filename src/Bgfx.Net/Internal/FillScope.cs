namespace BgfxNet;

internal static class FillScope
{
    [ThreadStatic]
    private static int t_depth;

    internal static void CheckOutside(string action)
    {
        if (t_depth != 0)
        {
            throw new InvalidOperationException($"bgfx can't {action} inside a fill callback.");
        }
    }

    internal static void Run<TState>(FillAction<TState> fill, Span<byte> destination, TState state)
        where TState : allows ref struct
    {
        ArgumentNullException.ThrowIfNull(fill);
        t_depth++;
        try
        {
            fill(destination, state);
        }
        finally
        {
            t_depth--;
        }
    }
}
