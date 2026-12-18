using System.Diagnostics;
using System.Globalization;
using Bgfx.Net.Generator.Idl;

namespace Bgfx.Net.Generator.Shape;

internal sealed class Surface
{
    private const string Invalid = "BGFX_INVALID_HANDLE";
    private const string CallGate = "using var __call = FrameGate.EnterCall();";

    private static readonly GenericParam FillState = new("TState", "allows ref struct");
    private static readonly GenericParam UniformValue = new("T", "unmanaged");
    private static readonly ApiException Refused = new(
        "BgfxRefusedException",
        "bgfx refused; <see cref=\"BgfxRefusedException.Reason\"/> says why."
    );

    private readonly Catalog _c;
    private readonly OverrideRows _rows;

    public Surface(Catalog catalog, OverrideRows rows)
    {
        _c = catalog;
        _rows = rows;
        foreach (var f in _rows.Generated)
        {
            Methods.AddRange(Build(f, _rows.For(f)));
        }

        Methods.AddRange(_c.Lifetimes.Select(IsLive));
        Methods.AddRange(_c.FlagHelpers.Select(Packer));
    }

    public List<ApiMethod> Methods { get; } = [];

    private sealed class Piece
    {
        public List<ApiParam> Params { get; } = [];
        public List<string> Checks { get; } = [];
        public List<string> Encode { get; } = [];
        public List<string> Late { get; } = [];
        public List<string> Fixed { get; } = [];
        public List<string> After { get; } = [];
        public string? Arg { get; set; }
        public string? Reresolve { get; set; }
        public bool Resolves { get; set; }
        public string? Release { get; set; }
        public Dictionary<string, string> Provides { get; } = [];
        public GenericParam? Generic { get; set; }
        public List<ApiException> Exceptions { get; } = [];
    }

    private sealed record Twin(bool Try, SplitArgRule? Split);

    private List<ApiMethod> Build(IdlFunc f, FuncEntry? e)
    {
        var methods = Build(f, e, twin: null);
        if (e?.TryTwin == true)
        {
            methods.AddRange(Build(f, e, new Twin(Try: true, Split: null)));
        }

        foreach (var split in e?.Args.OfType<SplitArgRule>() ?? [])
        {
            methods.AddRange(Build(f, e, new Twin(Try: false, split)));
        }

        if (e?.Args.OfType<DestroyRule>().Any() == true)
        {
            methods.Add(TryDestroy(f, e));
        }

        return methods;
    }

    private ApiMethod TryDestroy(IdlFunc f, FuncEntry e)
    {
        if (f.Class is not null || f.Args.Count != 1 || !e.Args.Has<DestroyRule>(f.Args[0].Name))
        {
            throw new GeneratorException(
                $"The TryDestroy twin of {f.CName} needs a Bgfx function whose one argument is the handle it destroys."
            );
        }

        var a = f.Args[0];
        var name = Names.Param(a.Name);
        var local = Names.Local(a.Name);
        var type = _c.Resolve(a.FullType).Public;
        var refCounted = _c.Lifetime(type).RefCounted;
        string[] perOwner = refCounted
            ?
            [
                "Each create that returned the handle holds a reference, and bgfx destroys it with the last: destroy it once per create.",
            ]
            : [];
        var m = new ApiMethod
        {
            Owner = "Bgfx",
            Kind = OwnerKind.Bgfx,
            Name = "TryDestroy",
            Comments =
            [
                .. f.Comments,
                "Returns false instead of throwing when the handle is not live, bgfx is not initialized, or the call is made inside a BgfxCallback method.",
                .. perOwner,
            ],
            Return = "bool",
            ReturnComments =
            [
                refCounted
                    ? "True when the handle was live and one of its references is now dropped."
                    : "True when the handle was live and is now destroyed.",
            ],
        };
        if (e.Args.Find<DestroyRule>(a.Name)!.BgfxOwned is { } owned)
        {
            m.Exceptions.Add(new ApiException("InvalidOperationException", owned));
        }

        m.Params.Add(new ApiParam("", type, name, null, a.Comments));
        m.Body.AddRange([
            "if (!Session.TryEnter(out var __session))",
            "{",
            "    return false;",
            "}",
            "",
            "using (__session)",
            "{",
            $"    if (!Handles.TryDestroy({name}, out var {local}))",
            "    {",
            "        return false;",
            "    }",
            "",
            $"    Native.{f.EntryPoint}({local});",
            "    return true;",
            "}",
        ]);
        return m;
    }

    private static ApiMethod IsLive(Lifetime l)
    {
        var m = new ApiMethod
        {
            Owner = "Bgfx",
            Kind = OwnerKind.Bgfx,
            Name = "IsLive",
            Return = "bool",
            SummaryXml =
                "Whether <paramref name=\"handle\"/> was created in this session and not destroyed since.",
            ReturnComments = ["True while the handle may be passed to bgfx."],
            Expression = "Handles.IsLive(handle)",
        };
        m.Params.Add(
            new ApiParam(
                "",
                l.Handle,
                "handle",
                null,
                ["The handle to check; `default` is never live."]
            )
        );
        return m;
    }

    private ApiMethod Packer(FlagHelper h)
    {
        var mask = "0x" + h.Mask.ToString("x" + h.Bits / 4, CultureInfo.InvariantCulture);
        var maskRef = _c.DocRef(Names.Macro(h.Name) + "_MASK")
            ?? throw new GeneratorException($"Helper {h.Name} has no mask.");
        var m = new ApiMethod
        {
            Owner = "Bgfx",
            Kind = OwnerKind.Bgfx,
            Name = h.Name,
            Comments = h.Comments,
            SummaryXml =
                h.Comments.Count > 0
                    ? null
                    : $"Packs <paramref name=\"value\"/> into the bits of <see cref=\"{maskRef}\"/>.",
            Return = h.Enum,
            Expression = $"({h.Enum})((value << {h.Shift}) & {mask})",
        };
        m.Params.Add(new ApiParam("", h.Bits == 64 ? "ulong" : "uint", "value", null, []));
        return m;
    }

    private List<ApiMethod> Build(IdlFunc f, FuncEntry? e, Twin? twin)
    {
        var rules = e?.Args ?? [];
        var consumed = rules.SelectMany(r => r.Consumes).ToHashSet();
        var tryTwin = twin?.Try == true;
        var perArg = new List<List<Piece>>();
        foreach (var a in f.Args)
        {
            perArg.Add(
                consumed.Contains(a.Name) ? [new Piece()]
                : a.Name == twin?.Split?.Name ? Lower(f, a, rules)
                : rules.Has<SplitArgRule>(a.Name) ? [new Piece { Arg = SplitDefault(f, a) }]
                : twin is not null && rules.Find<TwinFixedRule>(a.Name) is { } fixedArg
                    ? [new Piece { Arg = fixedArg.Value }]
                : Lower(f, a, rules)
            );
        }

        var combos = new List<List<Piece>> { new() };
        foreach (var options in perArg)
        {
            combos = [.. combos.SelectMany(c => options.Select(o => new List<Piece>(c) { o }))];
        }

        var kind = f.Class switch
        {
            null => OwnerKind.Bgfx,
            "Encoder" => OwnerKind.Encoder,
            _ => OwnerKind.Struct,
        };
        var owner = kind == OwnerKind.Struct ? _c.Resolve(f.Class!).AsStruct : null;
        var guard =
            kind == OwnerKind.Encoder
                ? null
                : Effective(e) switch
                {
                    Guard.ApiThread => "Threads.CheckApiThread();",
                    Guard.RenderThread => "Threads.CheckRenderThread();",
                    Guard.Default => "using var __session = Session.Enter();",
                    Guard.Unlocked when kind == OwnerKind.Bgfx =>
                        "using var __session = Session.EnterUnlocked();",
                    _ => null,
                };
        var receiver = Receiver(f, kind, owner);
        var methods = new List<ApiMethod>();

        foreach (var combo in combos)
        {
            var m = new ApiMethod
            {
                Owner = owner?.PublicName ?? f.Class ?? "Bgfx",
                Kind = kind,
                Name =
                    (tryTwin ? "Try" : "")
                    + (e?.Name ?? Names.Pascal(f.Name))
                    + twin?.Split?.Suffix,
                Comments = f.Comments,
                Remarks = twin?.Split?.Remarks,
                ReadOnly = kind == OwnerKind.Struct && f.Const,
                ReturnComments =
                    tryTwin ? ["True when bgfx created the handle; false when it refused."]
                    : e?.Return is ReturnRule.Copy
                        ? [$"A copy of bgfx's `{_c.Resolve(f.Ret.FullType).Public}`."]
                    : f.Ret.Comments,
                Refusable = !tryTwin && e?.Return is ReturnRule.Register or ReturnRule.Refusable,
            };
            if (m.Refusable)
            {
                m.Exceptions.Add(Refused);
            }

            var args = new List<string>();
            var values = new Dictionary<string, string>();
            var checks = new List<string>();
            var encode = new List<string>();
            var late = new List<string>();
            var fixeds = new List<string>();
            var after = new List<string>();

            if (guard is not null)
            {
                checks.Add(guard);
            }

            if (receiver is not null)
            {
                checks.AddRange(receiver.Checks);
                fixeds.AddRange(receiver.Fixed);
                after.AddRange(receiver.After);
                args.Add(receiver.Arg!);
            }

            IReadOnlyList<string> caps = [.. e?.Requires ?? [], .. twin?.Split?.Requires ?? []];
            if (caps.Count > 0)
            {
                checks.Add(
                    $"Limits.CheckSupported({string.Join(" | ", caps.Select(x => "CapsFlags." + x))});"
                );
                m.Exceptions.Add(
                    new ApiException(
                        "NotSupportedException",
                        $"The renderer lacks {string.Join(" or ", caps.Select(x => $"<see cref=\"CapsFlags.{x}\"/>"))}."
                    )
                );
            }

            for (var i = 0; i < f.Args.Count; i++)
            {
                var a = f.Args[i];
                var p = combo[i];
                m.Params.AddRange(
                    a.Name == twin?.Split?.Name
                        ? p.Params.Select(x => x with { Default = null })
                        : p.Params
                );
                checks.AddRange(p.Checks);
                encode.AddRange(p.Encode);
                late.AddRange(p.Late);
                fixeds.AddRange(p.Fixed);
                after.AddRange(p.After);
                m.Exceptions.AddRange(p.Exceptions);
                m.Generic ??= p.Generic;

                var value = consumed.Contains(a.Name)
                    ? combo
                        .Select(x => x.Provides.GetValueOrDefault(a.Name))
                        .First(x => x is not null)!
                    : p.Arg!;
                values[a.Name] = value;
                args.Add(value);
            }

            ApplyDefaults(m.Params);
            var call = $"Native.{f.EntryPoint}({string.Join(", ", args)})";
            var release = combo.Select(x => x.Release).OfType<string>().FirstOrDefault();
            var reresolve = combo.Select(x => x.Reresolve).OfType<string>().ToList();
            var gated =
                kind != OwnerKind.Encoder
                && Effective(e) == Guard.Default
                && combo.Any(x => x.Resolves);
            if (gated && late.Count > 0 && combo.Any(x => x.Resolves && x.Reresolve is null))
            {
                throw new GeneratorException(
                    $"{f.CName} resolves a struct's handles before its upload and can't re-resolve them after it."
                );
            }

            if (gated && late.Count == 0)
            {
                checks.Insert(1, CallGate);
            }

            m.Body.AddRange(checks);
            m.Body.AddRange(encode);
            m.Body.AddRange(late);
            if (gated && late.Count > 0)
            {
                m.Body.Add(CallGate);
            }

            if (release is not null && reresolve.Count > 0)
            {
                m.Body.AddRange([
                    "try",
                    "{",
                    .. reresolve.Select(x => "    " + x),
                    "}",
                    "catch",
                    "{",
                    $"    Native.bgfx_net_release({release});",
                    "    throw;",
                    "}",
                ]);
            }

            var inner = new List<string>();
            if (m.Refusable)
            {
                inner.Add("Refusals.Discard();");
            }

            var (ret, wrap) = tryTwin ? TwinReturn(f, m) : Return(f, e, m, values);
            m.Return = ret;
            if (wrap is null)
            {
                inner.Add(call + ";");
                if (e?.Return is ReturnRule.Refusable)
                {
                    inner.Add("Refusals.ThrowIfRefused();");
                }

                inner.AddRange(after);
                if (m.UnscopedRef)
                {
                    inner.Add("return ref this;");
                }
            }
            else if (after.Count == 0)
            {
                inner.Add($"return {wrap(call)};");
            }
            else
            {
                inner.Add($"var __ret = {call};");
                inner.AddRange(after);
                inner.Add($"return {wrap("__ret")};");
            }

            if (fixeds.Count == 0)
            {
                m.Body.AddRange(inner);
            }
            else
            {
                m.Body.AddRange(fixeds.Select(x => $"fixed ({x})"));
                m.Body.Add("{");
                m.Body.AddRange(inner.Select(x => "    " + x));
                m.Body.Add("}");
            }

            methods.Add(m);
        }

        return methods;
    }

    private static Guard Effective(FuncEntry? e) =>
        e is { EncoderTwin: true } ? Guard.ApiThread : e?.Guard ?? Guard.Default;

    private Piece? Receiver(IdlFunc f, OwnerKind kind, StructInfo? owner)
    {
        if (kind == OwnerKind.Encoder)
        {
            var encoder = new Piece { Arg = "__encoder" };
            encoder.Checks.Add("var __encoder = Validate();");
            return encoder;
        }

        if (owner is null)
        {
            return null;
        }

        var self = ByPointer(owner, owner.PublicName, "this", "__this", "ToNative(lenient: true)");
        if (!owner.Pinned && !f.Const)
        {
            self.After.Add(
                _c.KeepsHandles(owner)
                    ? "this = FromNative(__this, this);"
                    : "this = FromNative(__this);"
            );
        }

        return self;
    }

    private static Piece ByPointer(
        StructInfo? s,
        string type,
        string value,
        string local,
        string? copy = null
    )
    {
        var p = new Piece();
        if (s is null || s.Pinned)
        {
            p.Fixed.Add($"{type}* {local} = &{value}");
            p.Arg = local;
        }
        else
        {
            p.Checks.Add($"var {local} = {copy ?? s.ToNative(value)};");
            p.Arg = "&" + local;
        }

        return p;
    }

    private static Piece OutParam(TypeRef t, IdlArg a, string name, string local)
    {
        var p = new Piece { Arg = "&" + local };
        p.Params.Add(new ApiParam("out ", t.Public, name, null, a.Comments));
        p.Checks.Add($"{t.NativeValue} {local} = default;");
        p.After.Add($"{name} = {t.FromNative(local)};");
        return p;
    }

    private (string Type, Func<string, string>? Wrap) Return(
        IdlFunc f,
        FuncEntry? e,
        ApiMethod m,
        IReadOnlyDictionary<string, string> values
    )
    {
        var t = _c.Resolve(f.Ret.FullType);
        switch (e?.Return)
        {
            case ReturnRule.Utf8:
                return ("ReadOnlySpan<byte>", x =>
                    $"MemoryMarshal.CreateReadOnlySpanFromNullTerminated({x})"
                );
            case ReturnRule.Copy:
                return (t.Public, x => t.FromNative("*" + x));
            case ReturnRule.Register:
                var registrar = _c.Lifetime(t.Public).Registrar;
                return (t.Public, x => $"Handles.{registrar}({x})");
            case ReturnRule.Wrap:
                return (t.Public, x => $"Handles.Wrap({x})");
            case ReturnRule.Through through:
                return (t.Public, x => $"{through.Function}({x})");
            case ReturnRule.Cache c:
                return (c.Token, x =>
                    c.CountArg is null
                        ? $"new {c.Token}({x})"
                        : $"new {c.Token}({x}, {values[c.CountArg]})"
                );
            case ReturnRule.This:
                m.UnscopedRef = true;
                return ("ref " + m.Owner, null);
            case ReturnRule.Refusable:
                return ("void", null);
        }

        if (t.IsValue && t.Name == "void")
        {
            return ("void", null);
        }

        if (t.Ref && m.Kind == OwnerKind.Struct)
        {
            m.UnscopedRef = true;
            return ("ref " + t.Public, null);
        }

        return (t.Public, t.FromNative);
    }

    private (string Type, Func<string, string> Wrap) TwinReturn(IdlFunc f, ApiMethod m)
    {
        if (m.Params.Any(p => p.Name == "handle"))
        {
            throw new GeneratorException(
                $"The Try twin of {f.CName} already takes a parameter named handle."
            );
        }

        for (var i = 0; i < m.Params.Count; i++)
        {
            m.Params[i] = m.Params[i] with { Default = null };
        }

        m.Params.Add(
            new ApiParam(
                "out ",
                _c.Resolve(f.Ret.FullType).Public,
                "handle",
                null,
                ["The created handle; default when bgfx refused."]
            )
        );
        return ("bool", x => $"Handles.TryRegister({x}, out handle)");
    }

    private string SplitDefault(IdlFunc f, IdlArg a) =>
        a.Default is { } value
            ? Catalog.Literal(value, _c.Resolve(a.FullType).Public)
            : throw new GeneratorException(
                $"SplitArgRule on {f.CName}({a.Name}), which has no default for the other overloads to pass."
            );

    private static void ApplyDefaults(List<ApiParam> ps)
    {
        var required = false;
        for (var i = ps.Count - 1; i >= 0; i--)
        {
            var p = ps[i];
            if (p.Default is null || required || p.Modifier is "out " or "ref ")
            {
                required = true;
                if (p.Default is not null)
                {
                    ps[i] = p with { Default = null };
                }
            }
        }
    }

    private List<Piece> Lower(IdlFunc f, IdlArg a, IReadOnlyList<Rule> rules)
    {
        var name = Names.Param(a.Name);
        var local = Names.Local(a.Name);
        var shape = rules.Find<ShapeRule>(a.Name);
        switch (shape)
        {
            case null:
                return [LowerPlain(f, a, rules)];
            case MemoryRule mem:
                return LowerMemory(a, mem, name, local);
            case StringRule s:
                return LowerString(a, s, name, local);
            case MatrixRule mx:
                return LowerMatrix(a, mx, name, local);
            case InSpanRule s:
                return [LowerInSpan(a, s, name, local)];
            case OutSpanRule s:
                return LowerOutSpan(f, a, s, name, local);
            case OptionalOutRule:
                return
                [
                    new Piece { Arg = "null" },
                    OutParam(_c.Resolve(a.FullType), a, name, local),
                ];
            case UniformValueRule u:
                return LowerUniform(f, a, u, name, local);
            case CacheRule cr:
                return [LowerCache(f, a, cr, name)];
            default:
                throw new UnreachableException();
        }
    }

    private Piece LowerPlain(IdlFunc f, IdlArg a, IReadOnlyList<Rule> rules)
    {
        var name = Names.Param(a.Name);
        var local = Names.Local(a.Name);
        var p = new Piece();
        var t = _c.Resolve(a.FullType);
        var def = rules.Find<DefaultRule>(a.Name)?.Value ?? a.Default;
        var flags = rules.Find<FlagsRule>(a.Name);
        var split = rules.Find<SplitFlagsRule>(a.Name);
        var en = rules.Find<EnumRule>(a.Name);
        var index = rules.Find<IndexRule>(a.Name);
        var optional = rules.Has<OptionalHandleRule>(a.Name) || def == Invalid;
        var updateTarget = rules.Has<UpdateTargetRule>(a.Name);
        var destroy = rules.Find<DestroyRule>(a.Name);
        IReadOnlyList<string> comments = rules.Find<DocRule>(a.Name) is { } doc
            ? [doc.Text]
            : a.Comments;

        if (a.Array is { } array)
        {
            var vector = array switch
            {
                "[3]" => "Vector3",
                "[4]" => "Vector4",
                _ => throw new GeneratorException(
                    $"No public mapping for {f.CName}({a.FullType}{array} {a.Name})."
                ),
            };
            if (a.Out)
            {
                p.Params.Add(new ApiParam("out ", vector, name, null, comments));
                p.Checks.Add($"{vector} {local} = default;");
                p.Arg = $"(float*)&{local}";
                p.After.Add($"{name} = {local};");
            }
            else
            {
                p.Params.Add(new ApiParam("in ", vector, name, null, comments));
                p.Fixed.Add($"{vector}* {local} = &{name}");
                p.Arg = $"(float*){local}";
            }

            return p;
        }

        if (t.Ref)
        {
            // A fill callback may change the caller's layout after the check and before bgfx reads it.
            if (t.Const && t.Public == "VertexLayout")
            {
                var layout = new Piece { Arg = "&" + local };
                layout.Params.Add(new ApiParam("in ", t.Public, name, null, comments));
                layout.Checks.Add($"var {local} = {name};");
                layout.Checks.Add($"{local}.CheckEnded(nameof({name}));");
                return layout;
            }

            if (t.Const)
            {
                var pass = ByPointer(t.Struct, t.Public, name, local);
                pass.Resolves = t.Struct is { } passed && _c.KeepsHandles(passed);
                pass.Params.Add(new ApiParam("in ", t.Public, name, null, comments));
                return pass;
            }

            if (!a.Out)
            {
                throw new GeneratorException(
                    $"Non-const reference {f.CName}({a.FullType} {a.Name}) is not marked out."
                );
            }

            return OutParam(t, a, name, local);
        }

        if (t.Pointers > 0)
        {
            throw new UnreachableException();
        }

        if (t.IsHandle)
        {
            p.Params.Add(
                new ApiParam("", t.Public, name, def == Invalid ? "default" : null, comments)
            );
            var resolve =
                destroy is not null ? "Destroy"
                : updateTarget ? "ResolveUpdateTarget"
                : optional ? "ResolveOrInvalid"
                : "Resolve";
            p.Checks.Add($"var {local} = Handles.{resolve}({name}, nameof({name}));");
            p.Arg = local;
            if (destroy is null)
            {
                p.Reresolve = $"{local} = Handles.{resolve}({name}, nameof({name}));";
                p.Resolves = true;
            }

            if (destroy is not null)
            {
                p.Exceptions.Add(
                    new ApiException(
                        "ArgumentException",
                        $"<paramref name=\"{Names.Camel(a.Name)}\"/> is not live."
                    )
                );
                if (destroy.BgfxOwned is { } owned)
                {
                    p.Exceptions.Add(new ApiException("InvalidOperationException", owned));
                }
            }

            return p;
        }

        if (split is not null)
        {
            if (def is not null)
            {
                CheckFlagDefault(f, a, def, split.First, split.Second);
            }

            var first = def is null ? null : FlagDefault(split.First, def);
            var second = def is null ? null : FlagDefault(split.Second, def);
            var firstName = Names.Param(split.First);
            var secondName = Names.Param(split.Second);
            p.Params.Add(new ApiParam("", split.First, firstName, first, comments));
            p.Params.Add(new ApiParam("", split.Second, secondName, second, comments));
            p.Arg = $"(ulong){firstName} | (ulong){secondName}";
            if (!rules.Has<AnyValueRule>(a.Name))
            {
                p.Checks.Add(
                    $"var {local} = FlagFields.CheckSplit({firstName}, {secondName}, nameof({firstName}), nameof({secondName}));"
                );
                p.Arg = local;
            }

            return p;
        }

        var native = _c.Resolve(a.CType).Native;
        var type = flags?.Enum ?? en?.Enum ?? t.Public;
        var enumRef = t.IsEnum ? EnumRef(f, type) : type;
        if (en is null && t.IsEnum && def?.EndsWith("::Count", StringComparison.Ordinal) == true)
        {
            p.Params.Add(new ApiParam("", type + "?", name, "null", comments));
            p.Arg = rules.Find<UnboundFormatRule>(a.Name) is { } unbound
                ? $"{name} ?? ({Names.Local(unbound.HandleArg)}.Idx == ushort.MaxValue ? {enumRef}.RGBA8 : {enumRef}.Count)"
                : $"{name} ?? {enumRef}.Count";
            p.Checks.Add(
                Catalog.StrictEnum(type, rules, a.Name)
                    ? $"Limits.CheckTextureFormat({name}, nameof({name}));"
                    : $"Limits.CheckEnum((uint)({name} ?? default), (uint){enumRef}.Count, nameof({name}));"
            );
            return p;
        }

        string? defaultValue = null;
        if (def is not null)
        {
            if (flags is not null)
            {
                CheckFlagDefault(f, a, def, flags.Enum);
            }

            defaultValue = flags is not null
                ? FlagDefault(flags.Enum, def)
                : _c.Value(def, type) switch
                {
                    DefaultExpr.EnumMember e => EnumRef(f, e.Value),
                    DefaultExpr.Literal l => l.Value,
                    _ => throw new GeneratorException($"Unsupported default '{def}' for {type}."),
                };
        }

        p.Params.Add(new ApiParam("", type, name, defaultValue, comments));
        p.Arg =
            type == "bool" ? $"(byte)({name} ? 1 : 0)"
            : flags is not null || en is not null ? $"({native}){name}"
            : name;

        var sentinel = def is "UINT8_MAX" or "UINT16_MAX" or "UINT32_MAX" or "UINT64_MAX"
            ? defaultValue
            : null;
        if (flags is not null && !rules.Has<AnyValueRule>(a.Name))
        {
            CheckFlagFields(p, flags.Enum, name, sentinel);
        }

        if (t.Name == "ViewId")
        {
            p.Checks.Add($"Limits.CheckView({name}, nameof({name}));");
        }

        if (rules.Has<UnitRangeRule>(a.Name))
        {
            p.Checks.Add($"Limits.CheckUnitRange({name}, nameof({name}));");
        }

        if (index is not null)
        {
            AddCheck(
                p,
                $"Limits.CheckIndex({name}, Limits.{index.Limit}, nameof({name}));",
                name,
                sentinel
            );
        }

        if (rules.Find<IndependentBlendRule>(a.Name) is { } blend)
        {
            p.Checks.Add(
                $"FlagFields.CheckIndependentBlend({Names.Param(blend.StateArg)}, {name}, nameof({name}));"
            );
        }

        if (
            flags?.Enum == "BufferFlags"
            && f.Ret.FullType is "IndexBufferHandle" or "DynamicIndexBufferHandle"
        )
        {
            p.Checks.Add($"Limits.CheckIndex32(({name} & BufferFlags.Index32) != 0);");
            p.Exceptions.Add(
                new ApiException(
                    "NotSupportedException",
                    $"<paramref name=\"{name}\"/> has <see cref=\"BufferFlags.Index32\"/> and the renderer lacks <see cref=\"CapsFlags.Index32\"/>."
                )
            );
        }

        if (en is null && t.IsEnum)
        {
            p.Checks.Add(
                Catalog.StrictEnum(type, rules, a.Name)
                    ? $"Limits.CheckTextureFormat({name}, nameof({name}));"
                    : $"Limits.CheckEnum((uint){name}, (uint){enumRef}.Count, nameof({name}));"
            );
        }

        return p;
    }

    private void CheckFlagFields(Piece p, string flagEnum, string name, string? sentinel)
    {
        if (_c.Flag(flagEnum).Checked)
        {
            AddCheck(p, $"FlagFields.Check({name}, nameof({name}));", name, sentinel);
        }
    }

    private static void AddCheck(Piece p, string check, string name, string? sentinel)
    {
        if (sentinel is null)
        {
            p.Checks.Add(check);
            return;
        }

        p.Checks.AddRange([$"if ({name} != {sentinel})", "{", "    " + check, "}"]);
    }

    private string EnumRef(IdlFunc f, string expr)
    {
        var owner = f.Class is null or "Encoder" ? null : _c.Resolve(f.Class).AsStruct;
        var head = expr.Split('.')[0];
        return owner?.Type.Fields.Any(x => Names.Pascal(x.Name) == head) == true
            ? $"global::{Names.Namespace}.{expr}"
            : expr;
    }

    private void CheckFlagDefault(IdlFunc f, IdlArg a, string expr, params string[] flagEnums)
    {
        if (_c.Value(expr, _c.Flag(flagEnums[0]).Underlying) is not DefaultExpr.Flags flags)
        {
            return;
        }

        var foreign = flags
            .Members.Where(d => !flagEnums.Contains(d.Enum))
            .Select(d => d.Enum + "." + d.Member)
            .ToList();
        if (foreign.Count > 0)
        {
            throw new GeneratorException(
                $"Default of {f.CName}({a.Name}) names {string.Join(", ", foreign)}, outside {string.Join(" and ", flagEnums)}."
            );
        }
    }

    private string FlagDefault(string flagEnum, string expr)
    {
        switch (_c.Value(expr, _c.Flag(flagEnum).Underlying))
        {
            case DefaultExpr.Literal l:
                return $"({flagEnum}){l.Value}";
            case DefaultExpr.Flags flags:
                var parts = flags
                    .Members.Where(d => d.Enum == flagEnum)
                    .Select(d => $"{d.Enum}.{d.Member}")
                    .ToList();
                return parts.Count == 0 ? $"({flagEnum})0" : string.Join(" | ", parts);
            default:
                throw new GeneratorException($"Unsupported default '{expr}' for {flagEnum}.");
        }
    }

    private static List<Piece> LowerMemory(IdlArg a, MemoryRule mem, string name, string local)
    {
        var texture = mem.Texture ? "true" : "false";
        var span = new Piece { Arg = local, Release = local };
        span.Params.Add(new ApiParam("", "ReadOnlySpan<byte>", name, null, a.Comments));
        span.Late.Add($"var {local} = Upload.Copy({name}, texture: {texture}, nameof({name}));");

        var fill = new Piece
        {
            Arg = local,
            Generic = FillState,
            Release = local,
        };
        fill.Params.Add(
            new ApiParam(
                "",
                "uint",
                name + "Size",
                null,
                [$"Size in bytes of the data `_{name}Fill` writes."]
            )
        );
        fill.Params.Add(
            new ApiParam(
                "",
                "FillAction<TState>",
                name + "Fill",
                null,
                [.. a.Comments, "Written in place into the block bgfx allocates."]
            )
        );
        fill.Params.Add(
            new ApiParam("", "TState", name + "State", null, [$"State passed to `_{name}Fill`."])
        );
        fill.Late.Add(
            $"var {local} = Upload.Fill({name}Size, {name}Fill, {name}State, texture: {texture}, nameof({name}Size), nameof({name}Fill));"
        );

        var host = new Piece { Arg = local, Release = local };
        host.Params.Add(
            new ApiParam(
                "",
                "HostBuffer",
                name + "Source",
                null,
                [
                    .. a.Comments,
                    "Referenced, not copied: bgfx holds the buffer until it has read the data.",
                ]
            )
        );
        host.Params.Add(
            new ApiParam(
                "",
                "uint",
                name + "Offset",
                null,
                [$"Offset of the data in `_{name}Source`, in bytes."]
            )
        );
        host.Params.Add(
            new ApiParam("", "uint", name + "Length", null, ["Length of the data in bytes."])
        );
        host.Late.Add(
            $"var {local} = Upload.Reference({name}Source, {name}Offset, {name}Length, texture: {texture}, nameof({name}Source), nameof({name}Offset), nameof({name}Length));"
        );

        List<Piece> pieces = [span, fill, host];
        if (a.Default == "NULL")
        {
            pieces.Insert(0, new Piece { Arg = "null" });
        }

        return pieces;
    }

    private static List<Piece> LowerString(IdlArg a, StringRule s, string name, string local)
    {
        var chars = new Piece { Arg = local + "Ptr" };
        chars.Params.Add(new ApiParam("", "ReadOnlySpan<char>", name, null, a.Comments));
        chars.Encode.Add($"Span<byte> {local}Stack = stackalloc byte[Utf8Buffer.StackBytes];");
        chars.Encode.Add($"using var {local} = Utf8Buffer.Encode({name}, {local}Stack);");
        chars.Fixed.Add($"byte* {local}Ptr = {local}");

        var bytes = new Piece { Arg = local + "Ptr" };
        bytes.Params.Add(new ApiParam("", "ReadOnlySpan<byte>", name, null, a.Comments));
        if (s.LengthArg is { } len)
        {
            chars.Provides[len] = $"{local}.Length";
            bytes.Fixed.Add($"byte* {local}Ptr = {name}");
            bytes.Provides[len] = $"{name}.Length";
        }
        else
        {
            chars.Checks.Add($"Limits.CheckNoNul({name}, nameof({name}));");
            bytes.Checks.Add($"Limits.CheckNoNul({name}, nameof({name}));");
            bytes.Encode.Add($"Span<byte> {local}Stack = stackalloc byte[Utf8Buffer.StackBytes];");
            bytes.Encode.Add($"using var {local} = Utf8Buffer.Terminate({name}, {local}Stack);");
            bytes.Fixed.Add($"byte* {local}Ptr = {local}");
        }

        if (s.MaxBytes is { } max)
        {
            chars.Encode.Add($"Limits.CheckUtf8Length({local}.Length, {max}, nameof({name}));");
            bytes.Checks.Add($"Limits.CheckUtf8Length({name}.Length, {max}, nameof({name}));");
        }

        return [chars, bytes];
    }

    private static List<Piece> LowerMatrix(IdlArg a, MatrixRule mx, string name, string local)
    {
        var one = new Piece { Arg = local };
        one.Params.Add(
            new ApiParam(
                "in ",
                "Matrix4x4",
                name,
                null,
                mx.CountArg is null ? a.Comments : ["Matrix."]
            )
        );
        one.Fixed.Add($"Matrix4x4* {local} = &{name}");
        if (mx.CountArg is not { } count)
        {
            return [one];
        }

        one.Provides[count] = "1";

        var many = new Piece { Arg = local };
        many.Params.Add(new ApiParam("", "ReadOnlySpan<Matrix4x4>", name, null, ["Matrices."]));
        many.Checks.Add($"var {local}Count = Limits.Count16({name}.Length, nameof({name}));");
        many.Fixed.Add($"Matrix4x4* {local} = {name}");
        many.Provides[count] = $"{local}Count";
        return [one, many];
    }

    private Piece LowerInSpan(IdlArg a, InSpanRule s, string name, string local)
    {
        var info = _c.Resolve(a.FullType).AsStruct;
        var p = new Piece { Arg = local, Resolves = _c.KeepsHandles(info) };
        p.Params.Add(new ApiParam("", $"ReadOnlySpan<{info.PublicName}>", name, null, a.Comments));
        p.Checks.Add($"var {local}Count = Limits.Count8({name}.Length, nameof({name}));");
        p.Checks.Add($"var {local} = stackalloc {info.NativeName}[{name}.Length];");
        p.Checks.Add(
            $"for (var i = 0; i < {name}.Length; i++) {local}[i] = {info.ToNative($"{name}[i]")};"
        );
        p.Provides[s.CountArg] = $"{local}Count";
        return p;
    }

    private List<Piece> LowerOutSpan(IdlFunc f, IdlArg a, OutSpanRule s, string name, string local)
    {
        var publicType = _c.Resolve(a.FullType).Public;
        var capacity = _c.Resolve(f.Args.Single(x => x.Name == s.CapacityArg).FullType).Public;
        var none = new Piece { Arg = "null" };
        none.Provides[s.CapacityArg] = "0";

        var with = new Piece { Arg = local };
        with.Params.Add(new ApiParam("", $"Span<{publicType}>", name, null, a.Comments));
        with.Fixed.Add($"{publicType}* {local} = {name}");
        with.Provides[s.CapacityArg] =
            $"({capacity})Math.Min((ulong){name}.Length, {capacity}.MaxValue)";
        return a.Default == "NULL" ? [none, with] : [with];
    }

    private static List<Piece> LowerUniform(
        IdlFunc f,
        IdlArg a,
        UniformValueRule u,
        string name,
        string local
    )
    {
        var handle = Names.Local(u.HandleArg);
        var count = f.Args.Single(x => x.Name == u.CountArg);
        var countName = Names.Param(count.Name);

        var one = new Piece { Arg = local, Generic = UniformValue };
        one.Params.Add(new ApiParam("in ", "T", name, null, ["Value, of the uniform's type."]));
        one.Checks.Add(
            $"Handles.CheckUniformValue({handle}, (uint)sizeof(T), 1, UniformFreq.{u.Freq}, nameof({name}));"
        );
        one.Fixed.Add($"T* {local} = &{name}");
        one.Provides[u.CountArg] = "1";

        var many = new Piece { Arg = local, Generic = UniformValue };
        many.Params.Add(
            new ApiParam(
                "",
                "ReadOnlySpan<T>",
                name,
                null,
                ["Values of the uniform's type, one per element."]
            )
        );
        many.Params.Add(new ApiParam("", "ushort", countName, "ushort.MaxValue", count.Comments));
        many.Checks.Add(
            $"var {local}Num = Handles.CheckUniformValue({handle}, (ulong){name}.Length * (ulong)sizeof(T), {countName}, UniformFreq.{u.Freq}, nameof({name}));"
        );
        many.Fixed.Add($"T* {local} = {name}");
        many.Provides[u.CountArg] = $"{local}Num";
        return [one, many];
    }

    private static Piece LowerCache(IdlFunc f, IdlArg a, CacheRule cr, string name)
    {
        var p = new Piece { Arg = $"{name}.Index" };
        p.Params.Add(
            new ApiParam("", cr.Token, name, a.Default is null ? null : "default", a.Comments)
        );
        if (cr.CountArg is not { } countArg)
        {
            p.Checks.Add($"{name}.Check();");
        }
        else
        {
            var countName = Names.Param(countArg);
            var count = f.Args.Single(x => x.Name == countArg);
            p.Params.Add(
                new ApiParam(
                    "",
                    "ushort",
                    countName,
                    count.Default is null ? null : Catalog.Literal(count.Default, "ushort"),
                    count.Comments
                )
            );
            p.Checks.Add($"{name}.Check({countName});");
            p.Provides[countArg] = countName;
        }

        return p;
    }
}
