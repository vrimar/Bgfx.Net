namespace Bgfx.Net.Generator.Shape;

internal static class OverloadLint
{
    public static void Check(IEnumerable<ApiMethod> methods)
    {
        foreach (var group in methods.GroupBy(m => (m.Owner, m.Name, m.Static)))
        {
            var list = group.ToList();
            for (var i = 0; i < list.Count; i++)
            {
                for (var j = 0; j < list.Count; j++)
                {
                    if (i != j)
                    {
                        CheckPair(list[i], list[j]);
                    }
                }
            }
        }
    }

    private static string Shape(ApiParam p) => p.Modifier == "in " ? p.Type : p.Shape;

    private static void CheckPair(ApiMethod source, ApiMethod other)
    {
        var call = source.Params.Where(p => p.Default is null).Select(Shape).ToList();
        if (call.Count > other.Params.Count)
        {
            return;
        }

        for (var k = 0; k < call.Count; k++)
        {
            if (Shape(other.Params[k]) != call[k])
            {
                return;
            }
        }

        if (other.Params.Skip(call.Count).Any(p => p.Default is null))
        {
            return;
        }

        var sourceExact = source.Params.Count == call.Count;
        var otherExact = other.Params.Count == call.Count;
        if (sourceExact && otherExact)
        {
            throw new GeneratorException($"Duplicate overload {source.Signature}.");
        }

        if (!sourceExact && !otherExact)
        {
            throw new GeneratorException(
                $"Ambiguous call shape {source.Owner}.{source.Name}({string.Join(", ", call)}) binds {source.Signature} and {other.Signature}."
            );
        }
    }
}
