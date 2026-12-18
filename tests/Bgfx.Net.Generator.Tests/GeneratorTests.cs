using System.Text.Json.Nodes;
using Bgfx.Net.Generator.Shape;
using Xunit;

namespace Bgfx.Net.Generator.Tests;

public class GeneratorTests
{
    private static readonly string Idl = File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "bgfx.idl.json")
    );

    [Fact]
    public void RawPointerWithoutEntryFails()
    {
        var error = Fails(m => AddFunc(m, "set_raw_thing", "void", ("void*", "void*", "_data")));
        Assert.Contains("set_raw_thing", error);
    }

    [Fact]
    public void StaleEntryFails()
    {
        var error = Fails(m => RemoveFunc(m, "set_view_transform"));
        Assert.Contains("Stale entry", error);
    }

    [Fact]
    public void ChangedFingerprintFails()
    {
        var error = Fails(m => Func(m, "create_index_buffer")["args"]![1]!["ctype"] = "uint32_t");
        Assert.Contains("create_index_buffer changed", error);
    }

    [Fact]
    public void UnknownIdlKeyFails()
    {
        var error = Fails(m => Func(m, "touch")["newattribute"] = true);
        Assert.Contains("newattribute", error);
    }

    [Fact]
    public void ChangedEncoderTwinFails()
    {
        var error = Fails(m => Func(m, "encoder_set_state")["args"]![1]!["ctype"] = "uint64_t");
        Assert.Contains("encoder_set_state changed", error);
    }

    [Fact]
    public void StaleEncoderTwinFails()
    {
        var error = Fails(m => RemoveFunc(m, "encoder_set_state"));
        Assert.Contains("encoder_set_state", error);
    }

    [Fact]
    public void FunctionWithoutARowFails()
    {
        var error = Fails(m =>
            AddFunc(m, "set_new_thing", "void", ("uint32_t", "uint32_t", "_value"))
        );
        Assert.Contains("set_new_thing has no row", error);
    }

    [Fact]
    public void HandleCreatorWithoutReturnRuleFails()
    {
        var error = Fails(m =>
            AddFunc(m, "create_mystery_texture", "TextureHandle", ("uint16_t", "uint16_t", "_size"))
        );
        Assert.Contains("create_mystery_texture", error);
    }

    [Fact]
    public void HandleDestroyerWithoutDestroyRuleFails()
    {
        var error = Fails(m =>
        {
            var f = AddFunc(
                m,
                "destroy_mystery",
                "void",
                ("bgfx_texture_handle_t", "TextureHandle", "_handle")
            );
            f["name"] = "destroy";
        });
        Assert.Contains("destroy_mystery", error);
    }

    [Fact]
    public void AmbiguousCallShapeFails()
    {
        var a = new ApiMethod
        {
            Owner = "Bgfx",
            Kind = OwnerKind.Bgfx,
            Name = "Touch",
        };
        a.Params.Add(new ApiParam("", "ushort", "id", null, []));
        a.Params.Add(new ApiParam("", "uint", "depth", "0", []));
        var b = new ApiMethod
        {
            Owner = "Bgfx",
            Kind = OwnerKind.Bgfx,
            Name = "Touch",
        };
        b.Params.Add(new ApiParam("", "ushort", "id", null, []));
        b.Params.Add(new ApiParam("", "byte", "flags", "0", []));

        var error = Assert.Throws<GeneratorException>(() => OverloadLint.Check([a, b])).Message;
        Assert.Contains("Ambiguous", error);
    }

    [Fact]
    public void TryTwinTakesNoMemoryNoExternalAndNoDefaults()
    {
        var api = Generator.Run(Idl).Single(o => o.Path == "Generated/Api.g.cs").Text;
        Assert.Contains(
            "public static bool TryCreateTexture2D(ushort width, ushort height, bool hasMips, ushort numLayers, TextureFormat format, TextureFlags textureFlags, SamplerFlags samplerFlags, out TextureHandle handle)",
            api
        );
    }

    [Fact]
    public void HandleCallsHoldTheCallGateFromTheirLastResolveToTheNativeCall()
    {
        var api = Generator.Run(Idl).Single(o => o.Path == "Generated/Api.g.cs").Text;

        AssertInOrder(
            Body(
                api,
                "public static void Update(DynamicVertexBufferHandle handle, uint startVertex, ReadOnlySpan<byte> mem)"
            ),
            "Upload.Copy(",
            "FrameGate.EnterCall()",
            "__handle = Handles.Resolve(",
            "Native.bgfx_update_dynamic_vertex_buffer("
        );
        AssertInOrder(
            Body(api, "public static TextureHandle GetTexture(FrameBufferHandle handle"),
            "FrameGate.EnterCall()",
            "Handles.Resolve(",
            "Native.bgfx_get_texture("
        );
    }

    private static string Body(string api, string signature)
    {
        var start = api.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, signature);
        return api[start..api.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
    }

    private static void AssertInOrder(string body, params string[] parts)
    {
        var at = 0;
        foreach (var part in parts)
        {
            var next = body.IndexOf(part, at, StringComparison.Ordinal);
            Assert.True(next >= 0, $"'{part}' missing after offset {at} in:\n{body}");
            at = next + part.Length;
        }
    }

    [Fact]
    public void TryTwinOnANonCreatorFails()
    {
        var error = Assert
            .Throws<GeneratorException>(() =>
                OverridesCheck.CheckTwin(
                    new FuncEntry("touch", "3b9a58d6", FuncMode.Generated, TryTwin: true)
                )
            )
            .Message;
        Assert.Contains("touch", error);
    }

    [Fact]
    public void NonZeroNoneFlagFails()
    {
        var error = Fails(m => FlagItem(m, "Debug", "None")["value"] = 1);
        Assert.Contains("DebugFlags.None", error);
    }

    [Fact]
    public void StaleFlagRenameFails()
    {
        var error = Fails(m => FlagItem(m, "Stencil", "None")["name"] = "Off");
        Assert.Contains("Stale entry: flag rename Stencil.None", error);
    }

    [Fact]
    public void UnsetValueThatDriftsFromTheInitDefaultFails()
    {
        var error = Fails(m =>
            Func(m, "attachment_init")["args"]!
                .AsArray()
                .Single(a => (string?)a!["name"] == "_numLayers")!["default"] = 2
        );
        Assert.Contains("bgfx_attachment_t.numLayers", error);
    }

    [Fact]
    public void UnmappedMacroInACommentFails()
    {
        var error = Fails(m =>
            Func(m, "touch")["comments"]!.AsArray().Add("See `BGFX_NOT_A_MACRO`.")
        );
        Assert.Contains("BGFX_NOT_A_MACRO", error);
    }

    [Fact]
    public void ArrayParameterStaysPointerNatively()
    {
        var native = Generator.Run(Idl).Single(o => o.Path == "Generated/Native.g.cs").Text;
        Assert.Contains("bgfx_set_palette_color(byte index, float* rgba)", native);
    }

    private static string Fails(Action<JsonNode> mutate)
    {
        var model = JsonNode.Parse(Idl)!;
        mutate(model);
        return Assert.Throws<GeneratorException>(() => Generator.Run(model.ToJsonString())).Message;
    }

    private static JsonObject Func(JsonNode model, string cname) =>
        model["funcs"]!
            .AsArray()
            .Select(f => f!.AsObject())
            .Single(f => (string?)f["cname"] == cname && f["cpponly"] is null);

    private static JsonObject FlagItem(JsonNode model, string type, string item) =>
        model["types"]!.AsArray().Single(t => (string?)t!["name"] == type)!["flag"]!
            .AsArray()
            .Select(f => f!.AsObject())
            .Single(f => (string?)f["name"] == item);

    private static void RemoveFunc(JsonNode model, string cname) =>
        model["funcs"]!.AsArray().Remove(Func(model, cname));

    private static JsonObject AddFunc(
        JsonNode model,
        string cname,
        string ret,
        params (string CType, string FullType, string Name)[] args
    )
    {
        var retCType = ret == "TextureHandle" ? "bgfx_texture_handle_t" : ret;
        var f = new JsonObject
        {
            ["_order"] = 9999,
            ["name"] = cname,
            ["cname"] = cname,
            ["comments"] = new JsonArray(),
            ["ret"] = new JsonObject { ["ctype"] = retCType, ["fulltype"] = ret },
            ["args"] = new JsonArray([
                .. args.Select(a =>
                    (JsonNode)
                        new JsonObject
                        {
                            ["ctype"] = a.CType,
                            ["fulltype"] = a.FullType,
                            ["name"] = a.Name,
                        }
                ),
            ]),
        };
        model["funcs"]!.AsArray().Add(f);
        return f;
    }
}
