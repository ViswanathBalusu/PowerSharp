// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster.Clipping;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Surfaces;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Raster.Layers;

/// <summary>
/// The layers of a render: <c>PushLayer</c> sizes and rents the layer surface and redirects drawing to it, <c>PopLayer</c> composites the
/// layer onto its parent within the clip and returns the surface (spec 25 section 6.6, FR-RAS-200, FR-RAS-206, FR-RAS-207, RR-RAS-004,
/// T25.05.01).
/// </summary>
/// <remarks>
/// <para>
/// <b>Device space of a layer.</b> A layer surface covers the device rectangle of <see cref="LayerAllocation.Bounds"/> and is drawn into
/// in its own device space: <see cref="RasterState.RedirectToLayer"/> shifts the transform and the clip bounds so that its pixel (0, 0)
/// is the origin, and the clip stack starts again with the surface as its box (<see cref="ClipStack.EnterLayer"/>), so every handler
/// keeps drawing in the pixels of the surface that <see cref="RasterState.Target"/> names and needs no layer offset. The rectangle of a
/// layer is always in the device space of its parent, which is the page for a top-level layer.
/// </para>
/// <para>
/// <b>Clips.</b> The clips that were open when the layer was pushed are in the space of the parent and do not apply inside the layer; they
/// cut the layer when it is composited (the content that the clip would have removed lies outside the layer's rectangle, or is removed by
/// the composite, which gives the same pixels for the source-over composite that this task implements). The clip of the layer itself
/// (<see cref="LayerParams.ClipPathId"/>) is opened on the parent's clip stack before the layer is sized, so the layer is no larger than
/// its bounds, and it closes after the composite: <b>around</b> the group, not inside it.
/// </para>
/// <para>
/// <b>Lifecycle.</b> A layer is one of four things: <i>pass-through</i> when it is not isolated and has opacity 1, the blend mode
/// <c>Normal</c>, no soft mask and no effect (<see cref="GroupCompositor.IsPassThrough"/>, FR-RAS-201, T25.05.02: it rents no surface, its
/// content draws straight into the parent and its clip stays open around that content as a pushed clip); <i>skipped</i> when its
/// rectangle is empty (FR-RAS-207: its commands draw nothing, its scopes are balanced as always); <i>flattened</i> when a limit was
/// reached (<c>PS2502</c>: it draws into its parent with its opacity folded into <see cref="DirectOpacity"/>, which the drawing handlers
/// multiply into each command, and without effects, mask or blend mode); and otherwise a layer with a surface of its own, which starts
/// transparent when it is isolated and with its backdrop when it is not (<see cref="GroupCompositor.InitializeBackdrop"/>), and which
/// <c>PopLayer</c> composites (<see cref="LayerCompositor"/>) and returns to the pool. Every frame is released by <c>PopLayer</c>, and what
/// a failure leaves open is released by <see cref="Reset"/> when the page ends.
/// </para>
/// <para>
/// A stack belongs to one render on one thread.
/// </para>
/// </remarks>
internal sealed class LayerStack
{
    private const int InitialCapacity = 8;

    private readonly LayerSurfaceAllocator _allocator;
    private Frame[]? _frames;
    private int _count;
    private byte _directOpacity = 255;

    /// <summary>Initializes a stack without layers.</summary>
    /// <param name="allocator">The allocator of the render that the stack draws a part of, or <see langword="null"/> for one of its own.</param>
    internal LayerStack(LayerSurfaceAllocator? allocator = null)
    {
        _allocator = allocator ?? new LayerSurfaceAllocator();
    }

    /// <summary>Gets the allocator, which counts the layer pixels of the render.</summary>
    internal LayerSurfaceAllocator Allocator => _allocator;

    /// <summary>Gets the number of layers that are open.</summary>
    internal int Depth => _count;

    /// <summary>Gets the number of pixels of the layer surfaces that are live.</summary>
    internal long LivePixels => _allocator.LivePixels;

    /// <summary>
    /// Gets the opacity, from 0 to 255, that every drawing command multiplies into its colour because it is drawn inside a layer that was
    /// flattened into its parent (FR-RAS-023); 255 outside such layers.
    /// </summary>
    internal byte DirectOpacity => _directOpacity;

    /// <summary>Gets the number of layers that were skipped because their rectangle was empty (a test hook; it has no effect on the output).</summary>
    internal long SkippedLayers { get; private set; }

    /// <summary>Gets the number of layers that were flattened into their parent because of a limit.</summary>
    internal long FlattenedLayers { get; private set; }

    /// <summary>Gets the number of layers that were drawn on a surface of their own and composited.</summary>
    internal long CompositedLayers { get; private set; }

    /// <summary>Gets the number of layers whose content was drawn straight into their parent because they are pass-through (T25.05.02).</summary>
    internal long PassThroughLayers { get; private set; }

    /// <summary>
    /// Gives the 8-bit opacity factor of a layer: round(opacity × 255), half up (spec 25 section 6.4, T25.05.01).
    /// </summary>
    /// <param name="opacity">The opacity in [0, 1].</param>
    /// <returns>The factor from 0 to 255.</returns>
    internal static byte OpacityFactor(float opacity)
    {
        double scaled = Math.Floor((Math.Clamp((double)opacity, 0.0, 1.0) * 255.0) + 0.5);
        return (byte)scaled;
    }

    /// <summary>
    /// Multiplies the flattened-layer opacity into the source of a drawing command: <c>div255(channel × factor)</c> on every premultiplied
    /// channel of a constant colour, and a shader whose pixels are scaled the same way. Returns the source as it is when no layer was
    /// flattened.
    /// </summary>
    /// <param name="source">The source of the command.</param>
    /// <param name="kernels">The kernels that scale the pixels of a shader.</param>
    /// <returns>The source that is composited.</returns>
    internal SpanSource ApplyDirectOpacity(in SpanSource source, SimdKernelSet kernels)
    {
        byte factor = _directOpacity;
        if (factor == 255)
        {
            return source;
        }

        if (source.Shader is { } shader)
        {
            return SpanSource.FromShader(new OpacityShader(shader, factor, kernels));
        }

        return SpanSource.Solid(
            Div255.Multiply(source.Red, factor),
            Div255.Multiply(source.Green, factor),
            Div255.Multiply(source.Blue, factor),
            Div255.Multiply(source.Alpha, factor));
    }

    /// <summary>
    /// Opens a layer: opens its clip, sizes it, and then skips it, flattens it into its parent or rents its surface and redirects drawing
    /// to it. The executor calls this after it pushed the state of the layer, and always calls <see cref="Pop"/> for it.
    /// </summary>
    /// <param name="context">The context of the render, with the state of the new layer scope.</param>
    /// <param name="layer">The parameters of the layer.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    /// <exception cref="OverflowException">The size arithmetic overflowed; the layer is skipped and the executor reports <c>PS2502</c>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The layer surface does not fit in the memory budget.</exception>
    internal void Push(RenderContext context, LayerParams layer)
    {
        ArgumentNullException.ThrowIfNull(context);
        int index = Append(context, in layer);
        try
        {
            Open(context, index, in layer);
        }
        catch (OverflowException)
        {
            // Whatever was half done, the content of the layer draws nothing and its pop is balanced.
            SkipContent(context, index);
            throw;
        }
    }

    /// <summary>
    /// Closes the innermost layer: composites its surface onto its parent within the clip, with the effects, soft mask, opacity and blend
    /// mode of its parameters, closes its clip and returns its surface. Does nothing when no layer is open.
    /// </summary>
    /// <param name="context">The context of the render, with the state of the layer scope that closes.</param>
    /// <param name="executor">The executor that draws the sub-list of a soft mask; a plain <see cref="CommandExecutor"/> when <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled while the layer was composited.</exception>
    internal void Pop(RenderContext context, CommandExecutor? executor = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (_count == 0)
        {
            return;
        }

        Frame frame = _frames![--_count];
        _frames[_count] = default;
        try
        {
            if (frame.ClipEntered)
            {
                context.Clips.ExitLayer(frame.SavedClip);
            }

            if (frame.Allocation is { Placement: LayerPlacement.Surface } allocation && frame.Parent is { } parent)
            {
                if (context.Clips.TryResolve(context, out ClipView clip))
                {
                    byte opacity = Div255.Multiply(OpacityFactor(frame.Layer.Opacity), frame.OuterDirectOpacity);
                    LayerCompositor.Composite(
                        context,
                        executor ?? new CommandExecutor(),
                        this,
                        in frame.Layer,
                        allocation,
                        parent,
                        frame.Backdrop,
                        opacity,
                        in clip);
                }

                CompositedLayers++;
            }
        }
        finally
        {
            _directOpacity = frame.OuterDirectOpacity;
            context.Clips.PopTo(frame.ClipDepth);
            frame.Allocation?.Dispose();
        }
    }

    /// <summary>Releases every layer that is still open (after a failure or a cancellation) and returns their surfaces. The stack can be used again.</summary>
    internal void Reset()
    {
        if (_frames is not null)
        {
            for (int i = 0; i < _count; i++)
            {
                _frames[i].Allocation?.Dispose();
            }

            ArrayPool<Frame>.Shared.Return(_frames, clearArray: true);
            _frames = null;
        }

        _count = 0;
        _directOpacity = 255;
    }

    /// <summary>
    /// Gives the alpha of the backdrop that a blend function sees on a run of pixels of a surface: the alpha of the surface, united
    /// (a + div255(b × (255 − a))) with the alpha under it while the surface is that of a non-isolated layer, whose alpha channel holds
    /// the group alpha alone (<see cref="GroupCompositor"/>).
    /// </summary>
    /// <param name="surface">The surface that is composited onto.</param>
    /// <param name="x">The first column of the run in <paramref name="surface"/>.</param>
    /// <param name="y">The row in <paramref name="surface"/>.</param>
    /// <param name="alpha">Receives one alpha per pixel of the run; its length is the length of the run.</param>
    /// <exception cref="ArgumentNullException"><paramref name="surface"/> is <see langword="null"/>.</exception>
    internal void BackdropAlpha(Surface surface, int x, int y, Span<byte> alpha)
    {
        ArgumentNullException.ThrowIfNull(surface);
        Surface current = surface;
        int column = x;
        int row = y;
        ReadOnlySpan<byte> pixels = current.GetPixels(column, row, alpha.Length);
        for (int i = 0; i < alpha.Length; i++)
        {
            alpha[i] = pixels[(i * Surface.BytesPerPixel) + 3];
        }

        while (TryFindBackdrop(current, out Surface? parent, out LayerRect bounds))
        {
            column += bounds.Left;
            row += bounds.Top;
            current = parent;
            pixels = current.GetPixels(column, row, alpha.Length);
            for (int i = 0; i < alpha.Length; i++)
            {
                int a = alpha[i];
                alpha[i] = (byte)(a + Div255.Divide(pixels[(i * Surface.BytesPerPixel) + 3] * (255 - a)));
            }
        }
    }

    // Finds the open non-isolated layer whose surface is `surface`, and the surface and rectangle of its backdrop.
    internal bool TryFindBackdrop(Surface surface, [NotNullWhen(true)] out Surface? parent, out LayerRect bounds)
    {
        for (int i = _count - 1; i >= 0; i--)
        {
            ref Frame frame = ref _frames![i];
            if (frame.Backdrop && frame.Parent is { } owner && frame.Allocation is { Surface: { } layer } allocation && ReferenceEquals(layer, surface))
            {
                parent = owner;
                bounds = allocation.Bounds;
                return true;
            }
        }

        parent = null;
        bounds = default;
        return false;
    }

    private int Append(RenderContext context, in LayerParams layer)
    {
        if (_frames is null)
        {
            _frames = ArrayPool<Frame>.Shared.Rent(InitialCapacity);
        }
        else if (_count == _frames.Length)
        {
            Frame[] larger = ArrayPool<Frame>.Shared.Rent(checked(_frames.Length * 2));
            Array.Copy(_frames, larger, _count);
            ArrayPool<Frame>.Shared.Return(_frames, clearArray: true);
            _frames = larger;
        }

        _frames[_count] = new Frame
        {
            Layer = layer,
            Parent = context.State.Target,
            OuterDirectOpacity = _directOpacity,
            ClipDepth = context.Clips.Depth,
        };
        return _count++;
    }

    private void Open(RenderContext context, int index, in LayerParams layer)
    {
        RasterState state = context.State;
        bool passThrough = GroupCompositor.IsPassThrough(in layer);

        // The clip around the group goes on the clip stack of the parent first, so that the rectangle of the layer is cut by its bounds.
        if (layer.ClipPathId is { } clipId)
        {
            Path? path = null;
            if (context.Page is { } page && !state.IsClipEmpty && page.Resources.Paths.TryGet(clipId, out path) && path is not null)
            {
                state.NarrowClip(HandlerGuards.ClipDeviceBounds(context, path, Opcode.PushLayer));
            }
            else
            {
                path = null;
                state.NarrowClip(default);
            }

            context.Clips.PushLayerClip(context, path);
        }

        Surface parent = state.Target;
        if (passThrough)
        {
            // The content draws into the parent, within the clip of the layer that stays open on the parent's stack (FR-RAS-201).
            LayerRect reach = LayerSurfaceAllocator.DeviceBounds(context, layer.Bounds, LayerRect.OfPage(parent));
            if (reach.IsEmpty)
            {
                SkipContent(context, index);
                return;
            }

            PassThroughLayers++;
            state.NarrowClip(new RectangleF(reach.Left, reach.Top, reach.Width, reach.Height));
            return;
        }

        LayerAllocation allocation = _allocator.Allocate(context, layer, LayerRect.OfPage(parent), parent.Window);
        _frames![index].Allocation = allocation;
        LayerRect bounds = allocation.Bounds;
        switch (allocation.Placement)
        {
            case LayerPlacement.Surface:
                {
                    Surface surface = allocation.Surface!;
                    ref Frame frame = ref _frames[index];
                    if (!layer.Isolated)
                    {
                        // A non-isolated layer sees what lies under it (FR-RAS-201); PopLayer removes it again.
                        GroupCompositor.InitializeBackdrop(surface, parent, bounds);
                        frame.Backdrop = true;
                    }

                    frame.SavedClip = context.Clips.EnterLayer(new RectClip(0, 0, surface.Width, surface.Height), RectClip.Of(surface.Window));
                    frame.ClipEntered = true;
                    state.RedirectToLayer(surface, bounds.Left, bounds.Top);

                    // The opacity of flattened layers around this one applies when this layer is composited, not to its content.
                    _directOpacity = 255;
                    break;
                }

            case LayerPlacement.Direct:
                {
                    FlattenedLayers++;
                    _directOpacity = Div255.Multiply(_directOpacity, OpacityFactor(layer.Opacity));
                    state.NarrowClip(new RectangleF(bounds.Left, bounds.Top, bounds.Width, bounds.Height));
                    break;
                }

            default:
                SkipContent(context, index);
                break;
        }
    }

    // Makes the content of a layer draw nothing: its clips are empty, its clip bounds are empty, and it composites nothing.
    private void SkipContent(RenderContext context, int index)
    {
        ref Frame frame = ref _frames![index];
        if (!frame.ClipEntered)
        {
            frame.SavedClip = context.Clips.EnterLayer(RectClip.Empty);
            frame.ClipEntered = true;
        }

        context.State.NarrowClip(default);
        frame.Allocation?.Dispose();
        frame.Allocation = null;
        SkippedLayers++;
    }

    // One open layer.
    private struct Frame
    {
        // The parameters of the layer.
        internal LayerParams Layer;

        // The surface that the layer composites onto.
        internal Surface? Parent;

        // The surface of the layer or the decision to flatten it; null for a skipped layer.
        internal LayerAllocation? Allocation;

        // The clips of the parent that the layer hid, restored by PopLayer, when ClipEntered.
        internal ClipFrame SavedClip;
        internal bool ClipEntered;

        // The number of clips that were open on the parent before the layer's own clip: PopLayer closes down to it.
        internal int ClipDepth;

        // The DirectOpacity that was current before the layer.
        internal byte OuterDirectOpacity;

        // The surface is that of a non-isolated layer: it started with the backdrop and holds the group alpha in its alpha channel.
        internal bool Backdrop;
    }

    // Scales the pixels of a shader by an 8-bit opacity: the colours of a flattened layer under a shader paint.
    private sealed class OpacityShader(ISpanShader inner, byte opacity, SimdKernelSet kernels) : ISpanShader
    {
        public bool IsOpaque => inner.IsOpaque && opacity == 255;

        public void Shade(int x, int y, Span<byte> destination)
        {
            inner.Shade(x, y, destination);
            SpanKernels.Multiply(kernels, destination[..(destination.Length & ~3)], opacity);
        }
    }
}
