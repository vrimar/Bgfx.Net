namespace Bgfx.Net.Generator.Idl;

internal sealed record IdlModel(IReadOnlyList<IdlType> Types, IReadOnlyList<IdlFunc> Funcs)
{
    public IdlType Type(string name) =>
        FindType(name) ?? throw new GeneratorException($"IDL type '{name}' not found.");

    public IdlType? FindType(string name, string? scope = null) =>
        (
            scope is null
                ? null
                : Types.FirstOrDefault(t =>
                    t.Name == name && t.Namespace == scope && t.Kind != IdlTypeKind.Flag
                )
        )
        ?? Types.FirstOrDefault(t =>
            t.Name == name && t.Namespace is null && t.Kind != IdlTypeKind.Flag
        );
}

internal enum IdlTypeKind
{
    Other,
    Enum,
    Flag,
    Struct,
    Handle,
}

internal sealed record IdlType
{
    public required string Name { get; init; }
    public required IdlTypeKind Kind { get; init; }
    public string? CName { get; init; }
    public string? Namespace { get; init; }
    public IReadOnlyList<string> Comments { get; init; } = [];
    public string? Desc { get; init; }
    public IReadOnlyList<IdlEnumItem> EnumItems { get; init; } = [];
    public IReadOnlyList<IdlFlagItem> FlagItems { get; init; } = [];
    public IReadOnlyList<IdlField> Fields { get; init; } = [];
    public IReadOnlyList<string> Tagged { get; init; } = [];
    public int Bits { get; init; }
    public int? Shift { get; init; }
    public ulong? Mask { get; init; }
    public bool Helper { get; init; }

    public string EnumName => Name.EndsWith("::Enum", StringComparison.Ordinal) ? Name[..^6] : Name;
}

internal sealed record IdlEnumItem(string Name, IReadOnlyList<string> Comments);

internal sealed record IdlFlagItem(
    string Name,
    ulong? Value,
    IReadOnlyList<string> Combines,
    IReadOnlyList<string> Comments
);

internal sealed record IdlField(
    string Name,
    string FullType,
    string CType,
    string? Array,
    string? CArray,
    string? Default,
    IReadOnlyList<string> Comments
);

internal sealed record IdlFunc
{
    public required string Name { get; init; }
    public required string CName { get; init; }
    public required IReadOnlyList<IdlArg> Args { get; init; }
    public required IdlRet Ret { get; init; }
    public string? Class { get; init; }
    public string? This { get; init; }
    public IReadOnlyList<string> Comments { get; init; } = [];
    public bool CppOnly { get; init; }
    public bool Const { get; init; }

    public string EntryPoint => "bgfx_" + CName;
}

internal sealed record IdlArg(
    string Name,
    string FullType,
    string CType,
    string? Array,
    string? CArray,
    string? Default,
    bool Out,
    IReadOnlyList<string> Comments
);

internal sealed record IdlRet(string FullType, string CType, IReadOnlyList<string> Comments);
