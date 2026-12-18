using System.Globalization;
using System.Reflection;
using Xunit;

namespace BgfxNet.Tests;

public class SurfaceTests
{
    [Fact]
    public void NoPublicMemberExposesPointersArraysStringsOrParams()
    {
        var offenders = new List<string>();
        foreach (var type in typeof(Bgfx).Assembly.GetExportedTypes())
        {
            const BindingFlags all =
                BindingFlags.Public
                | BindingFlags.Instance
                | BindingFlags.Static
                | BindingFlags.DeclaredOnly;
            foreach (var field in type.GetFields(all))
            {
                if (Bad(field.FieldType))
                {
                    offenders.Add($"{type.Name}.{field.Name}");
                }
            }

            foreach (
                var method in type.GetMethods(all).Concat<MethodBase>(type.GetConstructors(all))
            )
            {
                if (
                    method is MethodInfo m
                    && (
                        Bad(m.ReturnType)
                        || (m.ReturnType == typeof(string) && !type.IsSubclassOf(typeof(Exception)))
                    )
                    && m.Name != "ToString"
                )
                {
                    offenders.Add(
                        $"{type.Name}.{method.Name} returns {((MethodInfo)method).ReturnType.Name}"
                    );
                }

                foreach (var p in method.GetParameters())
                {
                    if (Bad(p.ParameterType) || p.IsDefined(typeof(ParamArrayAttribute)))
                    {
                        offenders.Add($"{type.Name}.{method.Name}({p.Name})");
                    }
                }
            }
        }

        Assert.Empty(offenders);
    }

    [Fact]
    public void FlagEnumsHoldOnlyFlagValues()
    {
        var offenders = new List<string>();
        foreach (
            var type in typeof(Bgfx)
                .Assembly.GetExportedTypes()
                .Where(t => t.IsEnum && t.IsDefined(typeof(FlagsAttribute)))
        )
        {
            foreach (var name in Enum.GetNames(type))
            {
                if (
                    name.EndsWith("Shift", StringComparison.Ordinal)
                    || (
                        name == "None"
                        && Convert.ToUInt64(Enum.Parse(type, name), CultureInfo.InvariantCulture)
                            != 0
                    )
                )
                {
                    offenders.Add($"{type.Name}.{name}");
                }
            }
        }

        Assert.Empty(offenders);
    }

    private static bool Bad(Type t)
    {
        var e = t.IsByRef ? t.GetElementType()! : t;
        return e.IsPointer || e.IsFunctionPointer || e.IsArray;
    }
}
