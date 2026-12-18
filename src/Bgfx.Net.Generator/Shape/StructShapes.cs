using System.Diagnostics;
using System.Globalization;
using Bgfx.Net.Generator.Idl;

namespace Bgfx.Net.Generator.Shape;

internal enum FieldShapeKind
{
    Scalar,
    Bool,
    Flags,
    Handle,
    NativeHandle,
    Hidden,
    Omit,
    Nested,
    EnumArray,
    Array,
    Utf8,
}

internal sealed record FieldShape(
    IdlField Field,
    FieldShapeKind Kind,
    string Name,
    string Storage,
    string PublicType,
    string NativeType,
    int Length = 0,
    string? IndexEnum = null,
    string? ElementType = null,
    bool Optional = false,
    StructInfo? Nested = null,
    bool Nullable = false,
    bool ZeroDefault = false,
    string? Unset = null,
    FlagEnum? Flags = null,
    TypeRef? Type = null,
    bool StrictEnum = false
);

internal static class StructShapes
{
    public static List<FieldShape> Of(Catalog c, StructInfo s)
    {
        var shapes = new List<FieldShape>();
        foreach (var f in s.Type.Fields)
        {
            shapes.Add(Unsettable(c, s, Shape(c, s, f)));
        }

        return shapes;
    }

    public static bool HasDefaults(Catalog c, StructInfo s) =>
        s.Entry.Fields.Any(r => r is NullableRule or ZeroDefaultRule)
        || c.Shapes(s).Any(f => f.Nested is { } n && HasDefaults(c, n));

    public static bool HasStandaloneDefaults(Catalog c, StructInfo s) =>
        s.Entry.Fields.OfType<NullableRule>().All(r => r.Unset is not null)
        && c.Shapes(s).All(f => f.Nested is not { } n || !HasDefaults(c, n));

    private static FieldShape Unsettable(Catalog c, StructInfo s, FieldShape f)
    {
        var rules = s.Entry.Fields;
        if (rules.Find<NullableRule>(f.Field.Name) is { } nullable)
        {
            if (
                f.Kind is not (FieldShapeKind.Scalar or FieldShapeKind.Bool or FieldShapeKind.Flags)
            )
            {
                throw new GeneratorException(
                    $"NullableRule on {s.Type.CName}.{f.Field.Name}, which is not a scalar field."
                );
            }

            return f with
            {
                PublicType = f.PublicType + "?",
                Nullable = true,
                Unset = nullable.Unset is { } unset ? Value(c, f, unset) : null,
            };
        }

        if (rules.Find<ZeroDefaultRule>(f.Field.Name) is { } zero)
        {
            if (f.Kind != FieldShapeKind.Scalar)
            {
                throw new GeneratorException(
                    $"ZeroDefaultRule on {s.Type.CName}.{f.Field.Name}, which is not a scalar field."
                );
            }

            return f with
            {
                ZeroDefault = true,
                Unset = zero.Value is { } value ? Value(c, f, value) : null,
            };
        }

        return f;
    }

    private static string Value(Catalog c, FieldShape f, string value) =>
        c.Value(value, f.NativeType) switch
        {
            DefaultExpr.EnumMember e => $"global::{Names.Namespace}.{e.Value}",
            DefaultExpr.Flags fl =>
                $"({f.NativeType})({string.Join(" | ", fl.Members.Select(d => d.Enum + "." + d.Member))})",
            DefaultExpr.Literal l => l.Value,
            _ => throw new UnreachableException(),
        };

    private static FieldShape Shape(Catalog c, StructInfo s, IdlField f)
    {
        var name = Names.Pascal(f.Name);
        var rules = s.Entry.Fields;
        var flagEnum = rules.Find<FlagsRule>(f.Name) is { } flagsRule
            ? c.Flag(flagsRule.Enum)
            : null;
        var flags = flagEnum?.Name;
        var type = c.Resolve(f.FullType, s.Type.Name);

        FieldShape Make(
            FieldShapeKind kind,
            string publicType,
            string nativeType,
            int length = 0,
            string? indexEnum = null,
            string? element = null,
            StructInfo? nested = null
        )
        {
            var storage =
                kind == FieldShapeKind.Hidden ? name
                : s.Entry.Mode == StructMode.ReadOnly || kind == FieldShapeKind.Utf8
                    ? "_" + Names.Camel(f.Name)
                : name;
            return new FieldShape(
                f,
                kind,
                name,
                storage,
                publicType,
                nativeType,
                length,
                indexEnum,
                element,
                rules.Has<OptionalHandleRule>(f.Name),
                nested,
                Flags: flagEnum,
                Type: type,
                StrictEnum: type.IsEnum && Catalog.StrictEnum(type.Public, rules, f.Name)
            );
        }

        switch (rules.Find<ShapeRule>(f.Name))
        {
            case NativeHandleRule:
                return Make(FieldShapeKind.NativeHandle, "nint", "nint");
            case HiddenRule:
                return Make(FieldShapeKind.Hidden, "nint", "nint");
            case OmitRule:
                return Make(FieldShapeKind.Omit, "", c.Resolve(f.CType).Native);
        }

        if (f.Array is { } array)
        {
            var (length, indexEnum) = ParseArray(c, array);
            if (type.Name == "char")
            {
                return Make(
                    FieldShapeKind.Utf8,
                    "ReadOnlySpan<byte>",
                    $"global::{Names.Namespace}.Bytes{length}",
                    length,
                    element: "byte"
                );
            }

            var arrayType = s.PublicName + name + "Array";
            return Make(
                indexEnum is null ? FieldShapeKind.Array : FieldShapeKind.EnumArray,
                arrayType,
                $"global::{Names.Namespace}.{arrayType}",
                length,
                indexEnum,
                flags ?? type.Public
            );
        }

        if (type.IsHandle)
        {
            return Make(FieldShapeKind.Handle, type.Public, type.Public);
        }

        if (type.IsValue && type.Struct is { } nested)
        {
            return Make(
                FieldShapeKind.Nested,
                nested.PublicName,
                nested.NativeName,
                nested: nested
            );
        }

        if (type.Pointers > 0 && s.Entry.Mode == StructMode.Internal)
        {
            return Make(FieldShapeKind.Omit, "", c.Resolve(f.CType).Native);
        }

        if (type.Pointers > 0)
        {
            throw new UnreachableException();
        }

        var native = c.Resolve(f.CType).Native;
        return flags is not null ? Make(FieldShapeKind.Flags, flags, native)
            : type.Public == "bool" ? Make(FieldShapeKind.Bool, "bool", "byte")
            : Make(FieldShapeKind.Scalar, type.Public, native);
    }

    private static (int Length, string? IndexEnum) ParseArray(Catalog c, string array)
    {
        var inner = array.Trim('[', ']').Trim();
        if (int.TryParse(inner, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
        {
            return (n, null);
        }

        var parts = inner.Split("::");
        if (parts.Length == 2 && parts[1] == "Count")
        {
            return (c.Model.Type(parts[0] + "::Enum").EnumItems.Count, parts[0]);
        }

        throw new GeneratorException($"Unsupported array size {array}.");
    }
}
