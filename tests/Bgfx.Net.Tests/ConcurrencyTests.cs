using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Xunit;

namespace BgfxNet.Tests;

public class ConcurrencyTests
{
    [SkippableFact]
    public void ResourceCallsFromManyThreadsLoseNothing()
    {
        const int Threads = 8;
        const int Iterations = 200;
        var limits = new BgfxNetLimits { MaxHostBuffers = 64, MaxPendingFences = 64 };
        using var session = Noop.Start(limits: limits);
        using var stop = new CancellationTokenSource();
        var errors = new System.Collections.Concurrent.ConcurrentQueue<Exception>();

        var workers = Enumerable
            .Range(0, Threads)
            .Select(_ => new Thread(() =>
            {
                try
                {
                    var data = new byte[64];
                    var layout = new VertexLayout();
                    layout.Begin().Add(Attrib.Position, 4, AttribType.Float).End();
                    for (var i = 0; i < Iterations; i++)
                    {
                        var buffer = Bgfx.CreateHostBuffer(64);
                        var vertices = Bgfx.CreateVertexBuffer(data, layout);
                        var texture = Bgfx.CreateTexture2D(
                            4,
                            4,
                            false,
                            1,
                            TextureFormat.RGBA8,
                            TextureFlags.ReadBack | TextureFlags.BlitDst
                        );
                        Bgfx.Read(new TextureRegion { Handle = texture }, buffer);
                        while (!buffer.IsReady)
                        {
                            Thread.Yield();
                        }

                        Bgfx.Destroy(texture);
                        Bgfx.Destroy(vertices);
                        Bgfx.Destroy(buffer);
                    }
                }
                catch (Exception e)
                {
                    errors.Enqueue(e);
                }
            }))
            .ToList();

        workers.ForEach(t => t.Start());
        while (workers.Any(t => t.IsAlive))
        {
            Bgfx.Frame();
        }

        for (var i = 0; i < 3; i++)
        {
            Bgfx.Frame();
        }

        Assert.Empty(errors);
        var all = Enumerable
            .Range(0, limits.MaxHostBuffers)
            .Select(_ => Bgfx.CreateHostBuffer(16))
            .ToList();
        all.ForEach(Bgfx.Destroy);
    }

    [SkippableFact]
    public void ShutdownWaitsForACreateInsideItsFillOnAnotherThread()
    {
        var layout = new VertexLayout();
        layout.Begin().Add(Attrib.Position, 4, AttribType.Float).End();
        using var inFill = new ManualResetEventSlim();
        var filled = 0;
        Exception? error = null;
        var loader = new Thread(() =>
        {
            try
            {
                Bgfx.CreateVertexBuffer(
                    64,
                    (data, _) =>
                    {
                        inFill.Set();
                        while (IsInitialized())
                        {
                            Thread.Yield();
                        }

                        Thread.Sleep(50);
                        data.Clear();
                        Volatile.Write(ref filled, 1);
                    },
                    0,
                    layout
                );
            }
            catch (Exception e)
            {
                error = e;
            }
        });

        using (Noop.Start())
        {
            loader.Start();
            inFill.Wait();
        }

        Assert.Equal(1, Volatile.Read(ref filled));
        loader.Join();
        Assert.Null(error);
    }

    [SkippableFact]
    public void FrameWaitsForATransientFillOnAnotherThread()
    {
        using var session = Noop.Start();
        var layout = new VertexLayout();
        layout.Begin().Add(Attrib.Position, 4, AttribType.Float).End();
        using var inFill = new ManualResetEventSlim();
        var filled = 0;
        var worker = new Thread(() =>
        {
            Bgfx.AllocTransientVertexBuffer(out var buffer, 4, layout);
            buffer.Fill(
                (data, _) =>
                {
                    inFill.Set();
                    Thread.Sleep(200);
                    data.Clear();
                    Volatile.Write(ref filled, 1);
                },
                0
            );
        });

        worker.Start();
        inFill.Wait();
        Bgfx.Frame();

        Assert.Equal(1, Volatile.Read(ref filled));
        worker.Join();
    }

    [SkippableFact]
    public void FrameWaitsForAnEncoderWhoseThreadWaitsOnATransientAlloc()
    {
        using var session = Noop.Start();
        var layout = new VertexLayout();
        layout.Begin().Add(Attrib.Position, 4, AttribType.Float).End();
        using var began = new ManualResetEventSlim();
        using var allocated = new ManualResetEventSlim();
        var begun = false;
        var waited = false;
        var submitter = new Thread(() =>
        {
            try
            {
                begun = Bgfx.TryBegin(out var encoder, forceNewEncoder: true);
                began.Set();
                waited = begun && allocated.Wait(TimeSpan.FromSeconds(5));
                encoder.Dispose();
            }
            finally
            {
                began.Set();
            }
        });
        var producer = new Thread(() =>
        {
            Thread.Sleep(200);
            Bgfx.AllocTransientVertexBuffer(out _, 4, layout);
            allocated.Set();
        });

        submitter.Start();
        began.Wait();
        producer.Start();
        Bgfx.Frame();
        submitter.Join();
        producer.Join();

        Assert.True(begun);
        Assert.True(waited);
    }

    [SkippableFact]
    public void TryBeginThrowsWhileFrameWaitsForTheCallersOwnEncoder()
    {
        using var session = Noop.Start();
        using var began = new ManualResetEventSlim();
        Exception? thrown = null;
        var submitter = new Thread(() =>
        {
            Bgfx.TryBegin(out var encoder, forceNewEncoder: true);
            began.Set();
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (thrown is null && DateTime.UtcNow < deadline)
            {
                thrown = Record.Exception(() =>
                {
                    if (Bgfx.TryBegin(out var nested, forceNewEncoder: true))
                    {
                        nested.Dispose();
                    }
                });
                Thread.Sleep(10);
            }

            encoder.Dispose();
        });

        submitter.Start();
        began.Wait();
        Bgfx.Frame();
        submitter.Join();

        Assert.IsType<InvalidOperationException>(thrown);
    }

    [SkippableFact]
    public void FrameLetsAFillWaitOnAnotherThreadsTransientWrite()
    {
        using var session = Noop.Start();
        var layout = new VertexLayout();
        layout.Begin().Add(Attrib.Position, 4, AttribType.Float).End();
        using var inFill = new ManualResetEventSlim();
        using var helped = new ManualResetEventSlim();
        var waited = false;
        var filler = new Thread(() =>
        {
            Bgfx.AllocTransientVertexBuffer(out var buffer, 4, layout);
            buffer.Fill(
                (data, _) =>
                {
                    inFill.Set();
                    waited = helped.Wait(TimeSpan.FromSeconds(5));
                    data.Clear();
                },
                0
            );
        });
        var helper = new Thread(() =>
        {
            inFill.Wait();
            Thread.Sleep(200);
            Bgfx.AllocTransientVertexBuffer(out _, 4, layout);
            helped.Set();
        });

        filler.Start();
        helper.Start();
        inFill.Wait();
        Bgfx.Frame();
        filler.Join();
        helper.Join();

        Assert.True(waited);
    }

    [SkippableFact]
    public void FrameLetsAFillWaitOnAnotherThreadsEncoder()
    {
        using var session = Noop.Start();
        var layout = new VertexLayout();
        layout.Begin().Add(Attrib.Position, 4, AttribType.Float).End();
        using var inFill = new ManualResetEventSlim();
        using var began = new ManualResetEventSlim();
        var waited = false;
        var filler = new Thread(() =>
        {
            Bgfx.AllocTransientVertexBuffer(out var buffer, 4, layout);
            buffer.Fill(
                (data, _) =>
                {
                    inFill.Set();
                    waited = began.Wait(TimeSpan.FromSeconds(5));
                    data.Clear();
                },
                0
            );
        });
        var submitter = new Thread(() =>
        {
            inFill.Wait();
            Thread.Sleep(200);
            if (Bgfx.TryBegin(out var encoder, forceNewEncoder: true))
            {
                encoder.Dispose();
            }

            began.Set();
        });

        filler.Start();
        submitter.Start();
        inFill.Wait();
        Bgfx.Frame();
        filler.Join();
        submitter.Join();

        Assert.True(waited);
    }

    [SkippableFact]
    public void ViewUniformsFromManyThreadsKeepBgfxIntact()
    {
        using var session = Noop.Start();
        var uniform = Bgfx.CreateUniform("u_perView", UniformFreq.View, UniformType.Vec4);
        var workers = Enumerable
            .Range(0, 4)
            .Select(w => new Thread(() =>
            {
                for (var i = 0; i < 200_000; i++)
                {
                    Bgfx.SetViewUniform((ushort)(w + 1), uniform, new Vector4(i, w, 0, 1));
                }
            }))
            .ToList();

        workers.ForEach(t => t.Start());
        workers.ForEach(t => t.Join());
        Bgfx.Frame();
        Bgfx.Destroy(uniform);
    }

    [SkippableFact]
    public unsafe void ParallelJobRunsOnlyInsideItsOwnParallelForCall()
    {
        const int ParallelForSlot = 12;
        Skip.IfNot(Noop.NativePresent, "bgfx native library not staged next to the tests.");
        var callback = new RetainingParallelFor();
        var bgfxCallback = Callbacks.Install(callback);
        try
        {
            var parallelFor = (delegate* unmanaged[Cdecl]<void*, uint, uint, void*, void*, void>)
                (*(void***)bgfxCallback)[ParallelForSlot];
            var job = (void*)(delegate* unmanaged[Cdecl]<uint, uint, void*, void>)&CountJob;
            long first = 0;
            long second = 0;

            parallelFor(bgfxCallback, 8, 4, job, &first);
            var retained = callback.Retained!.Value;
            var afterReturn = Record.Exception(() => retained.Run(0, 8));
            parallelFor(bgfxCallback, 8, 4, job, &second);

            Assert.IsType<InvalidOperationException>(afterReturn);
            Assert.IsType<InvalidOperationException>(callback.StaleRun);
            Assert.Equal(8, first);
            Assert.Equal(8, second);
        }
        finally
        {
            Callbacks.Clear();
        }
    }

    [SkippableFact]
    public unsafe void InitInsideACallbackThrows()
    {
        const int ParallelForSlot = 12;
        Skip.IfNot(Noop.NativePresent, "bgfx native library not staged next to the tests.");
        var callback = new InitInParallelFor();
        var bgfxCallback = Callbacks.Install(callback);
        try
        {
            var parallelFor = (delegate* unmanaged[Cdecl]<void*, uint, uint, void*, void*, void>)
                (*(void***)bgfxCallback)[ParallelForSlot];
            var job = (void*)(delegate* unmanaged[Cdecl]<uint, uint, void*, void>)&CountJob;
            long ran = 0;

            parallelFor(bgfxCallback, 1, 1, job, &ran);

            Assert.IsType<InvalidOperationException>(callback.Thrown);
        }
        finally
        {
            Callbacks.Clear();
        }
    }

    [SkippableFact]
    public unsafe void ApiThreadCallInsideACallbackThrows()
    {
        const int ParallelForSlot = 12;
        var callback = new TouchInParallelFor();
        using var session = Noop.Start(callback);
        var bgfxCallback = Callbacks.Install(callback);
        var parallelFor = (delegate* unmanaged[Cdecl]<void*, uint, uint, void*, void*, void>)
            (*(void***)bgfxCallback)[ParallelForSlot];
        var job = (void*)(delegate* unmanaged[Cdecl]<uint, uint, void*, void>)&CountJob;
        long ran = 0;

        parallelFor(bgfxCallback, 1, 1, job, &ran);

        Assert.IsType<InvalidOperationException>(callback.Thrown);
    }

    [SkippableFact]
    public void RenderFrameAfterInitThrowsWhileBgfxRendersOnItsOwnThread()
    {
        using var session = Noop.Start();

        Assert.Throws<InvalidOperationException>(() => Bgfx.RenderFrame(0));
    }

    [SkippableFact]
    public void LockTakingCallsThrowOnASeparateRenderThread()
    {
        using var session = Noop.Start();
        Exception? thrown = null;
        var renderThread = new Thread(() =>
        {
            Threads.LatchRenderThread(RenderFrame.NoContext);
            try
            {
                thrown = Record.Exception(() => Bgfx.SetViewRect(0, 0, 0, 16, 16));
            }
            finally
            {
                Threads.ReleaseRenderThread();
            }
        });

        renderThread.Start();
        renderThread.Join();

        Assert.IsType<InvalidOperationException>(thrown);
    }

    [Fact]
    public void RenderThreadLatchFollowsTheLastCallerBeforeInit()
    {
        using var firstLatched = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var first = new Thread(() =>
        {
            Threads.LatchRenderThread(RenderFrame.NoContext);
            firstLatched.Set();
            release.Wait();
            Threads.ReleaseRenderThread();
        });
        var latched = false;
        var second = new Thread(() =>
        {
            Threads.LatchRenderThread(RenderFrame.NoContext);
            latched = Threads.IsSeparateRenderThread;
            Threads.ReleaseRenderThread();
        });

        first.Start();
        firstLatched.Wait();
        second.Start();
        second.Join();
        release.Set();
        first.Join();

        Assert.True(latched);
    }

    [SkippableFact]
    public unsafe void ParallelJobRefusesARangeThatOverlapsOneAlreadyRun()
    {
        const int ParallelForSlot = 12;
        Skip.IfNot(Noop.NativePresent, "bgfx native library not staged next to the tests.");
        var callback = new OverlappingParallelFor();
        var bgfxCallback = Callbacks.Install(callback);
        try
        {
            var parallelFor = (delegate* unmanaged[Cdecl]<void*, uint, uint, void*, void*, void>)
                (*(void***)bgfxCallback)[ParallelForSlot];
            var job = (void*)(delegate* unmanaged[Cdecl]<uint, uint, void*, void>)&CountJob;
            long ran = 0;

            parallelFor(bgfxCallback, 8, 4, job, &ran);

            Assert.IsType<InvalidOperationException>(callback.Overlap);
            Assert.Equal(8, ran);
        }
        finally
        {
            Callbacks.Clear();
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe void CountJob(uint begin, uint end, void* ran) =>
        *(long*)ran += end - begin;

    private sealed class TouchInParallelFor : BgfxCallback
    {
        public Exception? Thrown;

        public override bool HandlesParallelFor => true;

        public override void ParallelFor(uint count, uint grain, ParallelJob job)
        {
            Thrown = Record.Exception(() => Bgfx.Touch(0));
            job.Run(0, count);
        }
    }

    private sealed class InitInParallelFor : BgfxCallback
    {
        public Exception? Thrown;

        public override bool HandlesParallelFor => true;

        public override void ParallelFor(uint count, uint grain, ParallelJob job)
        {
            Thrown = Record.Exception(() => Bgfx.Init(new Init { Type = RendererType.Noop }));
            job.Run(0, count);
        }
    }

    private sealed class OverlappingParallelFor : BgfxCallback
    {
        public Exception? Overlap;

        public override bool HandlesParallelFor => true;

        public override void ParallelFor(uint count, uint grain, ParallelJob job)
        {
            job.Run(0, count / 2);
            Overlap = Record.Exception(() => job.Run(0, count / 2));
            if (Overlap is not null)
            {
                job.Run(count / 2, count);
            }
        }
    }

    private sealed class RetainingParallelFor : BgfxCallback
    {
        public ParallelJob? Retained;
        public Exception? StaleRun;

        public override bool HandlesParallelFor => true;

        public override void ParallelFor(uint count, uint grain, ParallelJob job)
        {
            if (Retained is { } stale)
            {
                StaleRun = Record.Exception(() => stale.Run(0, count));
                return;
            }

            Retained = job;
            job.Run(0, count);
        }
    }

    private static bool IsInitialized()
    {
        try
        {
            Bgfx.GetRendererType();
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}
