using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace BgfxNet;

internal static unsafe class Refusals
{
    private const int MessageBytes = 256;

    [DoesNotReturn]
    internal static void Throw(string api) => throw Take(api);

    internal static BgfxRefusedException Take(string api)
    {
        var message = stackalloc byte[MessageBytes];
        return Create(api, Native.bgfx_net_take_refusal(message, MessageBytes), message);
    }

    internal static void ThrowIfRefused([CallerMemberName] string api = "")
    {
        var message = stackalloc byte[MessageBytes];
        var code = Native.bgfx_net_take_refusal(message, MessageBytes);
        if (code != 0)
        {
            throw Create(api, code, message);
        }
    }

    internal static void Discard() => Native.bgfx_net_take_refusal(null, 0);

    private static BgfxRefusedException Create(string api, uint code, byte* message)
    {
        var reason = Enum.IsDefined((BgfxRefusal)code)
            ? (BgfxRefusal)code
            : BgfxRefusal.Unspecified;
        var detail = Encoding.UTF8.GetString(
            MemoryMarshal.CreateReadOnlySpanFromNullTerminated(message)
        );
        return new BgfxRefusedException(
            reason,
            detail.Length == 0 ? $"bgfx refused {api}." : $"bgfx refused {api}: {detail}"
        );
    }
}
