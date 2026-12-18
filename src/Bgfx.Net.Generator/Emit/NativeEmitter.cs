using Bgfx.Net.Generator.Shape;

namespace Bgfx.Net.Generator.Emit;

internal static class NativeEmitter
{
    public static string Emit(Catalog c, OverrideRows rows)
    {
        var w = Header.Begin("System.Runtime.InteropServices");
        w.Open("internal static unsafe partial class Native");

        foreach (var h in c.Handles)
        {
            w.Line("[StructLayout(LayoutKind.Sequential)]");
            w.Open($"internal struct {h.Name}");
            w.Line("public ushort Idx;");
            if (h.Tagged.Count > 0)
            {
                w.Line("public ushort Type;");
            }

            w.Close();
            w.Line();
        }

        foreach (var s in c.Structs.Values.Where(s => s.Layout != StructLayout.Same))
        {
            w.Line("[StructLayout(LayoutKind.Sequential)]");
            w.Open($"internal partial struct {s.PublicName}");
            foreach (var f in c.Shapes(s))
            {
                w.Line($"public {f.NativeType} {f.Name};");
            }

            w.Close();
            w.Line();
        }

        foreach (var f in rows.Emitted)
        {
            var args = new List<string>();
            if (f.This is not null)
            {
                args.Add($"{c.Resolve(f.This).Native} _this");
            }

            foreach (var a in f.Args)
            {
                var type = c.Resolve(a.CType).Native + (a.Array is not null ? "*" : "");
                args.Add($"{type} {Names.Param(a.Name)}");
            }

            w.Line($"[LibraryImport(\"bgfx\", EntryPoint = \"{f.EntryPoint}\")]");
            w.Line(
                $"internal static partial {c.Resolve(f.Ret.CType).Native} {f.EntryPoint}({string.Join(", ", args)});"
            );
            w.Line();
        }

        w.Close();
        return w.ToString();
    }
}
