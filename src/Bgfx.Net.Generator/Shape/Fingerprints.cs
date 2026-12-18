using System.Globalization;
using System.Text;
using Bgfx.Net.Generator.Idl;

namespace Bgfx.Net.Generator.Shape;

internal static class Fingerprints
{
    public static string Of(string signature)
    {
        var hash = 0x811c9dc5u;
        foreach (var b in Encoding.UTF8.GetBytes(signature))
        {
            hash = unchecked((hash ^ b) * 0x01000193u);
        }

        return hash.ToString("x8", CultureInfo.InvariantCulture);
    }

    public static string Signature(IdlFunc f) =>
        Names.Squash(f.Ret.CType)
        + "("
        + string.Join(",", f.Args.Select(a => Element(a.CType, a.CArray ?? a.Array)))
        + ")";

    public static string Signature(IdlType t) =>
        "{" + string.Join(",", t.Fields.Select(f => Element(f.CType, f.CArray ?? f.Array))) + "}";

    public static string Of(IdlFunc f) => Of(Signature(f));

    public static string Of(IdlType t) => Of(Signature(t));

    private static string Element(string ctype, string? array) => Names.Squash(ctype + array);
}
