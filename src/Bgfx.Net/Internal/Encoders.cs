using System.Diagnostics.CodeAnalysis;

namespace BgfxNet;

internal static unsafe class Encoders
{
    private static long[] s_state = [];
    private static int[] s_owner = [];
    private static void* s_main;

    internal static void Allocate(int maxEncoders, void* main)
    {
        s_state = Slots.Carry(s_state, maxEncoders);
        s_state[0] = Slots.Issue(s_state[0]);
        s_owner = new int[maxEncoders];
        s_main = main;
        FrameGate.Reset();
    }

    internal static void Retire()
    {
        Slots.Retire(s_state);
        s_owner = [];
        s_main = null;
        FrameGate.Reset();
    }

    internal static bool TryBegin(out Encoder encoder, bool forceNewEncoder)
    {
        Open();
        var native = Native.bgfx_encoder_begin((byte)(forceNewEncoder ? 1 : 0));
        if (native == null)
        {
            Close();
            encoder = default;
            return false;
        }

        var states = s_state;
        if (native == s_main)
        {
            Close();
            encoder = new Encoder(native, Slots.Bits(0, Volatile.Read(ref states[0])));
            return true;
        }

        var owners = s_owner;
        for (var slot = 1; slot < owners.Length; slot++)
        {
            var state = Volatile.Read(ref states[slot]);
            var open = Slots.Issue(state);
            if (
                (state & Slots.Issued) == 0
                && Interlocked.CompareExchange(ref states[slot], open, state) == state
            )
            {
                owners[slot] = Environment.CurrentManagedThreadId;
                encoder = new Encoder(native, Slots.Bits(slot, open));
                return true;
            }
        }

        Native.bgfx_encoder_end(native);
        Close();
        throw new InvalidOperationException(
            "bgfx handed out more encoders than Caps.Limits.MaxEncoders."
        );
    }

    internal static void* Validate(void* encoder, ulong bits)
    {
        if (!Slots.TryLive(s_state, bits, out var slot, out _))
        {
            ThrowEnded();
        }

        if (slot == 0)
        {
            Threads.CheckApiThread();
        }

        return encoder;
    }

    internal static void End(void* encoder, ulong bits)
    {
        var states = s_state;
        if (!Slots.TryLive(states, bits, out var slot, out var state) || slot == 0)
        {
            return;
        }

        s_owner[slot] = 0;
        if (Interlocked.CompareExchange(ref states[slot], Slots.Retired(state), state) == state)
        {
            Native.bgfx_encoder_end(encoder);
            Close();
        }
    }

    internal static void CheckNoneOpenOnThisThread()
    {
        if (HoldsOneOnThisThread())
        {
            throw new InvalidOperationException(
                "This thread holds an open encoder; dispose it before calling Frame or Shutdown."
            );
        }
    }

    private static bool HoldsOneOnThisThread()
    {
        var thread = Environment.CurrentManagedThreadId;
        var states = s_state;
        var owners = s_owner;
        for (var slot = 1; slot < owners.Length; slot++)
        {
            if ((Volatile.Read(ref states[slot]) & Slots.Issued) != 0 && owners[slot] == thread)
            {
                return true;
            }
        }

        return false;
    }

    private static void Open()
    {
        var spin = default(SpinWait);
        while (!FrameGate.TryEnterEncoder())
        {
            if (HoldsOneOnThisThread())
            {
                throw new InvalidOperationException(
                    "Frame is waiting for this thread's open encoder; dispose it before beginning another."
                );
            }

            spin.SpinOnce();
        }
    }

    private static void Close() => FrameGate.ExitEncoder();

    [DoesNotReturn]
    private static void ThrowEnded() =>
        throw new InvalidOperationException("The encoder was ended.");
}
