using Bgfx.Net.Generator.Shape;

namespace Bgfx.Net.Generator.Emit;

internal static class ApiEmitter
{
    public static string Emit(Catalog c, IReadOnlyList<ApiMethod> methods)
    {
        var w = Header.Begin(
            "System.Diagnostics.CodeAnalysis",
            "System.Numerics",
            "System.Runtime.InteropServices"
        );
        var docs = new Docs(c);

        foreach (var group in methods.GroupBy(m => (m.Owner, m.Kind)))
        {
            var decl = group.Key.Kind switch
            {
                OwnerKind.Bgfx => $"public static unsafe partial class {group.Key.Owner}",
                OwnerKind.Encoder => $"public unsafe ref partial struct {group.Key.Owner}",
                _ => $"public unsafe partial struct {group.Key.Owner}",
            };
            w.Open(decl);
            foreach (var m in group)
            {
                w.Gap();
                EmitMethod(w, docs, m);
            }

            w.Close();
            w.Line();
        }

        return w.ToString();
    }

    private static void EmitMethod(CodeWriter w, Docs docs, ApiMethod m)
    {
        var parameters = m.Params.Select(p => p.DocName).ToList();
        docs.Summary(w, m.Comments, parameters, m.SummaryXml);
        foreach (var p in m.Params)
        {
            docs.Param(w, p.DocName, p.Comments, parameters);
        }

        if (m.Return != "void" && !m.UnscopedRef)
        {
            docs.Returns(w, m.ReturnComments, parameters);
        }

        if (m.Remarks is { } remarks)
        {
            docs.Remarks(w, remarks, parameters);
        }

        foreach (var x in m.Exceptions)
        {
            w.Line($"/// <exception cref=\"{x.Type}\">{x.Xml}</exception>");
        }

        if (m.UnscopedRef)
        {
            w.Line("[UnscopedRef]");
        }

        var mods = "public " + (m.Static ? "static " : "") + (m.ReadOnly ? "readonly " : "");
        var generic = m.Generic is { } g ? $"<{g.Name}>" : "";
        var ps = string.Join(
            ", ",
            m.Params.Select(p =>
                $"{p.Modifier}{p.Type} {p.Name}" + (p.Default is null ? "" : " = " + p.Default)
            )
        );
        var where = m.Generic is { } c ? $" where {c.Name} : {c.Constraint}" : "";
        if (m.Expression is { } expression)
        {
            w.Line($"{mods}{m.Return} {m.Name}{generic}({ps}){where} => {expression};");
            return;
        }

        w.Open($"{mods}{m.Return} {m.Name}{generic}({ps}){where}");
        foreach (var line in m.Body)
        {
            w.Line(line);
        }

        w.Close();
    }
}
