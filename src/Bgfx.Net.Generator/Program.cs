using Bgfx.Net.Generator;
using Bgfx.Net.Generator.Emit;
using Bgfx.Net.Generator.Idl;
using Bgfx.Net.Generator.Shape;

if (args.Length != 2)
{
    Console.Error.WriteLine("Usage: Bgfx.Net.Generator <bgfx.idl.json> <src/Bgfx.Net>");
    return 1;
}

try
{
    var outputs = Generator.Run(File.ReadAllText(args[0]));
    var written = new HashSet<string>();
    foreach (var (path, text) in outputs)
    {
        var full = Path.GetFullPath(Path.Combine(args[1], path));
        written.Add(full);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        if (!File.Exists(full) || File.ReadAllText(full) != text)
        {
            File.WriteAllText(full, text);
            Console.WriteLine($"[Bgfx.Net.Generator] Wrote {path}");
        }
    }

    foreach (var dir in written.Select(Path.GetDirectoryName).Distinct())
    {
        foreach (
            var stale in Directory.EnumerateFiles(dir!, "*.g.*").Where(f => !written.Contains(f))
        )
        {
            if (File.ReadLines(stale).Skip(1).FirstOrDefault() == Header.Marker)
            {
                File.Delete(stale);
                Console.WriteLine(
                    $"[Bgfx.Net.Generator] Removed {Path.GetRelativePath(args[1], stale)}"
                );
            }
        }
    }

    return 0;
}
catch (GeneratorException e)
{
    Console.Error.WriteLine($"[Bgfx.Net.Generator] {e.Message}");
    return 1;
}

namespace Bgfx.Net.Generator
{
    internal static class Generator
    {
        public static IReadOnlyList<(string Path, string Text)> Run(string idlJson)
        {
            var model = IdlLoader.Load(idlJson);
            var rows = new OverrideRows(model);
            OverridesCheck.Entries(model);
            var catalog = new Catalog(model);
            OverridesCheck.Run(catalog, rows);
            var surface = new Surface(catalog, rows);
            OverloadLint.Check(surface.Methods);
            var (layout, layoutHeader) = LayoutEmitter.Emit(catalog);
            return
            [
                ("Generated/Types.g.cs", TypesEmitter.Emit(catalog)),
                ("Generated/Native.g.cs", NativeEmitter.Emit(catalog, rows)),
                ("Generated/Handles.g.cs", HandlesEmitter.Emit(catalog)),
                ("Generated/Api.g.cs", ApiEmitter.Emit(catalog, surface.Methods)),
                ("Generated/Layout.g.cs", layout),
                ("Native/bgfx_net_layout.g.h", layoutHeader),
            ];
        }
    }
}
