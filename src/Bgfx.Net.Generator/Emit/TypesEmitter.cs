using System.Globalization;
using Bgfx.Net.Generator.Idl;
using Bgfx.Net.Generator.Shape;

namespace Bgfx.Net.Generator.Emit;

internal static class TypesEmitter
{
    private const string Unresolved = "new() { Idx = ushort.MaxValue }";

    public static string Emit(Catalog c)
    {
        var w = Header.Begin(
            "System.Numerics",
            "System.Diagnostics.CodeAnalysis",
            "System.Runtime.CompilerServices",
            "System.Runtime.InteropServices"
        );
        var docs = new Docs(c);

        foreach (var e in c.Enums)
        {
            docs.Summary(w, e.Comments);
            w.Open($"public enum {e.EnumName}");
            foreach (var item in e.EnumItems)
            {
                docs.Summary(
                    w,
                    item.Comments,
                    xml: item.Comments.Count > 0
                        ? null
                        : $"bgfx's <c>{e.EnumName}::{item.Name}</c>."
                );
                w.Line(item.Name + ",");
            }

            w.Line();
            w.Line(
                $"/// <summary>Number of <see cref=\"{e.EnumName}\"/> values; not a value itself.</summary>"
            );
            w.Line("Count,");
            w.Close();
            w.Line();
        }

        foreach (var fe in c.FlagEnums)
        {
            w.Line(
                $"/// <summary>bgfx's <c>{Names.Macro(fe.Name[..^"Flags".Length])}_*</c> flags.</summary>"
            );
            w.Line("[Flags]");
            w.Open($"public enum {fe.Name} : {fe.Underlying}");
            var digits = fe.Bits / 4;
            foreach (var m in fe.Members.Where(m => !m.IsLayout))
            {
                docs.Summary(
                    w,
                    m.Comments,
                    xml: m.Comments.Count > 0 ? null : $"<c>{m.Define}</c>."
                );
                w.Line(
                    $"{m.Name} = 0x{m.Value.ToString("x" + digits, CultureInfo.InvariantCulture)},"
                );
            }

            w.Close();
            w.Line();

            var layout = fe.Members.Where(m => m.IsLayout).ToList();
            if (layout.Count == 0)
            {
                continue;
            }

            w.Line(
                $"/// <summary>Bit positions of the fields packed into <see cref=\"{fe.Name}\"/>, and masks of the fields that have no named values.</summary>"
            );
            w.Open($"public static class {fe.BitsName}");
            foreach (var m in layout)
            {
                w.Gap();
                docs.Summary(w, m.Comments, xml: $"<c>{m.Define}</c>.");
                w.Line(
                    m.IsShift
                        ? $"public const int {m.Name} = {m.Value.ToString(CultureInfo.InvariantCulture)};"
                        : $"public const {fe.Name} {m.Name} = ({fe.Name})0x{m.Value.ToString("x" + digits, CultureInfo.InvariantCulture)};"
                );
            }

            w.Close();
            w.Line();
        }

        EmitFlagFields(w, c);

        var arrays = new HashSet<string>();
        var byteArrays = new SortedSet<int>();
        foreach (var s in c.Structs.Values.Where(s => s.Layout != StructLayout.Internal))
        {
            EmitStruct(w, c, docs, s, arrays, byteArrays);
        }

        foreach (var n in byteArrays)
        {
            w.Line($"[InlineArray({n})]");
            w.Open($"internal struct Bytes{n}");
            w.Line("private byte _element0;");
            w.Close();
            w.Line();
        }

        EmitHandles(w, c, docs);
        return w.ToString();
    }

    private static void EmitHandles(CodeWriter w, Catalog c, Docs docs)
    {
        foreach (var h in c.Handles)
        {
            docs.Summary(
                w,
                h.Comments,
                xml: h.Comments.Count > 0
                    ? null
                    : $"Handle to a bgfx {Words(Names.HandleStem(h.Name))}; <c>default</c> is invalid."
            );
            if (h.Tagged.Count > 0)
            {
                EmitTagged(w, h);
                continue;
            }

            var n = h.Name;
            w.Open($"public readonly struct {n} : IBgfxHandle<{n}>");
            w.Line("private readonly ulong _bits;");
            w.Line();
            w.Line($"internal {n}(ulong bits) => _bits = bits;");
            w.Line();
            EmitIndex(w);
            w.Line(
                "/// <summary>Generation and index packed for storage; restore with <see cref=\"TryFromBits\"/>.</summary>"
            );
            w.Line("public ulong Bits => _bits;");
            w.Line();
            w.Line(
                "/// <summary>Restores a handle from <see cref=\"Bits\"/>, succeeding only while that handle is live.</summary>"
            );
            w.Open($"public static bool TryFromBits(ulong bits, out {n} handle)");
            w.Line($"handle = Handles.IsLive(new {n}(bits)) ? new {n}(bits) : default;");
            w.Line("return handle.IsValid;");
            w.Close();
            w.Line();
            EqualityDocs(w, "Equals");
            w.Line($"public bool Equals({n} other) => _bits == other._bits;");
            w.Line();
            EmitObjectEquals(w, n);
            w.Line("/// <inheritdoc/>");
            w.Line("public override int GetHashCode() => _bits.GetHashCode();");
            w.Line();
            EqualityDocs(w, "==");
            w.Line(
                $"public static bool operator ==({n} left, {n} right) => left._bits == right._bits;"
            );
            w.Line();
            EqualityDocs(w, "!=");
            w.Line(
                $"public static bool operator !=({n} left, {n} right) => left._bits != right._bits;"
            );
            w.Line();
            w.Line("/// <inheritdoc/>");
            w.Line(
                $"public override string ToString() => IsValid ? $\"{n}({{Idx}}, generation {{Slots.Generation(_bits)}})\" : \"{n}(invalid)\";"
            );
            w.Line();
            w.Line($"static bool IBgfxHandle<{n}>.IsLive({n} handle) => Bgfx.IsLive(handle);");
            w.Line();
            w.Line($"static void IBgfxHandle<{n}>.Destroy({n} handle) => Bgfx.Destroy(handle);");
            w.Line();
            w.Line(
                $"static bool IBgfxHandle<{n}>.TryDestroy({n} handle) => Bgfx.TryDestroy(handle);"
            );
            w.Close();
            w.Line();
        }
    }

    private static void EmitTagged(CodeWriter w, IdlType h)
    {
        var n = h.Name;
        w.Open($"public readonly struct {n} : IEquatable<{n}>");
        w.Line("private readonly ulong _bits;");
        w.Line($"private readonly {n}Type _type;");
        w.Line();
        w.Open($"private {n}(ulong bits, {n}Type type)");
        w.Line("_bits = bits;");
        w.Line("_type = type;");
        w.Close();
        w.Line();
        w.Line("/// <summary>Which kind of buffer handle this is.</summary>");
        w.Line($"public {n}Type Type => _type;");
        w.Line();
        EmitIndex(w);
        w.Line("internal ulong Bits => _bits;");
        w.Line();
        foreach (var t in h.Tagged)
        {
            w.Line($"/// <summary>Wraps a <see cref=\"{t}\"/>.</summary>");
            w.Line("/// <param name=\"handle\">The handle to wrap.</param>");
            w.Line(
                $"public static implicit operator {n}({t} handle) => new(handle.Bits, {n}Type.{Names.HandleStem(t)});"
            );
            w.Line();
        }

        EqualityDocs(w, "Equals");
        w.Line($"public bool Equals({n} other) => _bits == other._bits && _type == other._type;");
        w.Line();
        EmitObjectEquals(w, n);
        w.Line("/// <inheritdoc/>");
        w.Line("public override int GetHashCode() => HashCode.Combine(_bits, _type);");
        w.Line();
        EqualityDocs(w, "==");
        w.Line($"public static bool operator ==({n} left, {n} right) => left.Equals(right);");
        w.Line();
        EqualityDocs(w, "!=");
        w.Line($"public static bool operator !=({n} left, {n} right) => !left.Equals(right);");
        w.Close();
        w.Line();

        w.Line($"/// <summary>The handle kinds a <see cref=\"{n}\"/> can hold.</summary>");
        w.Open($"public enum {n}Type : ushort");
        foreach (var t in h.Tagged)
        {
            w.Line($"/// <summary>A <see cref=\"{t}\"/>.</summary>");
            w.Line(Names.HandleStem(t) + ",");
        }

        w.Close();
        w.Line();
    }

    private static void EmitStruct(
        CodeWriter w,
        Catalog c,
        Docs docs,
        StructInfo s,
        HashSet<string> arrays,
        SortedSet<int> byteArrays
    )
    {
        var shapes = c.Shapes(s);
        var readOnly = s.Entry.Mode == StructMode.ReadOnly;

        foreach (
            var f in shapes.Where(f => f.Kind is FieldShapeKind.Array or FieldShapeKind.EnumArray)
        )
        {
            if (arrays.Add(f.PublicType))
            {
                EmitArray(w, f);
            }
        }

        docs.Summary(w, s.Type.Comments);
        w.Line("[StructLayout(LayoutKind.Sequential)]");
        w.Open($"public partial struct {s.PublicName}");
        foreach (var f in shapes)
        {
            if (f.Kind == FieldShapeKind.Omit)
            {
                continue;
            }

            w.Gap();
            switch (f.Kind)
            {
                case FieldShapeKind.Hidden:
                    w.Line($"internal nint {f.Storage};");
                    continue;
                case FieldShapeKind.Utf8:
                    byteArrays.Add(f.Length);
                    w.Line($"private Bytes{f.Length} {f.Storage};");
                    w.Line();
                    docs.Summary(w, f.Field.Comments);
                    w.Line("[UnscopedRef]");
                    w.Open($"public readonly ReadOnlySpan<byte> {f.Name}");
                    w.Open("get");
                    w.Line($"ReadOnlySpan<byte> bytes = {f.Storage};");
                    w.Line("var end = bytes.IndexOf((byte)0);");
                    w.Line("return end < 0 ? bytes : bytes[..end];");
                    w.Close();
                    w.Close();
                    continue;
                case FieldShapeKind.Array
                or FieldShapeKind.EnumArray
                or FieldShapeKind.Nested when readOnly:
                    w.Line($"private {f.PublicType} {f.Storage};");
                    w.Line();
                    docs.Summary(w, f.Field.Comments);
                    w.Line("[UnscopedRef]");
                    w.Line(
                        $"public readonly ref readonly {f.PublicType} {f.Name} => ref {f.Storage};"
                    );
                    continue;
            }

            var type = f.PublicType;
            if (readOnly)
            {
                w.Line($"private {type} {f.Storage};");
                w.Line();
                docs.Summary(w, f.Field.Comments);
                w.Line($"public readonly {type} {f.Name} => {f.Storage};");
            }
            else
            {
                docs.Summary(
                    w,
                    f.Field.Comments,
                    xml: f.Nullable ? "Null leaves bgfx's default."
                        : f.ZeroDefault ? "Zero leaves bgfx's default."
                        : f.Kind == FieldShapeKind.NativeHandle
                            ? "bgfx uses the value as given: a wrong pointer or handle is undefined behaviour in native code."
                        : null
                );
                w.Line($"public {type} {f.Storage};");
            }
        }

        if (s.Layout == StructLayout.Dual)
        {
            w.Line();
            EmitConversions(w, c, s, shapes, readOnly);
        }

        w.Close();
        w.Line();
    }

    private static void EmitArray(CodeWriter w, FieldShape f)
    {
        if (f.Kind == FieldShapeKind.Array)
        {
            w.Line(
                $"/// <summary>Fixed array of {f.Length} <see cref=\"{f.ElementType}\"/>.</summary>"
            );
            w.Line($"[InlineArray({f.Length})]");
            w.Open($"public struct {f.PublicType}");
            w.Line($"private {f.ElementType} _element0;");
            w.Close();
            w.Line();
            return;
        }

        w.Line(
            $"/// <summary>One <see cref=\"{f.ElementType}\"/> per <see cref=\"{f.IndexEnum}\"/>.</summary>"
        );
        w.Open($"public struct {f.PublicType}");
        w.Line($"[InlineArray({f.Length})]");
        w.Open("private struct Storage");
        w.Line($"private {f.ElementType} _element0;");
        w.Close();
        w.Line();
        w.Line("private Storage _storage;");
        w.Line();
        w.Line($"/// <summary>Number of elements, <see cref=\"{f.IndexEnum}.Count\"/>.</summary>");
        w.Line($"public readonly int Length => {f.Length};");
        w.Line();
        w.Line($"/// <summary>The element for <paramref name=\"index\"/>.</summary>");
        w.Line("/// <param name=\"index\">Which element.</param>");
        w.Line(
            $"public readonly {f.ElementType} this[{f.IndexEnum} index] => _storage[(int)index];"
        );
        w.Close();
        w.Line();
    }

    private static string CheckedFlags(FieldShape f, string value) =>
        f.Flags!.Checked
            ? $"(lenient ? {value} : global::{Names.Namespace}.FlagFields.Check({value}, nameof({f.Name})))"
            : value;

    private static void EmitFlagFields(CodeWriter w, Catalog c)
    {
        var checkedEnums = c.FlagEnums.Where(fe => fe.Checked).ToList();
        if (checkedEnums.Count == 0)
        {
            return;
        }

        w.Open("internal static class FlagFields");
        foreach (var fe in checkedEnums)
        {
            w.Gap();
            w.Open($"internal static {fe.Name} Check({fe.Name} flags, string name)");
            w.Line("var bits = (ulong)flags;");
            if (fe.Reserved != 0)
            {
                w.Line(
                    $"Limits.CheckReservedBits(bits, 0x{fe.Reserved.ToString("x", CultureInfo.InvariantCulture)}, name);"
                );
            }

            foreach (var f in fe.Fields)
            {
                CheckFlagField(w, "bits", f.Shift, f);
            }

            w.Line("return flags;");
            w.Close();
        }

        EmitIndependentBlend(w, checkedEnums);
        foreach (var split in c.SplitFlags)
        {
            EmitCheckSplit(w, c.Flag(split.First), c.Flag(split.Second));
        }

        w.Close();
        w.Line();
    }

    private static void EmitCheckSplit(CodeWriter w, FlagEnum first, FlagEnum second)
    {
        w.Line();
        w.Open(
            $"internal static ulong CheckSplit({first.Name} first, {second.Name} second, string firstName, string secondName)"
        );
        w.Line("var both = (ulong)first | (ulong)second;");
        if (first.Checked)
        {
            w.Line("Check(first, firstName);");
        }

        if (second.Checked)
        {
            w.Line("Check(second, secondName);");
        }

        if (first.Checked)
        {
            w.Line($"Check(({first.Name})both, secondName);");
        }

        if (second.Checked)
        {
            w.Line($"Check(({second.Name})both, firstName);");
        }

        w.Line("return both;");
        w.Close();
    }

    private static void EmitIndependentBlend(CodeWriter w, List<FlagEnum> checkedEnums)
    {
        var fields = checkedEnums.FirstOrDefault(fe => fe.Name == "StateFlags")?.Fields;
        var factor = fields?.FirstOrDefault(f => f.Name == "Blend");
        var equation = fields?.FirstOrDefault(f => f.Name == "BlendEquation");
        if (factor is null || equation is null)
        {
            throw new GeneratorException(
                "StateFlags has no checked Blend and BlendEquation fields to check an independent blend's rgba with."
            );
        }

        var target = 2 * factor.Width + equation.Width;
        w.Line();
        w.Open(
            "internal static void CheckIndependentBlend(StateFlags state, uint rgba, string name)"
        );
        w.Open("if ((state & StateFlags.BlendIndependent) == 0)");
        w.Line("return;");
        w.Close();
        w.Line();
        for (var at = 0; at < 32; at += target)
        {
            CheckFlagField(w, "rgba", at, factor);
            CheckFlagField(w, "rgba", at + factor.Width, factor);
            CheckFlagField(w, "rgba", at + 2 * factor.Width, equation);
        }

        w.Close();
    }

    private static void CheckFlagField(CodeWriter w, string bits, int shift, FlagField f)
    {
        var mask = (1UL << f.Width) - 1;
        w.Line(
            $"Limits.CheckFlagField({bits}, {shift}, 0x{mask.ToString("x", CultureInfo.InvariantCulture)}, 0x{f.Valid.ToString("x", CultureInfo.InvariantCulture)}, \"{f.Name}\", name);"
        );
    }

    private static void EmitIndex(CodeWriter w)
    {
        w.Line("/// <summary>bgfx's index for this handle; <c>0xffff</c> when invalid.</summary>");
        w.Line("public ushort Idx => (ushort)Slots.Index(_bits);");
        w.Line();
        w.Line(
            "/// <summary>Whether this is a handle at all; says nothing about whether it is still live.</summary>"
        );
        w.Line("public bool IsValid => Slots.Index(_bits) >= 0;");
        w.Line();
    }

    private static void EmitObjectEquals(CodeWriter w, string n)
    {
        w.Line("/// <inheritdoc/>");
        w.Line($"public override bool Equals(object? obj) => obj is {n} other && Equals(other);");
        w.Line();
    }

    private static void EqualityDocs(CodeWriter w, string member) =>
        w.Line(
            member switch
            {
                "Equals" =>
                    "/// <summary>Whether <paramref name=\"other\"/> is the same handle, generation included.</summary>",
                "==" =>
                    "/// <summary>Whether <paramref name=\"left\"/> and <paramref name=\"right\"/> are the same handle, generation included.</summary>",
                _ =>
                    "/// <summary>Whether <paramref name=\"left\"/> and <paramref name=\"right\"/> are different handles.</summary>",
            }
        );

    private static string Words(string pascal) => Names.CamelToUnderscore(pascal).Replace('_', ' ');

    private static void EmitConversions(
        CodeWriter w,
        Catalog c,
        StructInfo s,
        List<FieldShape> shapes,
        bool readOnly
    )
    {
        if (!readOnly)
        {
            var native = s.NativeName;
            var defaults = StructShapes.HasDefaults(c, s);
            if (defaults && StructShapes.HasStandaloneDefaults(c, s))
            {
                var unset = string.Join(
                    ", ",
                    shapes.Where(f => f.Unset is not null).Select(f => $"{f.Name} = {f.Unset}")
                );
                w.Line(
                    $"internal readonly {native} ToNative(bool lenient = false) => ToNative(new {native} {{ {unset} }}, lenient);"
                );
                w.Line();
            }

            w.Open(
                defaults
                    ? $"internal readonly {native} ToNative(in {native} defaults, bool lenient = false) => new()"
                    : $"internal readonly {native} ToNative(bool lenient = false) => new()"
            );
            foreach (var f in shapes.Where(f => f.Kind != FieldShapeKind.Omit))
            {
                var value = f.Kind switch
                {
                    FieldShapeKind.Bool when f.Nullable =>
                        $"{f.Storage}.HasValue ? (byte)({f.Storage}.Value ? 1 : 0) : defaults.{f.Name}",
                    FieldShapeKind.Bool => $"(byte)({f.Storage} ? 1 : 0)",
                    FieldShapeKind.Flags when f.Nullable =>
                        $"{f.Storage}.HasValue ? ({f.NativeType}){CheckedFlags(f, f.Storage + ".Value")} : defaults.{f.Name}",
                    FieldShapeKind.Flags => $"({f.NativeType}){CheckedFlags(f, f.Storage)}",
                    FieldShapeKind.Scalar when f.Nullable => $"{f.Storage} ?? defaults.{f.Name}",
                    FieldShapeKind.Scalar when f.ZeroDefault =>
                        $"{f.Storage} != 0 ? {f.Storage} : defaults.{f.Name}",
                    FieldShapeKind.Handle when f.Optional =>
                        $"lenient ? {Unresolved} : Handles.ResolveOrInvalid({f.Storage}, nameof({f.Name}))",
                    FieldShapeKind.Handle =>
                        $"lenient ? {Unresolved} : Handles.Resolve({f.Storage}, nameof({f.Name}))",
                    FieldShapeKind.Nested when StructShapes.HasDefaults(c, f.Nested!) =>
                        $"{f.Storage}.ToNative(defaults.{f.Name}, lenient)",
                    FieldShapeKind.Nested when !f.Nested!.Pinned =>
                        $"{f.Storage}.ToNative(lenient)",
                    _ => f.Storage,
                };
                if (f.Kind == FieldShapeKind.Scalar && f.Type is { IsEnum: true } e)
                {
                    var enumType = $"global::{Names.Namespace}.{e.Public}";
                    var count =
                        f.Nullable
                        && (f.Unset is null || f.Unset.EndsWith(".Count", StringComparison.Ordinal))
                            ? $"(uint){enumType}.Count + 1"
                            : $"(uint){enumType}.Count";
                    var check =
                        f.StrictEnum && f.Nullable
                            ? $"global::{Names.Namespace}.Limits.TextureFormatField({value}, nameof({f.Name}))"
                            : $"({enumType})global::{Names.Namespace}.Limits.EnumField((uint)({value}), {count}, nameof({f.Name}))";
                    value = $"lenient ? {value} : {check}";
                }

                w.Line($"{f.Name} = {value},");
            }

            w.Close(";");
            w.Line();
        }

        w.Open($"internal static {s.PublicName} FromNative(in {s.NativeName} n)");
        w.Line($"{s.PublicName} r = default;");
        foreach (var f in shapes.Where(f => f.Kind != FieldShapeKind.Omit))
        {
            var value = f.Kind switch
            {
                FieldShapeKind.Bool => $"n.{f.Name} != 0",
                FieldShapeKind.Flags => $"({f.PublicType})n.{f.Name}",
                FieldShapeKind.Handle => $"Handles.Wrap(n.{f.Name})",
                FieldShapeKind.Nested => f.Nested!.FromNative($"n.{f.Name}"),
                _ => $"n.{f.Name}",
            };
            w.Line($"r.{f.Storage} = {value};");
        }

        w.Line("return r;");
        w.Close();

        if (!c.KeepsHandles(s) || c.Model.Funcs.All(f => f.Class != s.Type.Name))
        {
            return;
        }

        w.Line();
        w.Open(
            $"internal static {s.PublicName} FromNative(in {s.NativeName} n, in {s.PublicName} kept)"
        );
        w.Line("var r = FromNative(n);");
        foreach (var f in shapes.Where(f => f.Kind == FieldShapeKind.Handle))
        {
            w.Line(
                $"r.{f.Storage} = n.{f.Name}.Idx == ushort.MaxValue ? kept.{f.Storage} : r.{f.Storage};"
            );
        }

        w.Line("return r;");
        w.Close();
    }
}
