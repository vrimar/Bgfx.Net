using Bgfx.Net.Generator.Shape;

namespace Bgfx.Net.Generator.Emit;

internal static class HandlesEmitter
{
    public static string Emit(Catalog c)
    {
        var w = Header.Begin("System.Runtime.CompilerServices");
        w.Open("internal static partial class Handles");

        foreach (var l in c.Lifetimes)
        {
            w.Line($"internal static HandlePool {Pool(l.Handle)} = HandlePool.Empty;");
        }

        w.Line();
        w.Open("internal static void AllocatePools(in CapsLimits limits)");
        foreach (var l in c.Lifetimes)
        {
            var rc = l.RefCounted ? "true" : "false";
            var pool = Pool(l.Handle);
            w.Line(
                $"{pool} = new HandlePool(limits.{l.Limit}, refCounted: {rc}, nameof({l.Handle}), {pool});"
            );
        }

        w.Close();
        w.Line();
        w.Open("internal static void Retire()");
        foreach (var l in c.Lifetimes)
        {
            w.Line($"{Pool(l.Handle)}.Retire();");
        }

        w.Close();

        foreach (var l in c.Lifetimes)
        {
            var h = l.Handle;
            var pool = Pool(h);
            w.Line();
            w.Line(
                $"internal static Native.{h} Resolve({h} handle, string param) => new() {{ Idx = {pool}.Resolve(handle.Bits, param) }};"
            );
            w.Line();
            w.Line(
                $"internal static Native.{h} ResolveOrInvalid({h} handle, string param) => handle.IsValid ? Resolve(handle, param) : new() {{ Idx = ushort.MaxValue }};"
            );
            w.Line();
            w.Line(
                $"internal static Native.{h} Destroy({h} handle, string param) => new() {{ Idx = {pool}.Destroy(handle.Bits, param) }};"
            );
            w.Line();
            w.Open($"internal static bool TryDestroy({h} handle, out Native.{h} native)");
            w.Line($"var destroyed = {pool}.TryDestroy(handle.Bits, out var idx);");
            w.Line("native = new() { Idx = idx };");
            w.Line("return destroyed;");
            w.Close();
            w.Line();
            w.Open(
                $"internal static {h} Register(Native.{h} handle, [CallerMemberName] string api = \"\")"
            );
            w.Open("if (handle.Idx == ushort.MaxValue)");
            w.Line("Refusals.Throw(api);");
            w.Close();
            w.Line();
            w.Line($"return new({pool}.Register(handle.Idx));");
            w.Close();
            w.Line();
            w.Open($"internal static bool TryRegister(Native.{h} native, out {h} handle)");
            w.Open("if (native.Idx == ushort.MaxValue)");
            w.Line("Refusals.Discard();");
            w.Line("handle = default;");
            w.Line("return false;");
            w.Close();
            w.Line();
            w.Line($"handle = new({pool}.Register(native.Idx));");
            w.Line("return true;");
            w.Close();
            w.Line();
            w.Line($"internal static {h} Wrap(Native.{h} handle) => new({pool}.Find(handle.Idx));");
            w.Line();
            w.Line(
                $"internal static bool IsLive({h} handle) => Session.IsOpen && {pool}.IsLive(handle.Bits);"
            );
        }

        foreach (var t in c.Handles.Where(h => h.Tagged.Count > 0))
        {
            var n = t.Name;
            w.Line();
            w.Open(
                $"internal static Native.{n} Resolve({n} handle, string param) => handle.Type switch"
            );
            foreach (var tag in t.Tagged)
            {
                var member = Names.HandleStem(tag);
                w.Line(
                    $"{n}Type.{member} => new() {{ Idx = {Pool(tag)}.Resolve(handle.Bits, param), Type = (ushort){n}Type.{member} }},"
                );
            }

            w.Line("_ => throw new ArgumentException(\"Unknown buffer handle type.\", param),");
            w.Close(";");
            w.Line();
            w.Line(
                $"internal static Native.{n} ResolveOrInvalid({n} handle, string param) => handle.IsValid ? Resolve(handle, param) : new() {{ Idx = ushort.MaxValue }};"
            );
            w.Line();
            w.Open($"internal static {n} Wrap(Native.{n} handle) => ({n}Type)handle.Type switch");
            foreach (var tag in t.Tagged)
            {
                w.Line(
                    $"{n}Type.{Names.HandleStem(tag)} => Wrap(new Native.{tag} {{ Idx = handle.Idx }}),"
                );
            }

            w.Line("_ => default,");
            w.Close(";");
        }

        w.Close();
        return w.ToString();
    }

    private static string Pool(string handle) => Names.HandleStem(handle) + "Pool";
}
