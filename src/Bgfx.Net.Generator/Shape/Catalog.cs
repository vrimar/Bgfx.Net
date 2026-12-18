using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using Bgfx.Net.Generator.Idl;

namespace Bgfx.Net.Generator.Shape;

internal sealed record FlagMember(
    string Name,
    ulong Value,
    IReadOnlyList<string> Comments,
    bool IsShift,
    bool IsLayout,
    string Define
);

internal sealed record FlagEnum(string Name, int Bits, List<FlagMember> Members)
{
    public List<FlagField> Fields { get; } = [];

    public ulong Reserved { get; set; }

    public string BitsName => Name[..^"Flags".Length] + "Bits";

    public bool Checked => Fields.Count > 0 || Reserved != 0;

    public string Underlying =>
        Bits switch
        {
            8 => "byte",
            16 => "ushort",
            32 => "uint",
            _ => "ulong",
        };
}

internal sealed record FlagField(string Name, int Shift, int Width, ulong Valid);

internal sealed record FlagHelper(
    string Enum,
    string Name,
    int Bits,
    int Shift,
    ulong Mask,
    IReadOnlyList<string> Comments
);

internal abstract record DefaultExpr
{
    public sealed record EnumMember(string Value) : DefaultExpr;

    public sealed record Flags(IReadOnlyList<(string Enum, string Member)> Members) : DefaultExpr;

    public sealed record Literal(string Value) : DefaultExpr;
}

internal enum StructLayout
{
    Same,
    Dual,
    Internal,
}

internal sealed record StructInfo(
    IdlType Type,
    StructEntry Entry,
    string PublicName,
    string NativeName,
    StructLayout Layout
)
{
    public bool Pinned => Layout == StructLayout.Same;

    public string ToNative(string value) => Pinned ? value : $"{value}.ToNative()";

    public string FromNative(string native) =>
        Pinned ? native : $"{PublicName}.FromNative({native})";
}

internal sealed class TypeRef
{
    public required string Spelling { get; init; }
    public required string Name { get; init; }
    public IdlType? Idl { get; init; }
    public StructInfo? Struct { get; init; }
    public int Pointers { get; init; }
    public bool Ref { get; init; }
    public bool Const { get; init; }
    public string? PublicName { get; init; }
    public string? NativeName { get; init; }

    public string Public =>
        PublicName ?? throw new GeneratorException($"No public mapping for IDL type '{Spelling}'.");

    public string NativeValue =>
        NativeName ?? throw new GeneratorException($"No native mapping for C type '{Spelling}'.");

    public string Native => NativeValue + new string('*', Pointers);

    public bool IsValue => Pointers == 0 && !Ref;

    public bool IsHandle => IsValue && Idl?.Kind == IdlTypeKind.Handle;

    public bool IsEnum => IsValue && Idl?.Kind == IdlTypeKind.Enum;

    public StructInfo AsStruct =>
        Struct ?? throw new GeneratorException($"IDL type '{Spelling}' is not a struct.");

    public string FromNative(string native) =>
        Struct?.FromNative(native) ?? (PublicName == "bool" ? $"{native} != 0" : native);
}

internal sealed partial class Catalog
{
    private static readonly string[] Combined =
    [
        "State",
        "Stencil",
        "Buffer",
        "Texture",
        "Sampler",
        "Reset",
        "SwapChain",
    ];

    private static readonly Dictionary<string, string> Primitives = new()
    {
        ["bool"] = "bool",
        ["char"] = "byte",
        ["float"] = "float",
        ["double"] = "double",
        ["int8_t"] = "sbyte",
        ["int16_t"] = "short",
        ["int32_t"] = "int",
        ["int64_t"] = "long",
        ["uint8_t"] = "byte",
        ["uint16_t"] = "ushort",
        ["uint32_t"] = "uint",
        ["uint64_t"] = "ulong",
        ["uintptr_t"] = "nuint",
        ["size_t"] = "nuint",
        ["void"] = "void",
        ["ViewId"] = "ushort",
        ["bgfx_view_id_t"] = "ushort",
    };

    private readonly Dictionary<string, IdlType> _byCName = [];
    private readonly Dictionary<string, (string Enum, string Member)> _defines = [];
    private readonly Dictionary<string, (string Type, string Member)> _docRefs = [];
    private readonly Dictionary<string, string> _flagPrefixes = [];
    private readonly Dictionary<string, FlagEnum> _flagEnums = [];
    private readonly Dictionary<IdlType, List<FieldShape>> _shapes = [];

    public Catalog(IdlModel model)
    {
        Model = model;
        foreach (var t in model.Types)
        {
            if (t.CName is not null)
            {
                _byCName[t.CName] = t;
            }
        }

        BuildFlags();
        BuildStructs();
    }

    public IdlModel Model { get; }

    public List<FlagEnum> FlagEnums { get; } = [];

    public List<FlagHelper> FlagHelpers { get; } = [];

    public IEnumerable<(string First, string Second)> SplitFlags =>
        Overrides
            .Functions.SelectMany(e => e.Args.OfType<SplitFlagsRule>())
            .Select(r => (r.First, r.Second))
            .Distinct();

    public Dictionary<string, StructInfo> Structs { get; } = [];

    public IEnumerable<IdlType> Enums => Model.Types.Where(t => t.Kind == IdlTypeKind.Enum);

    public IEnumerable<IdlType> Handles => Model.Types.Where(t => t.Kind == IdlTypeKind.Handle);

    public TypeRef Resolve(string spelling, string? scope = null)
    {
        var bare = Names.Squash(spelling);
        var isConst = bare.StartsWith("const", StringComparison.Ordinal);
        bare = bare.Replace("const", "", StringComparison.Ordinal);
        var pointers = bare.Count(c => c == '*');
        var isRef = bare.EndsWith('&');
        var name = bare.TrimEnd('*', '&');

        if (Primitives.TryGetValue(name, out var prim))
        {
            return new TypeRef
            {
                Spelling = spelling,
                Name = name,
                Pointers = pointers,
                Ref = isRef,
                Const = isConst,
                PublicName = prim,
                NativeName = prim == "bool" ? "byte" : prim,
            };
        }

        if (name is "bgfx_release_fn_t" or "bgfx_encoder_t")
        {
            return new TypeRef
            {
                Spelling = spelling,
                Name = name,
                Pointers = 1,
                NativeName = "void",
            };
        }

        var t = _byCName.GetValueOrDefault(name) ?? Model.FindType(name, scope);
        var s =
            t is { Kind: IdlTypeKind.Struct } && Structs.TryGetValue(StructKey(t), out var info)
                ? info
                : null;
        var (publicName, nativeName) = t switch
        {
            { Kind: IdlTypeKind.Enum } => (t.EnumName, $"global::{Names.Namespace}.{t.EnumName}"),
            { Kind: IdlTypeKind.Handle } => (t.Name, t.Name),
            _ when s is not null => (s.PublicName, s.NativeName),
            _ => ((string?)null, (string?)null),
        };

        return new TypeRef
        {
            Spelling = spelling,
            Name = name,
            Idl = t,
            Struct = s,
            Pointers = pointers,
            Ref = isRef,
            Const = isConst,
            PublicName = publicName,
            NativeName = nativeName,
        };
    }

    public IReadOnlyList<Lifetime> Lifetimes => Overrides.Lifetimes;

    public Lifetime Lifetime(string handle) =>
        Overrides.Lifetimes.SingleOrDefault(l => l.Handle == handle)
        ?? throw new GeneratorException($"Handle {handle} has no lifetime mapping.");

    public FlagEnum Flag(string name) =>
        _flagEnums.TryGetValue(name, out var fe)
            ? fe
            : throw new GeneratorException($"No flag enum {name}.");

    public List<FieldShape> Shapes(StructInfo s)
    {
        if (!_shapes.TryGetValue(s.Type, out var shapes))
        {
            shapes = StructShapes.Of(this, s);
            _shapes[s.Type] = shapes;
        }

        return shapes;
    }

    public bool KeepsHandles(StructInfo s) =>
        s.Entry.Mode != StructMode.ReadOnly && Shapes(s).Any(f => f.Kind == FieldShapeKind.Handle);

    public static bool StrictEnum(string type, IEnumerable<Rule> rules, string name) =>
        type == "TextureFormat" && !rules.Has<AnyValueRule>(name);

    public DefaultExpr Value(string expr, string type) =>
        expr.Contains("::", StringComparison.Ordinal) ? new DefaultExpr.EnumMember(EnumMember(expr))
        : expr.StartsWith("BGFX_", StringComparison.Ordinal)
            ? new DefaultExpr.Flags([.. FlagDefines(expr)])
        : new DefaultExpr.Literal(Literal(expr, type));

    public string EnumMember(string expr)
    {
        var parts = expr.Split("::");
        return parts.Length == 2
            ? $"{parts[0]}.{parts[1]}"
            : throw new GeneratorException($"Not an enum value: {expr}");
    }

    public IEnumerable<(string Enum, string Member)> FlagDefines(string expr) =>
        expr.Split('|', StringSplitOptions.TrimEntries)
            .Select(d =>
                _defines.TryGetValue(d, out var m)
                    ? m
                    : throw new GeneratorException($"Unknown flag define '{d}'.")
            );

    public string? DocRef(string define) =>
        _docRefs.TryGetValue(define, out var r) ? r.Type + "." + r.Member : null;

    public string? DocWildcard(string pattern)
    {
        var cut = pattern.IndexOfAny(['*', '[', '<']);
        if (cut < 0 && !pattern.EndsWith('_'))
        {
            return null;
        }

        var prefix = cut < 0 ? pattern : pattern[..cut];
        if (_flagPrefixes.TryGetValue(prefix, out var exact))
        {
            return exact;
        }

        var enums = _docRefs
            .Where(d =>
                d.Key.StartsWith(prefix, StringComparison.Ordinal)
                && FlagEnums.Any(f => f.Name == d.Value.Type)
            )
            .Select(d => d.Value.Type)
            .Distinct()
            .ToList();
        return enums.Count == 1 ? enums[0] : null;
    }

    public string? DocHelper(string macro) =>
        FlagHelpers.FirstOrDefault(h => Names.Macro(h.Name) == macro) is { } h
            ? "Bgfx." + h.Name
            : null;

    public static string Literal(string value, string type)
    {
        if (Names.LimitMacros.TryGetValue(value, out var max))
        {
            return max;
        }

        if (value is "true" or "false")
        {
            return value;
        }

        if (FloatLiteral().IsMatch(value))
        {
            return value;
        }

        if (value.StartsWith("0x", StringComparison.Ordinal))
        {
            return value;
        }

        if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
        {
            return type == "float" ? value + "f" : value;
        }

        throw new GeneratorException($"Unsupported default '{value}' for {type}.");
    }

    private static string StructKey(IdlType t) =>
        t.Namespace is null ? t.Name : t.Namespace + "::" + t.Name;

    private void BuildFlags()
    {
        var lookups = new Dictionary<string, Dictionary<string, ulong>>();
        var renamed = new HashSet<FlagRename>();
        var fields =
            new List<(FlagEnum Enum, string Name, int Shift, ulong Mask, List<ulong> Values)>();

        foreach (var t in Model.Types.Where(t => t.Kind == IdlTypeKind.Flag))
        {
            var (prefix, sub) = SplitFlagName(t.Name);
            var combined = prefix is not null;
            var enumName = (combined ? prefix : t.Name) + "Flags";
            sub = combined ? sub : "";

            if (!_flagEnums.TryGetValue(enumName, out var fe))
            {
                fe = new FlagEnum(enumName, t.Bits, []);
                _flagEnums[enumName] = fe;
                lookups[enumName] = [];
                FlagEnums.Add(fe);
            }

            var lookup = lookups[enumName];
            foreach (var item in t.FlagItems)
            {
                var member = sub + Names.FlagMember(item.Name);
                var value = item.Value
                    ?? item.Combines.Aggregate(0UL, (acc, c) =>
                        acc
                        | (
                            lookup.TryGetValue(sub + Names.FlagMember(c), out var v)
                                ? v
                                : throw new GeneratorException(
                                    $"{c} is not defined for {t.Name}.{item.Name}."
                                )
                        )
                    );
                lookup[member] = value;
                var rename = Overrides.FlagRenames.SingleOrDefault(r =>
                    r.Type == t.Name && r.Item == item.Name
                );
                if (rename is not null)
                {
                    renamed.Add(rename);
                }

                var name = rename?.Name ?? member;
                if (name == "None" && value != 0)
                {
                    throw new GeneratorException(
                        $"{enumName}.None is 0x{value:x}, not zero; give {t.Name}.{item.Name} a name in Overrides.FlagRenames."
                    );
                }

                fe.Members.Add(
                    new FlagMember(
                        name,
                        value,
                        item.Comments,
                        IsShift: false,
                        IsLayout: false,
                        Names.Define(t.Name, item.Name)
                    )
                );
                _defines[Names.Define(t.Name, item.Name)] = (enumName, name);
                _docRefs[Names.Define(t.Name, item.Name)] = (enumName, name);
            }

            var definePrefix = Names.Macro(t.Name) + "_";
            _flagPrefixes[definePrefix] = enumName;
            if (t.Shift is { } shift && combined)
            {
                fe.Members.Add(
                    new FlagMember(
                        sub + "Shift",
                        (ulong)shift,
                        t.Desc is { } desc ? [$"{desc} bit shift."] : t.Comments,
                        IsShift: true,
                        IsLayout: true,
                        definePrefix + "SHIFT"
                    )
                );
                _docRefs[definePrefix + "SHIFT"] = (fe.BitsName, sub + "Shift");
            }

            if (t.Mask is { } mask)
            {
                var member = sub + "Mask";
                if (!lookup.ContainsKey(member))
                {
                    var layout = t.FlagItems.Count == 0;
                    fe.Members.Add(
                        new FlagMember(
                            member,
                            mask,
                            t.Desc is { } desc ? [$"{desc} bit mask."] : t.Comments,
                            IsShift: false,
                            IsLayout: layout,
                            definePrefix + "MASK"
                        )
                    );
                    lookup[member] = mask;
                    _docRefs[definePrefix + "MASK"] = (layout ? fe.BitsName : enumName, member);
                    if (!layout)
                    {
                        _defines[definePrefix + "MASK"] = (enumName, member);
                    }
                }
            }

            if (combined && sub == "Reserved" && t.Mask is { } reserved)
            {
                fe.Reserved = reserved;
            }

            if (t.Helper)
            {
                FlagHelpers.Add(
                    new FlagHelper(enumName, t.Name, t.Bits, t.Shift ?? 0, t.Mask ?? 0, t.Comments)
                );
            }
            else if (combined && t.Shift is { } at && t.Mask is { } within && t.FlagItems.Count > 0)
            {
                fields.Add(
                    (
                        fe,
                        sub,
                        at,
                        within,
                        [.. t.FlagItems.Select(i => lookup[sub + Names.FlagMember(i.Name)])]
                    )
                );
            }
        }

        foreach (var f in fields)
        {
            AddFlagFields(f.Enum, f.Name, f.Shift, f.Mask, f.Values);
        }

        foreach (var stale in Overrides.FlagRenames.Except(renamed))
        {
            throw new GeneratorException(
                $"Stale entry: flag rename {stale.Type}.{stale.Item} names no IDL flag."
            );
        }
    }

    private static void AddFlagFields(
        FlagEnum fe,
        string name,
        int shift,
        ulong mask,
        List<ulong> values
    )
    {
        var foreign = fe.Members.Any(m =>
            !m.IsShift
            && m.Value != 0
            && m.Value != mask
            && (m.Value & ~mask) == 0
            && !values.Contains(m.Value)
        );
        if (foreign || values.Any(v => (v & ~mask) != 0))
        {
            return;
        }

        var largest = values.Max() >> shift;
        if (largest == 0)
        {
            return;
        }

        var fieldWidth = BitOperations.PopCount(mask);
        var valueWidth = 64 - BitOperations.LeadingZeroCount(largest);
        var width = fieldWidth % valueWidth == 0 ? valueWidth : fieldWidth;
        if (width > 6)
        {
            throw new GeneratorException(
                $"Flag field {fe.Name}.{name} is {width} bits wide; its values no longer fit a 64-bit set."
            );
        }

        var valid = values.Aggregate(1UL, (acc, v) => acc | (1UL << (int)(v >> shift)));
        if (valid == ulong.MaxValue >> (64 - (1 << width)))
        {
            return;
        }

        for (var at = 0; at < fieldWidth; at += width)
        {
            fe.Fields.Add(new FlagField(name, shift + at, width, valid));
        }
    }

    private static (string? Prefix, string Sub) SplitFlagName(string name)
    {
        var two = TwoWords().Match(name);
        if (two.Success && Combined.Contains(two.Groups[1].Value))
        {
            return (two.Groups[1].Value, two.Groups[2].Value);
        }

        var one = OneWord().Match(name);
        return one.Success && Combined.Contains(one.Groups[1].Value)
            ? (one.Groups[1].Value, one.Groups[2].Value)
            : (null, name);
    }

    private void BuildStructs()
    {
        var entries = Overrides.Structs.ToDictionary(s => s.CName);
        foreach (
            var t in Model.Types.Where(t => t.Kind == IdlTypeKind.Struct && t.Fields.Count > 0)
        )
        {
            var publicName = t.Namespace is null ? t.Name : t.Namespace + t.Name;
            Structs[StructKey(t)] = new StructInfo(
                t,
                entries[t.CName!],
                publicName,
                $"global::{Names.Namespace}.{publicName}",
                StructLayout.Same
            );
        }

        bool changed;
        do
        {
            changed = false;
            foreach (var (key, s) in Structs.ToList())
            {
                var layout =
                    s.Entry.Mode == StructMode.Internal ? StructLayout.Internal
                    : s.Entry.Fields.Any(r => r is OmitRule or NullableRule or ZeroDefaultRule)
                        ? StructLayout.Dual
                    : s
                        .Type.Fields.Select(f => Resolve(f.FullType, s.Type.Name))
                        .Any(f => f.IsHandle || (f.IsValue && f.Struct is { Pinned: false }))
                        ? StructLayout.Dual
                    : StructLayout.Same;
                if (layout != s.Layout)
                {
                    var native =
                        layout == StructLayout.Same
                            ? $"global::{Names.Namespace}.{s.PublicName}"
                            : "Native." + s.PublicName;
                    Structs[key] = s with { Layout = layout, NativeName = native };
                    changed = true;
                }
            }
        } while (changed);
    }

    [GeneratedRegex("^([A-Z][a-z]+[A-Z][a-z]+)(.*)$")]
    private static partial Regex TwoWords();

    [GeneratedRegex("^([A-Z][a-z]+)(.*)$")]
    private static partial Regex OneWord();

    [GeneratedRegex(@"^-?\d+\.\d+f$")]
    private static partial Regex FloatLiteral();
}
