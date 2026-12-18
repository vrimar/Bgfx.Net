using Bgfx.Net.Generator.Shape;

namespace Bgfx.Net.Generator.Emit;

internal static class LayoutEmitter
{
    private static readonly (string Name, uint Value, string C)[] ReadStatus =
    [
        ("ReadPending", 0, "BGFX_NET_READ_PENDING"),
        ("ReadDone", 1, "BGFX_NET_READ_DONE"),
        ("ReadFailed", 2, "BGFX_NET_READ_FAILED"),
    ];

    private static readonly string[] Refusals =
    [
        "Unspecified",
        "HandleLimit",
        "ShaderInvalid",
        "ShaderVersion",
        "ComputeUnsupported",
        "ProgramMismatch",
        "TextureDataInvalid",
        "TextureUnsupported",
        "TextureMemoryShort",
        "VideoUnsupported",
        "FrameBufferInvalid",
        "NameInvalid",
        "InitHeadlessSize",
        "InitRendererFailed",
        "HandleNotLive",
        "ReadNotReadable",
        "ReadOutOfRange",
        "ReadCapacity",
        "OutOfRange",
        "TextureImmutable",
        "Incompatible",
        "UniformTypeMismatch",
    ];

    private static readonly string[] CallbackFields =
    [
        "fatal",
        "trace",
        "profiler_begin",
        "profiler_end",
        "cache_read_size",
        "cache_read",
        "cache_write",
        "screen_shot",
        "capture_begin",
        "capture_end",
        "capture_frame",
        "parallel_for",
    ];

    public static (string CSharp, string C) Emit(Catalog c)
    {
        var w = Header.Begin("System.Runtime.InteropServices");
        var h = Header.BeginC();
        h.Line("#define BGFX_NET_LAYOUT_VALUES \\");

        w.Open("internal static unsafe partial class Layout");
        w.Open("internal static int Expected(Span<uint> v)");
        w.Line("var i = 0;");

        foreach (var hd in c.Handles)
        {
            w.Line($"v[i++] = (uint)sizeof(Native.{hd.Name});");
            h.Line($"\t(uint32_t)sizeof({hd.CName}), \\");
        }

        foreach (var s in c.Structs.Values)
        {
            w.Line($"v[i++] = (uint){s.NativeName}.LayoutSize;");
            h.Line($"\t(uint32_t)sizeof({s.Type.CName}), \\");
            foreach (var f in s.Type.Fields)
            {
                w.Line($"v[i++] = (uint){s.NativeName}.LayoutOffset_{f.Name};");
                h.Line($"\t(uint32_t)offsetof({s.Type.CName}, {f.Name}), \\");
            }
        }

        foreach (var (name, _, native) in ReadStatus)
        {
            w.Line($"v[i++] = Native.{name};");
            h.Line($"\t(uint32_t){native}, \\");
        }

        foreach (var name in Refusals)
        {
            w.Line($"v[i++] = (uint)BgfxRefusal.{name};");
            h.Line(
                $"\t(uint32_t)BGFX_NET_REFUSAL_{Names.CamelToUnderscore(name).ToUpperInvariant()}, \\"
            );
        }

        w.Line("Native.Callbacks callbacks = default;");
        w.Line("v[i++] = (uint)sizeof(Native.Callbacks);");
        h.Line("\t(uint32_t)sizeof(bgfx_net_callbacks_t), \\");
        foreach (var field in CallbackFields)
        {
            w.Line($"v[i++] = (uint)((byte*)&callbacks.{Member(field)} - (byte*)&callbacks);");
            h.Line($"\t(uint32_t)offsetof(bgfx_net_callbacks_t, {field}), \\");
        }

        foreach (var e in c.Enums)
        {
            foreach (var item in e.EnumItems.Select(i => i.Name).Append("Count"))
            {
                w.Line($"v[i++] = (uint){e.EnumName}.{item};");
                h.Line($"\t(uint32_t)bgfx::{e.EnumName}::{item}, \\");
            }
        }

        h.Line();
        foreach (var m in c.FlagEnums.SelectMany(fe => fe.Members))
        {
            h.Line($"static_assert({m.Define} == UINT64_C(0x{m.Value:x}), \"{m.Define}\");");
        }

        h.Line();
        w.Line("return i;");
        w.Close();
        w.Close();
        w.Line();

        w.Open("internal static unsafe partial class Native");
        foreach (var (name, value, _) in ReadStatus)
        {
            w.Line($"internal const uint {name} = {value};");
        }

        w.Line();
        w.Line("[StructLayout(LayoutKind.Sequential)]");
        w.Open("internal struct Callbacks");
        foreach (var field in CallbackFields)
        {
            w.Line($"public void* {Member(field)};");
        }

        w.Close();
        w.Close();
        w.Line();

        foreach (var s in c.Structs.Values)
        {
            var shapes = c.Shapes(s);
            var isSame = s.Layout == StructLayout.Same;
            var owner = isSame
                ? $"public partial struct {s.PublicName}"
                : $"internal static unsafe partial class Native";
            w.Open(owner);
            if (!isSame)
            {
                w.Open($"internal partial struct {s.PublicName}");
            }

            w.Line($"internal static unsafe int LayoutSize => sizeof({s.PublicName});");
            foreach (var f in shapes)
            {
                var member = isSame ? f.Storage : f.Name;
                w.Line(
                    $"internal static unsafe int LayoutOffset_{f.Field.Name} {{ get {{ {s.PublicName} s = default; return (int)((byte*)&s.{member} - (byte*)&s); }} }}"
                );
            }

            if (!isSame)
            {
                w.Close();
            }

            w.Close();
            w.Line();
        }

        return (w.ToString(), h.ToString());
    }

    private static string Member(string field) =>
        string.Concat(field.Split('_').Select(Names.Pascal));
}
