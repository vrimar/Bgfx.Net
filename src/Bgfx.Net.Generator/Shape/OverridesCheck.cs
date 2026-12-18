using Bgfx.Net.Generator.Idl;

namespace Bgfx.Net.Generator.Shape;

internal static class OverridesCheck
{
    public static void Entries(IdlModel model) => CheckStructs(model);

    public static void Run(Catalog c, OverrideRows rows)
    {
        CheckPointerFields(c);
        CheckFunctions(c, rows);
        CheckLifetimes(c.Model);
    }

    private static bool IsHandle(IdlModel model, string name) =>
        model.FindType(name) is { Kind: IdlTypeKind.Handle };

    private static void CheckStructs(IdlModel model)
    {
        var entries = Overrides.Structs.ToDictionary(s => s.CName);
        var structs = model
            .Types.Where(t => t.Kind == IdlTypeKind.Struct && t.Fields.Count > 0)
            .ToList();
        foreach (var t in structs)
        {
            if (!entries.TryGetValue(t.CName!, out var entry))
            {
                throw new GeneratorException(
                    $"Struct {t.CName} has no entry in Overrides.Structs."
                );
            }

            var fingerprint = Fingerprints.Of(t);
            if (fingerprint != entry.Fingerprint)
            {
                throw new GeneratorException(
                    $"Struct {t.CName} changed: fingerprint {fingerprint}, Overrides has {entry.Fingerprint}."
                );
            }

            foreach (var r in entry.Fields)
            {
                if (t.Fields.All(f => f.Name != r.Name))
                {
                    throw new GeneratorException(
                        $"Stale entry: {t.CName}.{r.Name} is not a field."
                    );
                }

                if (!r.OnFields)
                {
                    throw new GeneratorException(
                        $"{r.GetType().Name} on {t.CName}.{r.Name} does not apply to struct fields."
                    );
                }
            }

            CheckUnsetValues(model, t, entry);
        }

        foreach (var stale in entries.Keys.Except(structs.Select(t => t.CName!)))
        {
            throw new GeneratorException($"Stale entry: struct {stale} is not in the IDL.");
        }
    }

    private static void CheckPointerFields(Catalog c)
    {
        foreach (var s in c.Structs.Values.Where(s => s.Entry.Mode != StructMode.Internal))
        {
            foreach (
                var f in s.Type.Fields.Where(f => c.Resolve(f.FullType, s.Type.Name).Pointers > 0)
            )
            {
                if (!s.Entry.Fields.Any(r => r.Name == f.Name && r is ShapeRule))
                {
                    throw new GeneratorException(
                        $"Raw pointer field {s.Type.CName}.{f.Name} has no entry in Overrides.Structs."
                    );
                }
            }
        }
    }

    private static void CheckUnsetValues(IdlModel model, IdlType t, StructEntry entry)
    {
        if (model.Funcs.FirstOrDefault(f => f.Class == t.Name && f.Name == "init") is not { } init)
        {
            return;
        }

        foreach (var r in entry.Fields)
        {
            var value = r switch
            {
                NullableRule n => n.Unset,
                ZeroDefaultRule z => z.Value,
                _ => null,
            };
            var arg = value is null ? null : init.Args.FirstOrDefault(a => a.Name == "_" + r.Name);
            if (arg is not null && arg.Default != value)
            {
                throw new GeneratorException(
                    $"{t.CName}.{r.Name} stands for {value} when unset, but {init.CName} defaults {arg.Name} to {arg.Default ?? "nothing"}."
                );
            }
        }
    }

    private static void CheckFunctions(Catalog c, OverrideRows rows)
    {
        foreach (var e in Overrides.Functions)
        {
            if (!rows.Funcs.TryGetValue(e.CName, out var f))
            {
                throw new GeneratorException($"Stale entry: function {e.CName} is not in the IDL.");
            }

            if (rows.StaticTwin(f) is { } owner)
            {
                throw new GeneratorException(
                    $"Stale entry: {e.CName} is the encoder twin of {owner.CName}, whose row covers it."
                );
            }

            var twin = rows.EncoderTwin(f);
            if (e.EncoderTwin != twin is not null)
            {
                throw new GeneratorException(
                    e.EncoderTwin
                        ? $"Stale entry: {e.CName} has no encoder twin encoder_{e.CName}."
                        : $"{twin!.CName} is the encoder twin of {e.CName}; its row needs EncoderTwin."
                );
            }

            IdlFunc[] covered = twin is null ? [f] : [f, twin];
            foreach (var fn in covered)
            {
                var fp = Fingerprints.Of(fn);
                if (fp != e.Fingerprint)
                {
                    throw new GeneratorException(
                        $"Function {fn.CName} changed to {Fingerprints.Signature(fn)}: fingerprint {fp}, Overrides has {e.Fingerprint}."
                    );
                }

                var named = e
                    .Args.SelectMany(r => r.References.Prepend(r.Name))
                    .Concat(e.Return?.References ?? []);
                foreach (var name in named.Where(n => fn.Args.All(a => a.Name != n)))
                {
                    throw new GeneratorException(
                        $"Stale entry: {fn.CName} has no argument {name}."
                    );
                }
            }

            foreach (var r in e.Args.Where(r => !r.OnArgs))
            {
                throw new GeneratorException(
                    $"{r.GetType().Name} on {e.CName}({r.Name}) does not apply to function arguments."
                );
            }

            if (
                e.Return is ReturnRule.This
                && (f.Class is null or "Encoder" || f.Ret.FullType != "void")
            )
            {
                throw new GeneratorException(
                    $"{e.CName} returns ref this, which needs a void struct method."
                );
            }

            if (e.Return is ReturnRule.Refusable && f.Ret.FullType != "void")
            {
                throw new GeneratorException(
                    $"{e.CName} is Refusable, which needs a void function."
                );
            }

            if (e.EncoderTwin && e.Guard != Guard.Default)
            {
                throw new GeneratorException(
                    $"{e.CName} draws through bgfx's main encoder, which implies Guard.ApiThread; drop its Guard."
                );
            }

            CheckTwin(e);
            if (e.TryTwin && c.Lifetime(f.Ret.FullType).Registrar != "Register")
            {
                throw new GeneratorException(
                    $"{e.CName} has a Try twin, which registers its {f.Ret.FullType} without {f.Ret.FullType}'s own registrar."
                );
            }
        }

        foreach (var f in rows.Generated)
        {
            var entry = rows.For(f);
            var rules = entry?.Args ?? [];
            foreach (var a in f.Args.Where(a => c.Resolve(a.FullType).Pointers > 0))
            {
                if (!rules.Any(r => r.Name == a.Name && r is ShapeRule))
                {
                    throw new GeneratorException(
                        $"Raw pointer {f.CName}({a.FullType} {a.Name}) has no entry in Overrides.Functions."
                    );
                }
            }

            if (
                c.Resolve(f.Ret.FullType).Pointers > 0
                && entry?.Return is not (ReturnRule.Utf8 or ReturnRule.Copy)
            )
            {
                throw new GeneratorException(
                    $"Raw pointer return of {f.CName} ({f.Ret.FullType}) has no entry in Overrides.Functions."
                );
            }

            if (
                c.Resolve(f.Ret.FullType).IsHandle
                && entry?.Return is not (ReturnRule.Register or ReturnRule.Wrap)
            )
            {
                throw new GeneratorException(
                    $"{f.CName} returns a {f.Ret.FullType} but its row in Overrides.Functions has no handle Return rule."
                );
            }

            foreach (
                var a in f.Args.Where(a =>
                    a.Name is "_stage" or "_stream" && c.Resolve(a.FullType).Pointers == 0
                )
            )
            {
                if (!rules.Has<IndexRule>(a.Name))
                {
                    throw new GeneratorException(
                        $"{f.CName}({a.Name}) indexes one of bgfx's binding arrays but its row in Overrides.Functions has no IndexRule."
                    );
                }
            }

            if (f.Name == "destroy" && !rules.Any(r => r is DestroyRule))
            {
                throw new GeneratorException(
                    $"{f.CName} destroys a handle but its row in Overrides.Functions has no DestroyRule."
                );
            }
        }

        var withRows = Overrides.Functions.Select(e => e.CName).ToHashSet();
        foreach (
            var f in rows.Funcs.Values.Where(f =>
                !withRows.Contains((rows.StaticTwin(f) ?? f).CName)
            )
        )
        {
            throw new GeneratorException(
                $"{f.CName} has no row in Overrides.Functions; review it and add one with fingerprint {Fingerprints.Of(f)}."
            );
        }
    }

    internal static void CheckTwin(FuncEntry e)
    {
        if (e.TryTwin && e.Return is not ReturnRule.Register)
        {
            throw new GeneratorException(
                $"{e.CName} has a Try twin, which needs a function whose row registers the handle it creates."
            );
        }

        if (
            !e.TryTwin
            && !e.Args.OfType<SplitArgRule>().Any()
            && e.Args.OfType<TwinFixedRule>().FirstOrDefault() is { } fixedArg
        )
        {
            throw new GeneratorException(
                $"TwinFixedRule on {e.CName}({fixedArg.Name}), which has no twin."
            );
        }
    }

    private static void CheckLifetimes(IdlModel model)
    {
        foreach (var l in Overrides.Lifetimes)
        {
            if (!IsHandle(model, l.Handle))
            {
                throw new GeneratorException(
                    $"Stale entry: lifetime handle {l.Handle} is not in the IDL."
                );
            }
        }

        foreach (
            var h in model.Types.Where(t => t.Kind == IdlTypeKind.Handle && t.Tagged.Count == 0)
        )
        {
            if (Overrides.Lifetimes.All(l => l.Handle != h.Name))
            {
                throw new GeneratorException($"Handle {h.Name} has no lifetime mapping.");
            }
        }
    }
}
