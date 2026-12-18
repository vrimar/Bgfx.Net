using Bgfx.Net.Generator.Idl;

namespace Bgfx.Net.Generator.Shape;

internal sealed class OverrideRows
{
    private const string EncoderPrefix = "encoder_";

    private readonly Dictionary<string, FuncEntry> _rows = Overrides.Functions.ToDictionary(e =>
        e.CName
    );

    private readonly List<IdlFunc> _ordered;

    public OverrideRows(IdlModel model)
    {
        _ordered = [.. model.Funcs.Where(f => !f.CppOnly)];
        Funcs = _ordered.ToDictionary(f => f.CName);
    }

    public IReadOnlyDictionary<string, IdlFunc> Funcs { get; }

    public IEnumerable<IdlFunc> Emitted => _ordered.Where(f => Mode(f) != FuncMode.NotEmitted);

    public IEnumerable<IdlFunc> Generated => _ordered.Where(f => Mode(f) == FuncMode.Generated);

    public FuncEntry? For(IdlFunc f) => _rows.GetValueOrDefault(StaticTwin(f)?.CName ?? f.CName);

    public FuncMode Mode(IdlFunc f) => For(f)?.Mode ?? FuncMode.Generated;

    public IdlFunc? EncoderTwin(IdlFunc f) =>
        f.Class is null
        && Funcs.TryGetValue(EncoderPrefix + f.CName, out var twin)
        && twin.Class == "Encoder"
            ? twin
            : null;

    public IdlFunc? StaticTwin(IdlFunc f) =>
        f.Class == "Encoder"
        && f.CName.StartsWith(EncoderPrefix, StringComparison.Ordinal)
        && Funcs.TryGetValue(f.CName[EncoderPrefix.Length..], out var twin)
        && twin.Class is null
            ? twin
            : null;
}
