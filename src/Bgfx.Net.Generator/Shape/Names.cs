using System.Text.RegularExpressions;

namespace Bgfx.Net.Generator.Shape;

internal static partial class Names
{
    public const string Namespace = "BgfxNet";

    public static readonly IReadOnlyDictionary<string, string> LimitMacros = new Dictionary<
        string,
        string
    >
    {
        ["UINT8_MAX"] = "byte.MaxValue",
        ["UINT16_MAX"] = "ushort.MaxValue",
        ["UINT32_MAX"] = "uint.MaxValue",
        ["UINT64_MAX"] = "ulong.MaxValue",
        ["INT32_MAX"] = "int.MaxValue",
        ["INT64_MAX"] = "long.MaxValue",
        ["UINTPTR_MAX"] = "nuint.MaxValue",
    };

    private static readonly HashSet<string> Keywords =
    [
        "abstract",
        "as",
        "base",
        "bool",
        "break",
        "byte",
        "case",
        "catch",
        "char",
        "checked",
        "class",
        "const",
        "continue",
        "decimal",
        "default",
        "delegate",
        "do",
        "double",
        "else",
        "enum",
        "event",
        "explicit",
        "extern",
        "false",
        "finally",
        "fixed",
        "float",
        "for",
        "foreach",
        "goto",
        "if",
        "implicit",
        "in",
        "int",
        "interface",
        "internal",
        "is",
        "lock",
        "long",
        "namespace",
        "new",
        "null",
        "object",
        "operator",
        "out",
        "override",
        "params",
        "private",
        "protected",
        "public",
        "readonly",
        "ref",
        "return",
        "sbyte",
        "sealed",
        "short",
        "sizeof",
        "stackalloc",
        "static",
        "string",
        "struct",
        "switch",
        "this",
        "throw",
        "true",
        "try",
        "typeof",
        "uint",
        "ulong",
        "unchecked",
        "unsafe",
        "ushort",
        "using",
        "virtual",
        "void",
        "volatile",
        "while",
    ];

    public static string Pascal(string name)
    {
        name = name.TrimStart('_');
        return name.Length == 0 ? name : char.ToUpperInvariant(name[0]) + name[1..];
    }

    public static string Camel(string name)
    {
        name = name.TrimStart('_');
        return name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name[1..];
    }

    public static string Param(string name)
    {
        var camel = Camel(name);
        return Keywords.Contains(camel) ? "@" + camel : camel;
    }

    public static string Local(string name) => "__" + Camel(name);

    public static string FlagMember(string name) => name.Replace("_", "", StringComparison.Ordinal);

    public static string CamelToUnderscore(string name) =>
        string.Join("_", UpperRun().Matches(name).Select(m => m.Value.ToLowerInvariant()));

    public static string ToUnderscore(string name)
    {
        var parts = UnderscoreRun().Matches(name).Select(m => m.Value.TrimStart('_'));
        return string.Join("_", parts);
    }

    public static string Macro(string pascal) =>
        "BGFX_" + CamelToUnderscore(pascal).ToUpperInvariant();

    public static string Define(string flagType, string item) =>
        Macro(flagType) + "_" + ToUnderscore(item).ToUpperInvariant();

    public static string Squash(string ctype) => ctype.Replace(" ", "", StringComparison.Ordinal);

    public static string MacroPascal(string name) =>
        string.Concat(
            name.Split('_', StringSplitOptions.RemoveEmptyEntries)
                .Select(p => char.ToUpperInvariant(p[0]) + p[1..].ToLowerInvariant())
        );

    public static string HandleStem(string handle) =>
        handle.EndsWith("Handle", StringComparison.Ordinal) ? handle[..^6] : handle;

    [GeneratedRegex("[A-Z0-9]+[a-z]*")]
    private static partial Regex UpperRun();

    [GeneratedRegex("[_A-Z][a-z0-9]*")]
    private static partial Regex UnderscoreRun();
}
