using System.Globalization;
using System.Text.Json;

namespace Bgfx.Net.Generator.Idl;

internal static class IdlLoader
{
    private static readonly HashSet<string> RootKeys = ["funcs", "types", "version"];

    private static readonly HashSet<string> TypeKeys =
    [
        "_order",
        "args",
        "base",
        "bits",
        "cname",
        "comment",
        "comments",
        "const",
        "ctor",
        "desc",
        "enum",
        "flag",
        "handle",
        "helper",
        "label",
        "mask",
        "name",
        "namespace",
        "parent_class",
        "range",
        "ret",
        "section",
        "shift",
        "shortname",
        "struct",
        "tagged",
        "underscore",
    ];

    private static readonly HashSet<string> FuncKeys =
    [
        "_order",
        "args",
        "cfunc",
        "class",
        "cname",
        "comments",
        "conly",
        "const",
        "cppinline",
        "cpponly",
        "name",
        "ret",
        "section",
        "this",
        "vararg",
    ];

    private static readonly HashSet<string> ArgKeys =
    [
        "array",
        "carray",
        "comment",
        "ctype",
        "default",
        "fulltype",
        "inout",
        "name",
        "out",
    ];
    private static readonly HashSet<string> RetKeys = ["comment", "ctype", "fulltype"];
    private static readonly HashSet<string> FieldKeys =
    [
        "array",
        "carray",
        "comment",
        "ctype",
        "default",
        "fulltype",
        "name",
    ];
    private static readonly HashSet<string> EnumItemKeys = ["comment", "name"];
    private static readonly HashSet<string> FlagItemKeys = ["comment", "name", "value"];

    public static IdlModel Load(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        CheckKeys(root, RootKeys, "$");

        var types = root.GetProperty("types")
            .EnumerateArray()
            .Select((t, i) => LoadType(t, $"$.types[{i}]"))
            .ToList();
        var funcs = root.GetProperty("funcs")
            .EnumerateArray()
            .Select((f, i) => LoadFunc(f, $"$.funcs[{i}]"))
            .ToList();
        return new IdlModel(types, funcs);
    }

    private static IdlType LoadType(JsonElement t, string where)
    {
        CheckKeys(t, TypeKeys, where);
        var name = Str(t, "name")!;
        where = $"{where} ({name})";

        var kind =
            Has(t, "handle") ? IdlTypeKind.Handle
            : Has(t, "enum") ? IdlTypeKind.Enum
            : Has(t, "flag") ? IdlTypeKind.Flag
            : Has(t, "struct") ? IdlTypeKind.Struct
            : IdlTypeKind.Other;

        return new IdlType
        {
            Name = name,
            Kind = kind,
            CName = Str(t, "cname"),
            Namespace = Str(t, "namespace"),
            Comments =
                Lines(t, "comments") is { Count: > 0 } c ? c
                : Lines(t, "desc") is { Count: > 0 } d ? d
                : Lines(t, "comment"),
            Desc = Str(t, "desc"),
            EnumItems = Items(t, "enum")
                .Select((e, i) => LoadEnumItem(e, $"{where}.enum[{i}]"))
                .ToList(),
            FlagItems = Items(t, "flag")
                .Select((f, i) => LoadFlagItem(f, $"{where}.flag[{i}]"))
                .ToList(),
            Fields = Items(t, "struct")
                .Select((f, i) => LoadField(f, $"{where}.struct[{i}]"))
                .ToList(),
            Tagged = Items(t, "tagged").Select(x => x.GetString()!).ToList(),
            Bits = Int(t, "bits") ?? 0,
            Shift = Int(t, "shift"),
            Mask = Has(t, "mask") ? U64(t.GetProperty("mask")) : null,
            Helper = Bool(t, "helper"),
        };
    }

    private static IdlEnumItem LoadEnumItem(JsonElement e, string where)
    {
        CheckKeys(e, EnumItemKeys, where);
        return new IdlEnumItem(Str(e, "name")!, Lines(e, "comment"));
    }

    private static IdlFlagItem LoadFlagItem(JsonElement f, string where)
    {
        var name = Str(f, "name")!;
        var combines = new List<string>();
        foreach (var p in f.EnumerateObject())
        {
            if (FlagItemKeys.Contains(p.Name))
            {
                continue;
            }

            if (p.Value.ValueKind != JsonValueKind.True)
            {
                throw new GeneratorException($"Unknown IDL key '{p.Name}' at {where}.");
            }

            combines.Add(p.Name);
        }

        combines.Sort(StringComparer.Ordinal);
        return new IdlFlagItem(
            name,
            combines.Count == 0 && Has(f, "value") ? U64(f.GetProperty("value")) : null,
            combines,
            Lines(f, "comment")
        );
    }

    private static IdlField LoadField(JsonElement f, string where)
    {
        CheckKeys(f, FieldKeys, where);
        return new IdlField(
            Str(f, "name")!,
            Str(f, "fulltype")!,
            Str(f, "ctype")!,
            Str(f, "array"),
            Str(f, "carray"),
            Default(f),
            Lines(f, "comment")
        );
    }

    private static IdlFunc LoadFunc(JsonElement f, string where)
    {
        CheckKeys(f, FuncKeys, where);
        var name = Str(f, "name")!;
        where = $"{where} ({name})";

        var ret = f.GetProperty("ret");
        CheckKeys(ret, RetKeys, where + ".ret");

        return new IdlFunc
        {
            Name = name,
            CName = Str(f, "cname")!,
            Args = Items(f, "args").Select((a, i) => LoadArg(a, $"{where}.args[{i}]")).ToList(),
            Ret = new IdlRet(Str(ret, "fulltype")!, Str(ret, "ctype")!, Lines(ret, "comment")),
            Class = Str(f, "class"),
            This = Str(f, "this"),
            Comments = Lines(f, "comments"),
            CppOnly = Bool(f, "cpponly"),
            Const = Bool(f, "const"),
        };
    }

    private static IdlArg LoadArg(JsonElement a, string where)
    {
        CheckKeys(a, ArgKeys, where);
        return new IdlArg(
            Str(a, "name")!,
            Str(a, "fulltype")!,
            Str(a, "ctype")!,
            Str(a, "array"),
            Str(a, "carray"),
            Default(a),
            Bool(a, "out"),
            Lines(a, "comment")
        );
    }

    private static void CheckKeys(JsonElement e, IReadOnlySet<string> known, string where)
    {
        if (e.ValueKind != JsonValueKind.Object)
        {
            throw new GeneratorException($"Expected an object at {where}.");
        }

        foreach (var p in e.EnumerateObject())
        {
            if (!known.Contains(p.Name))
            {
                throw new GeneratorException($"Unknown IDL key '{p.Name}' at {where}.");
            }
        }
    }

    private static bool Has(JsonElement e, string key) => e.TryGetProperty(key, out _);

    private static string? Str(JsonElement e, string key) =>
        e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;

    private static int? Int(JsonElement e, string key) =>
        e.TryGetProperty(key, out var v) ? v.GetInt32() : null;

    private static bool Bool(JsonElement e, string key) =>
        e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.True;

    private static ulong U64(JsonElement v) =>
        v.TryGetUInt64(out var u) ? u : unchecked((ulong)v.GetInt64());

    private static string? Default(JsonElement e)
    {
        if (!e.TryGetProperty("default", out var v))
        {
            return null;
        }

        return v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Number => v.GetRawText(),
            _ => throw new GeneratorException($"Unsupported default value kind {v.ValueKind}."),
        };
    }

    private static List<JsonElement> Items(JsonElement e, string key)
    {
        if (!e.TryGetProperty(key, out var v))
        {
            return [];
        }

        return v.ValueKind switch
        {
            JsonValueKind.Array => [.. v.EnumerateArray()],
            JsonValueKind.Object when !v.EnumerateObject().Any() => [],
            _ => throw new GeneratorException($"Expected a list for '{key}'."),
        };
    }

    private static List<string> Lines(JsonElement e, string key)
    {
        if (!e.TryGetProperty(key, out var v))
        {
            return [];
        }

        return v.ValueKind switch
        {
            JsonValueKind.String => [v.GetString()!],
            JsonValueKind.Array =>
            [
                .. v.EnumerateArray()
                    .Select(x =>
                        x.ValueKind == JsonValueKind.String ? x.GetString()! : x.GetRawText()
                    ),
            ],
            _ => [string.Create(CultureInfo.InvariantCulture, $"{v}")],
        };
    }
}
