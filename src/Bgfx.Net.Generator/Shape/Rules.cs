namespace Bgfx.Net.Generator.Shape;

internal enum FuncMode
{
    Generated,
    NativeOnly,
    NotEmitted,
}

internal enum Guard
{
    Default,
    ApiThread,
    ContextFree,
    Unlocked,
    RenderThread,
}

internal abstract record ReturnRule
{
    public virtual IEnumerable<string> References => [];

    public sealed record Utf8 : ReturnRule;

    public sealed record Copy : ReturnRule;

    public sealed record Register : ReturnRule;

    public sealed record Wrap : ReturnRule;

    public sealed record Through(string Function) : ReturnRule;

    public sealed record Cache(string Token, string? CountArg = null) : ReturnRule
    {
        public override IEnumerable<string> References => CountArg is null ? [] : [CountArg];
    }

    public sealed record This : ReturnRule;

    public sealed record Refusable : ReturnRule;
}

internal abstract record Rule(string Name)
{
    public virtual IEnumerable<string> Consumes => [];

    public virtual IEnumerable<string> References => Consumes;

    public virtual bool OnArgs => true;

    public virtual bool OnFields => false;
}

internal abstract record ShapeRule(string Name) : Rule(Name);

internal abstract record ModifierRule(string Name) : Rule(Name);

internal abstract record FieldShapeRule(string Name) : ShapeRule(Name)
{
    public override bool OnArgs => false;

    public override bool OnFields => true;
}

internal sealed record MemoryRule(string Name, bool Texture) : ShapeRule(Name);

internal sealed record StringRule(string Name, string? LengthArg, int? MaxBytes = null)
    : ShapeRule(Name)
{
    public override IEnumerable<string> Consumes => LengthArg is null ? [] : [LengthArg];
}

internal sealed record MatrixRule(string Name, string? CountArg) : ShapeRule(Name)
{
    public override IEnumerable<string> Consumes => CountArg is null ? [] : [CountArg];
}

internal sealed record InSpanRule(string Name, string CountArg) : ShapeRule(Name)
{
    public override IEnumerable<string> Consumes => [CountArg];
}

internal sealed record OutSpanRule(string Name, string CapacityArg) : ShapeRule(Name)
{
    public override IEnumerable<string> Consumes => [CapacityArg];
}

internal sealed record OptionalOutRule(string Name) : ShapeRule(Name);

internal sealed record UniformValueRule(string Name, string CountArg, string HandleArg, string Freq)
    : ShapeRule(Name)
{
    public override IEnumerable<string> Consumes => [CountArg];

    public override IEnumerable<string> References => [CountArg, HandleArg];
}

internal sealed record CacheRule(string Name, string Token, string? CountArg) : ShapeRule(Name)
{
    public override IEnumerable<string> Consumes => CountArg is null ? [] : [CountArg];
}

internal sealed record NativeHandleRule(string Name) : FieldShapeRule(Name);

internal sealed record HiddenRule(string Name) : FieldShapeRule(Name);

internal sealed record OmitRule(string Name) : FieldShapeRule(Name);

internal sealed record FlagsRule(string Name, string Enum) : ModifierRule(Name)
{
    public override bool OnFields => true;
}

internal sealed record SplitFlagsRule(string Name, string First, string Second)
    : ModifierRule(Name);

internal sealed record EnumRule(string Name, string Enum) : ModifierRule(Name);

internal sealed record IndexRule(string Name, string Limit) : ModifierRule(Name);

internal sealed record UnitRangeRule(string Name) : ModifierRule(Name);

internal sealed record DefaultRule(string Name, string Value) : ModifierRule(Name);

internal sealed record OptionalHandleRule(string Name) : ModifierRule(Name)
{
    public override bool OnFields => true;
}

internal sealed record UnboundFormatRule(string Name, string HandleArg) : ModifierRule(Name)
{
    public override IEnumerable<string> References => [HandleArg];
}

internal sealed record AnyValueRule(string Name) : ModifierRule(Name);

internal sealed record IndependentBlendRule(string Name, string StateArg) : ModifierRule(Name)
{
    public override IEnumerable<string> References => [StateArg];
}

internal sealed record UpdateTargetRule(string Name) : ModifierRule(Name);

internal sealed record DestroyRule(string Name, string? BgfxOwned = null) : ModifierRule(Name);

internal sealed record NullableRule(string Name, string? Unset = null) : ModifierRule(Name)
{
    public override bool OnArgs => false;

    public override bool OnFields => true;
}

internal sealed record ZeroDefaultRule(string Name, string? Value = null) : ModifierRule(Name)
{
    public override bool OnArgs => false;

    public override bool OnFields => true;
}

internal sealed record TwinFixedRule(string Name, string Value) : ModifierRule(Name);

internal sealed record SplitArgRule(
    string Name,
    string Suffix,
    string Remarks,
    IReadOnlyList<string>? Requires = null
) : ModifierRule(Name);

internal sealed record DocRule(string Name, string Text) : ModifierRule(Name);

internal static class RuleLookup
{
    public static T? Find<T>(this IEnumerable<Rule> rules, string name)
        where T : Rule => rules.OfType<T>().FirstOrDefault(r => r.Name == name);

    public static bool Has<T>(this IEnumerable<Rule> rules, string name)
        where T : Rule => rules.Find<T>(name) is not null;
}

internal sealed record FuncEntry(
    string CName,
    string Fingerprint,
    FuncMode Mode,
    IReadOnlyList<Rule>? Args = null,
    Guard Guard = Guard.Default,
    ReturnRule? Return = null,
    bool EncoderTwin = false,
    bool TryTwin = false,
    string? Name = null,
    IReadOnlyList<string>? Requires = null
)
{
    public IReadOnlyList<Rule> Args { get; } = Args ?? [];
}

internal enum StructMode
{
    Mutable,
    ReadOnly,
    Internal,
}

internal sealed record StructEntry(
    string CName,
    string Fingerprint,
    StructMode Mode,
    IReadOnlyList<Rule> Fields
);

internal sealed record Lifetime(
    string Handle,
    string Limit,
    bool RefCounted,
    string Registrar = "Register"
);

internal sealed record FlagRename(string Type, string Item, string Name);
