// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives.Threading;
using PowerSharp.Rendering.Native.Interop;

namespace PowerSharp.Rendering.Native.Rendering;

/// <summary>Creates and destroys the contexts of the core.</summary>
internal interface INativeContextStore
{
    PsStatus CreateContext(PsContextOptions options, out nint context);

    void DestroyContext(nint context);
}

/// <summary>A context of the core, used by one thread at a time. <see cref="ContextPool"/> makes and destroys it.</summary>
internal sealed class NativeContext(nint handle, float maxEffectRadiusPixels, bool isPooled)
{
    /// <summary>Gets the handle for the functions of the table.</summary>
    internal nint Handle { get; } = handle;

    /// <summary>Gets the effect-radius limit the context was made with, in pixels.</summary>
    internal float MaxEffectRadiusPixels { get; } = maxEffectRadiusPixels;

    /// <summary>Gets a value that tells whether the context stays with its thread after a render.</summary>
    internal bool IsPooled { get; } = isPooled;

    // The two flags are read and written under the lock of the pool.
    internal bool InUse { get; set; }

    internal bool IsDestroyed { get; set; }
}

/// <summary>
/// The contexts of a backend, one for each thread that renders (spec 26 FR-NAT-031, T26.04.07). When the platform has no threads, or
/// <see cref="ParallelismPolicy.ForceSequentialSwitchName"/> is set, each render has a context of its own instead.
/// </summary>
/// <remarks>
/// A render that starts inside another one on the same thread, because an image of a page is itself drawn by the core, also has a context of
/// its own: the context of the thread is busy. Every context is destroyed exactly once, by <see cref="Dispose"/> or at the exit of the process,
/// and one that is in use then, when its render ends.
/// </remarks>
internal sealed class ContextPool : IDisposable
{
    private readonly INativeContextStore _store;
    private readonly Func<float, PsContextOptions> _options;
    private readonly ThreadLocal<Slot> _slots = new(static () => new Slot(), trackAllValues: true);
    private readonly Lock _gate = new();
    private bool _disposed;

    /// <summary>Initializes an empty pool.</summary>
    /// <param name="store">What makes the contexts.</param>
    /// <param name="options">The options of a context for an effect-radius limit in pixels.</param>
    internal ContextPool(INativeContextStore store, Func<float, PsContextOptions> options)
    {
        _store = store;
        _options = options;
        AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
    }

    /// <summary>
    /// Gets a context for one render. The caller gives it back to <see cref="Return"/> on the same thread.
    /// </summary>
    /// <param name="maxEffectRadiusPixels">The effect-radius limit of the render. A context with another limit is replaced.</param>
    /// <param name="context">The context, or <see langword="null"/>.</param>
    /// <returns>
    /// The status of the creation. <see langword="null"/> when the creation failed on this thread before, which was reported then.
    /// </returns>
    /// <exception cref="ObjectDisposedException">The pool was disposed.</exception>
    internal PsStatus? Rent(float maxEffectRadiusPixels, out NativeContext? context)
    {
        context = null;
        bool isPooled = ParallelismPolicy.IsParallelismSupported;
        Slot slot;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            slot = _slots.Value!;
            if (slot.HasFailed)
            {
                return null;
            }

            if (slot.Context is { } own)
            {
                if (own.InUse)
                {
                    isPooled = false;
                }
                else if (isPooled && BitConverter.SingleToInt32Bits(own.MaxEffectRadiusPixels) == BitConverter.SingleToInt32Bits(maxEffectRadiusPixels))
                {
                    own.InUse = true;
                    context = own;
                    return PsStatus.Ok;
                }
                else
                {
                    slot.Context = null;
                    Destroy(own);
                }
            }
        }

        PsContextOptions options = _options(maxEffectRadiusPixels);
        if (!ParallelismPolicy.IsParallelismSupported)
        {
            options.MaxThreads = 1;
        }

        options.SimdOverride = ForcedSimd.Current;
        PsStatus status = _store.CreateContext(options, out nint handle);
        lock (_gate)
        {
            if (status != PsStatus.Ok)
            {
                slot.HasFailed = true;
                return status;
            }

            // A pool that was disposed meanwhile destroys the context when the render returns it.
            context = new NativeContext(handle, maxEffectRadiusPixels, isPooled && !_disposed) { InUse = true };
            if (context.IsPooled)
            {
                slot.Context = context;
            }

            return PsStatus.Ok;
        }
    }

    /// <summary>Gives a context back after its render.</summary>
    /// <param name="context">A context of <see cref="Rent"/>.</param>
    internal void Return(NativeContext context)
    {
        lock (_gate)
        {
            context.InUse = false;
            if (_disposed || !context.IsPooled)
            {
                Destroy(context);
            }
        }
    }

    /// <summary>Destroys the contexts that no render uses; the others are destroyed when their render returns them.</summary>
    public void Dispose()
    {
        AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            foreach (Slot slot in _slots.Values)
            {
                if (slot.Context is { InUse: false } idle)
                {
                    Destroy(idle);
                }

                slot.Context = null;
            }

            _slots.Dispose();
        }
    }

    private void OnProcessExit(object? sender, EventArgs e)
    {
        Dispose();
    }

    // Under the lock.
    private void Destroy(NativeContext context)
    {
        if (!context.IsDestroyed)
        {
            context.IsDestroyed = true;
            _store.DestroyContext(context.Handle);
        }
    }

    private sealed class Slot
    {
        internal NativeContext? Context { get; set; }

        internal bool HasFailed { get; set; }
    }
}
