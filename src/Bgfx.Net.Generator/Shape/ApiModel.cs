namespace Bgfx.Net.Generator.Shape;

internal sealed record ApiParam(
    string Modifier,
    string Type,
    string Name,
    string? Default,
    IReadOnlyList<string> Comments
)
{
    public string Shape => Modifier + Type;

    public string DocName => Name.TrimStart('@');
}

internal enum OwnerKind
{
    Bgfx,
    Encoder,
    Struct,
}

internal sealed record GenericParam(string Name, string Constraint);

internal sealed record ApiException(string Type, string Xml);

internal sealed class ApiMethod
{
    public required string Owner { get; init; }
    public required OwnerKind Kind { get; init; }
    public required string Name { get; init; }
    public IReadOnlyList<string> Comments { get; init; } = [];
    public string? SummaryXml { get; init; }
    public bool Static => Kind == OwnerKind.Bgfx;
    public bool ReadOnly { get; init; }
    public bool UnscopedRef { get; set; }
    public string Return { get; set; } = "void";
    public List<ApiParam> Params { get; } = [];
    public GenericParam? Generic { get; set; }
    public List<string> Body { get; } = [];
    public string? Expression { get; init; }
    public IReadOnlyList<string> ReturnComments { get; init; } = [];

    public string? Remarks { get; init; }

    public bool Refusable { get; init; }

    public List<ApiException> Exceptions { get; } = [];

    public string Signature => $"{Owner}.{Name}({string.Join(", ", Params.Select(p => p.Shape))})";
}
