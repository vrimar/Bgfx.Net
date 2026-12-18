using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using Bgfx.Net.Generator.Shape;

namespace Bgfx.Net.Generator.Emit;

internal sealed partial class Docs(Catalog c)
{
    private static readonly HashSet<string> StateHelpers =
    [
        "BGFX_STATE_BLEND_FUNC",
        "BGFX_STATE_BLEND_FUNC_SEPARATE",
        "BGFX_STATE_BLEND_EQUATION",
        "BGFX_STATE_BLEND_EQUATION_SEPARATE",
    ];

    private static readonly Dictionary<string, string> Callbacks = new()
    {
        ["CallbackI"] = "BgfxCallback",
        ["CallbackI::fatal"] = "BgfxCallback.Fatal",
        ["CallbackI::screenShot"] = "BgfxCallback.ScreenShot",
    };

    public void Summary(
        CodeWriter w,
        IReadOnlyList<string> lines,
        IReadOnlyCollection<string>? parameters = null,
        string? xml = null
    )
    {
        var text = lines
            .Select(Untag)
            .Where(l => l.Length > 0)
            .Select(l => Text(l, parameters ?? []))
            .ToList();
        if (xml is not null)
        {
            text.Add(xml);
        }

        if (text.Count == 0)
        {
            return;
        }

        w.Line("/// <summary>");
        foreach (var l in text)
        {
            w.Line("/// " + l);
        }

        w.Line("/// </summary>");
    }

    public void Param(
        CodeWriter w,
        string name,
        IReadOnlyList<string> lines,
        IReadOnlyCollection<string> parameters
    )
    {
        if (lines.Count > 0)
        {
            w.Line(
                $"/// <param name=\"{name}\">{Text(string.Join(" ", lines.Select(l => l.Trim())), parameters)}</param>"
            );
        }
    }

    public void Returns(
        CodeWriter w,
        IReadOnlyList<string> lines,
        IReadOnlyCollection<string> parameters
    )
    {
        if (lines.Count > 0)
        {
            w.Line(
                $"/// <returns>{Text(string.Join(" ", lines.Select(l => l.Trim())), parameters)}</returns>"
            );
        }
    }

    public void Remarks(CodeWriter w, string text, IReadOnlyCollection<string> parameters) =>
        w.Line($"/// <remarks>{Text(text, parameters)}</remarks>");

    private string Text(string line, IReadOnlyCollection<string> parameters)
    {
        var parts = line.Trim().Split('`');
        var sb = new StringBuilder();
        for (var i = 0; i < parts.Length; i++)
        {
            var code = i % 2 == 1 && i < parts.Length - 1;
            sb.Append(code ? Code(parts[i], parameters) : Prose(parts[i], parameters));
        }

        return sb.ToString();
    }

    private static string Untag(string line)
    {
        var l = line.Trim();
        if (!l.StartsWith('@'))
        {
            return l;
        }

        var space = l.IndexOf(' ');
        var tag = space < 0 ? l[1..] : l[1..space];
        var rest = space < 0 ? "" : l[(space + 1)..].Trim();
        return tag switch
        {
            "attention" => "Attention: " + rest,
            "warning" => "Warning: " + rest,
            _ => rest,
        };
    }

    private static string Escape(string s) => SecurityElement.Escape(s) ?? "";

    private static string CodeText(string s) => $"<c>{Escape(s)}</c>";

    private static string See(string cref) => $"<see cref=\"BgfxNet.{cref}\"/>";

    private string Prose(string text, IReadOnlyCollection<string> parameters)
    {
        var sb = new StringBuilder();
        var last = 0;
        foreach (Match m in ProseToken().Matches(text))
        {
            sb.Append(Escape(text[last..m.Index]));
            sb.Append(m.Value.StartsWith('_') ? Argument(m.Value, parameters) : Macro(m.Value));
            last = m.Index + m.Length;
        }

        sb.Append(Escape(text[last..]));
        return sb.ToString();
    }

    private string Code(string span, IReadOnlyCollection<string> parameters)
    {
        var s = span.Trim();
        if (ArgumentName().IsMatch(s))
        {
            return Argument(s, parameters);
        }

        if (MacroName().IsMatch(s))
        {
            return Macro(s);
        }

        var path = s.StartsWith("bgfx::", StringComparison.Ordinal) ? s["bgfx::".Length..] : s;
        return TypeRef(path) is { } cref ? See(cref) : CodeText(s);
    }

    private static string Argument(string name, IReadOnlyCollection<string> parameters)
    {
        var param = Names.Camel(name);
        return parameters.Contains(param) ? $"<paramref name=\"{param}\"/>" : CodeText(param);
    }

    private string Macro(string token)
    {
        if (token == "BGFX_INVALID_HANDLE")
        {
            return "<c>default</c>";
        }

        if (token == "NULL" || token.StartsWith("BGFX_CONFIG_", StringComparison.Ordinal))
        {
            return CodeText(token);
        }

        if (Names.LimitMacros.TryGetValue(token, out var limit))
        {
            return $"<see cref=\"{limit}\"/>";
        }

        var call = token.IndexOf('(', StringComparison.Ordinal);
        var name = call < 0 ? token : token[..call];
        if (call < 0 && c.DocWildcard(name) is { } flags)
        {
            return Wildcard(flags, name);
        }

        var cref = (call < 0 ? c.DocRef(name) : null)
            ?? c.DocHelper(name)
            ?? (
                StateHelpers.Contains(name)
                    ? "Bgfx." + Names.MacroPascal(name["BGFX_".Length..])
                    : null
            );
        return cref is not null
            ? $"<see cref=\"{cref}\"/>"
            : throw new GeneratorException(
                $"No C# mapping for the macro `{token}` in an IDL comment."
            );
    }

    private static string Wildcard(string flags, string pattern)
    {
        var prefix = Names.Macro(flags[..^"Flags".Length]) + "_";
        var rest = pattern.StartsWith(prefix, StringComparison.Ordinal)
            ? pattern[prefix.Length..]
            : "*";
        var members = string.Concat(
            rest.Split('_')
                .Select(p =>
                    UpperWord()
                        .Replace(p, m =>
                            m.Length > 1 ? m.Value[0] + m.Value[1..].ToLowerInvariant() : m.Value
                        )
                )
        );
        return members is "" or "*"
            ? See(flags)
            : CodeText($"{flags}.{members}{(pattern.EndsWith('_') ? "*" : "")}");
    }

    private string? TypeRef(string path)
    {
        if (Callbacks.TryGetValue(path, out var callback))
        {
            return callback;
        }

        var parts = path.TrimEnd(')', '(').Split("::");
        if (parts.Length > 1 && parts[^1] == "Enum")
        {
            parts = parts[..^1];
        }

        if (parts.Any(p => !Identifier().IsMatch(p)))
        {
            return null;
        }

        if (c.Enums.FirstOrDefault(e => e.EnumName == parts[0]) is { } en)
        {
            return parts.Length == 1 ? en.EnumName
                : parts.Length == 2
                && (parts[1] == "Count" || en.EnumItems.Any(i => i.Name == parts[1]))
                    ? $"{en.EnumName}.{parts[1]}"
                : null;
        }

        if (parts.Length == 1 && c.Handles.Any(h => h.Name == parts[0]))
        {
            return parts[0];
        }

        for (var n = parts.Length; n > 0; n--)
        {
            var name = string.Concat(parts[..n]);
            if (
                c.Structs.Values.FirstOrDefault(s =>
                    s.PublicName == name && s.Layout != StructLayout.Internal
                )
                is not { } s
            )
            {
                continue;
            }

            if (n == parts.Length)
            {
                return s.PublicName;
            }

            var field =
                n == parts.Length - 1
                    ? c.Shapes(s).FirstOrDefault(f => f.Field.Name == parts[n])
                    : null;
            return field is null || field.Kind is FieldShapeKind.Omit or FieldShapeKind.Hidden
                ? null
                : $"{s.PublicName}.{field.Name}";
        }

        return null;
    }

    [GeneratedRegex(
        @"\b(?:BGFX|BX)_[A-Z0-9_]+(?:\([^)]*\))?|\bU?INT(?:8|16|32|64|PTR)_MAX\b|(?<![\w.])_[a-z][A-Za-z0-9]*\b"
    )]
    private static partial Regex ProseToken();

    [GeneratedRegex(@"^_[a-z][A-Za-z0-9]*$")]
    private static partial Regex ArgumentName();

    [GeneratedRegex(@"^(?:(?:BGFX|BX)_.*|U?INT(?:8|16|32|64|PTR)_MAX|NULL)$")]
    private static partial Regex MacroName();

    [GeneratedRegex("[A-Z]+")]
    private static partial Regex UpperWord();

    [GeneratedRegex(@"^[A-Za-z_]\w*$")]
    private static partial Regex Identifier();
}
