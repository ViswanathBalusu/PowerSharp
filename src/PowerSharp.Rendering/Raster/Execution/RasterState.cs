// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Numerics;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Execution;

/// <summary>
/// The drawing state of one render: the current transform, the device bounds of the current clip, the surface that drawing goes to, the
/// innermost layer and element annotation, and the stack of entries that the scoped commands and <c>DrawList</c> push and pop (spec 25
/// section 3.2, FR-RAS-002, FR-RAS-003).
/// </summary>
/// <remarks>
/// <para>
/// Transforms follow the row-vector convention of spec 03 section 3 (<c>p' = p × M</c>): pushing a matrix pre-multiplies it onto the current
/// transform, so <c>current' = M × current</c> and the pushed matrix applies to a point first. The product is computed in double precision in a
/// fixed order (<see cref="PaintSpace.Compose"/>), so it is the same on every platform (RR-RAS-012).
/// </para>
/// <para>
/// The clip is tracked here as conservative device-space bounds: the intersection of the transformed bounds of every clip path with the
/// page surface. The coverage of the clip (rectangles and masks) is kept by the clip handlers (T25.01.07), which use these bounds to size
/// their masks. A clip whose shape has no known bounds (glyph clips, whose runs are measured by their own handler) keeps the bounds of the
/// clip around it, which is still conservative.
/// </para>
/// <para>
/// Every push saves what it changes in its stack entry and every pop restores it exactly, so the state after a balanced scope is the state
/// before it. A <c>DrawList</c> is a scope too: it pre-multiplies its matrix and inherits the clip and the layer. The stack array is rented
/// from <see cref="ArrayPool{T}.Shared"/> on the first push and returned, cleared, by <see cref="Reset"/>, so that no layer parameters,
/// surfaces or element references stay reachable after a page.
/// </para>
/// </remarks>
internal sealed class RasterState
{
    private readonly Matrix3x2 _baseTransform;
    private readonly RectangleF _baseClip;
    private readonly Surface _baseTarget;
    private readonly int _baseSubListDepth;

    private Entry[]? _entries;
    private int _count;

    /// <summary>Initializes the state of a page.</summary>
    /// <param name="transform">The device transform that the page starts with.</param>
    /// <param name="clipBounds">The device bounds of the page surface, which is the clip before any <c>PushClip</c>.</param>
    /// <param name="target">The page surface.</param>
    /// <param name="subListDepth">The sub-lists that are being drawn around the first command.</param>
    internal RasterState(Matrix3x2 transform, RectangleF clipBounds, Surface target, int subListDepth = 0)
    {
        _baseTransform = transform;
        _baseClip = clipBounds;
        _baseTarget = target;
        _baseSubListDepth = subListDepth;
        SubListDepth = subListDepth;
        Transform = transform;
        ClipBounds = clipBounds;
        Target = target;
    }

    /// <summary>The kinds of stack entries.</summary>
    internal enum EntryKind : byte
    {
        /// <summary>A <c>PushTransform</c> scope.</summary>
        Transform,

        /// <summary>A <c>PushClip</c> or <c>PushClipGlyphs</c> scope.</summary>
        Clip,

        /// <summary>A <c>PushLayer</c> scope.</summary>
        Layer,

        /// <summary>A sub-list drawn by <c>DrawList</c>.</summary>
        SubList,

        /// <summary>A <c>BeginElement</c> annotation.</summary>
        Element,
    }

    /// <summary>Gets the transform from the current space to device space.</summary>
    internal Matrix3x2 Transform { get; private set; }

    /// <summary>
    /// Gets the conservative device-space bounds of the current clip, within the page surface. Empty (<see cref="RectangleF.IsEmpty"/>) when
    /// the clip excludes everything.
    /// </summary>
    internal RectangleF ClipBounds { get; private set; }

    /// <summary>Gets a value that tells whether the current clip excludes every pixel, so that drawing can be skipped.</summary>
    internal bool IsClipEmpty => ClipBounds.IsEmpty;

    /// <summary>
    /// Gets or sets the surface that drawing goes to: the page surface, or the surface of the innermost layer once its handler has redirected
    /// drawing. A layer entry saves it on push and restores it on pop.
    /// </summary>
    internal Surface Target { get; set; }

    /// <summary>Gets the parameters of the innermost layer, or <see langword="null"/> outside every layer.</summary>
    internal LayerParams? Layer { get; private set; }

    /// <summary>Gets the surface that the innermost layer composites onto when it is popped, or <see langword="null"/> outside every layer.</summary>
    internal Surface? LayerParent { get; private set; }

    /// <summary>Gets the canonical element ref of the innermost element annotation, or <see langword="null"/>; diagnostics carry it.</summary>
    internal string? ElementRef { get; private set; }

    /// <summary>Gets the number of open clip scopes.</summary>
    internal int ClipDepth { get; private set; }

    /// <summary>Gets the number of open layer scopes.</summary>
    internal int LayerDepth { get; private set; }

    /// <summary>Gets the number of sub-lists being drawn inside each other: 0 for the commands of the page, 1 inside a sub-list it draws.</summary>
    internal int SubListDepth { get; private set; }

    /// <summary>Gets the number of entries on the stack.</summary>
    internal int Depth => _count;

    /// <summary>Gets a value that tells whether the state is the one the page started with and the stack is empty.</summary>
    internal bool IsAtBase => _count == 0 && Transform == _baseTransform && ClipBounds == _baseClip && ReferenceEquals(Target, _baseTarget);

    /// <summary>Pre-multiplies a matrix onto the current transform (<c>PushTransform</c>).</summary>
    /// <param name="matrix">The matrix, which applies to a point before the current transform.</param>
    internal void PushTransform(Matrix3x2 matrix)
    {
        PushEntry(EntryKind.Transform);
        Transform = PaintSpace.Compose(matrix, Transform);
    }

    /// <summary>Restores the transform of the matching <see cref="PushTransform"/>.</summary>
    /// <exception cref="InvalidOperationException">The innermost entry is not a transform scope.</exception>
    internal void PopTransform()
    {
        PopEntry(EntryKind.Transform);
    }

    /// <summary>Intersects the clip bounds with the device bounds of a clip shape (<c>PushClip</c>, <c>PushClipGlyphs</c>).</summary>
    /// <param name="deviceBounds">
    /// The device-space bounds of the clip shape, or <see langword="null"/> when they are not known; bounds that are not finite are treated as
    /// unknown. Unknown bounds keep the clip bounds as they are, which stays conservative.
    /// </param>
    internal void PushClip(RectangleF? deviceBounds)
    {
        PushEntry(EntryKind.Clip);
        ClipDepth++;
        if (deviceBounds is { IsFinite: true } bounds && !ClipBounds.IsEmpty)
        {
            ClipBounds = RectangleF.Intersect(ClipBounds, bounds) ?? default;
        }
    }

    /// <summary>
    /// Cuts the clip bounds of the innermost clip scope to the device bounds of its shape, once the shape is known: a glyph clip pushes its
    /// scope with unknown bounds and measures the outlines of its run afterwards. The matching <see cref="PopClip"/> restores the bounds
    /// of the scope that was current before the push.
    /// </summary>
    /// <param name="deviceBounds">The device-space bounds of the clip shape; empty bounds or bounds that are not finite leave no pixel.</param>
    internal void NarrowClip(RectangleF deviceBounds)
    {
        ClipBounds = deviceBounds.IsFinite && !ClipBounds.IsEmpty ? RectangleF.Intersect(ClipBounds, deviceBounds) ?? default : default;
    }

    /// <summary>Restores the clip of the matching <see cref="PushClip"/>.</summary>
    /// <exception cref="InvalidOperationException">The innermost entry is not a clip scope.</exception>
    internal void PopClip()
    {
        PopEntry(EntryKind.Clip);
    }

    /// <summary>Opens a layer (<c>PushLayer</c>). Drawing still goes to <see cref="Target"/> until the layer handler redirects it.</summary>
    /// <param name="parameters">The parameters of the layer.</param>
    internal void PushLayer(LayerParams parameters)
    {
        PushEntry(EntryKind.Layer);
        LayerDepth++;
        Layer = parameters;
        LayerParent = Target;
    }

    /// <summary>Closes the layer of the matching <see cref="PushLayer"/> and restores the surface, layer and parent that were current before it.</summary>
    /// <exception cref="InvalidOperationException">The innermost entry is not a layer scope.</exception>
    internal void PopLayer()
    {
        PopEntry(EntryKind.Layer);
    }

    /// <summary>
    /// Redirects drawing to the surface of the layer that was just opened (<see cref="PushLayer"/>) and moves device space with it: the
    /// surface covers the parent's pixels from (<paramref name="originX"/>, <paramref name="originY"/>) on, so the transform and the clip
    /// bounds are shifted to make that pixel the origin and every handler keeps drawing in the device space of the surface it writes to.
    /// The matching <see cref="PopLayer"/> restores the transform, the clip bounds and the target exactly (T25.05.01).
    /// </summary>
    /// <param name="surface">The surface of the layer.</param>
    /// <param name="originX">The column, in the device space of the parent, that is column 0 of <paramref name="surface"/>.</param>
    /// <param name="originY">The row, in the device space of the parent, that is row 0 of <paramref name="surface"/>.</param>
    internal void RedirectToLayer(Surface surface, int originX, int originY)
    {
        ArgumentNullException.ThrowIfNull(surface);
        Target = surface;
        Transform = PaintSpace.Compose(Transform, Matrix3x2.CreateTranslation(-originX, -originY));
        RectangleF local = ClipBounds.IsEmpty ? default : ClipBounds.Offset(-originX, -originY);
        ClipBounds = RectangleF.Intersect(local, new RectangleF(0f, 0f, surface.Width, surface.Height)) ?? default;
    }

    /// <summary>
    /// Redirects drawing to the surface of a soft mask that covers other pixels than the layer, such as those that an effect added around
    /// it: the transform moves by the corner and the clip bounds are the whole surface.
    /// </summary>
    /// <param name="surface">The surface of the mask.</param>
    /// <param name="originX">The column of the current target that is column 0 of <paramref name="surface"/>.</param>
    /// <param name="originY">The row of the current target that is row 0 of <paramref name="surface"/>.</param>
    internal void RedirectToMask(Surface surface, int originX, int originY)
    {
        ArgumentNullException.ThrowIfNull(surface);
        Target = surface;
        Transform = PaintSpace.Compose(Transform, Matrix3x2.CreateTranslation(-originX, -originY));
        ClipBounds = new RectangleF(0f, 0f, surface.Width, surface.Height);
    }

    /// <summary>Enters a sub-list drawn by <c>DrawList</c>: pre-multiplies its matrix and keeps the clip and the layer.</summary>
    /// <param name="matrix">The matrix of the <c>DrawList</c> command.</param>
    internal void PushSubList(Matrix3x2 matrix)
    {
        PushEntry(EntryKind.SubList);
        SubListDepth++;
        Transform = PaintSpace.Compose(matrix, Transform);
    }

    /// <summary>Leaves the sub-list of the matching <see cref="PushSubList"/>.</summary>
    /// <exception cref="InvalidOperationException">The innermost entry is not a sub-list.</exception>
    internal void PopSubList()
    {
        PopEntry(EntryKind.SubList);
    }

    /// <summary>Opens an element annotation (<c>BeginElement</c>), which draws nothing.</summary>
    /// <param name="elementRef">The canonical element ref.</param>
    internal void PushElement(string elementRef)
    {
        PushEntry(EntryKind.Element);
        ElementRef = elementRef;
    }

    /// <summary>Closes the element annotation of the matching <see cref="PushElement"/>.</summary>
    /// <exception cref="InvalidOperationException">The innermost entry is not an element annotation.</exception>
    internal void PopElement()
    {
        PopEntry(EntryKind.Element);
    }

    /// <summary>
    /// Returns the state to the one the page started with, whatever is still open (after a failure or a cancellation), and returns the stack
    /// array to the pool, cleared.
    /// </summary>
    internal void Reset()
    {
        Transform = _baseTransform;
        ClipBounds = _baseClip;
        Target = _baseTarget;
        Layer = null;
        LayerParent = null;
        ElementRef = null;
        ClipDepth = 0;
        LayerDepth = 0;
        SubListDepth = _baseSubListDepth;
        if (_entries is not null)
        {
            ArrayPool<Entry>.Shared.Return(_entries, clearArray: true);
            _entries = null;
        }

        _count = 0;
    }

    private void PushEntry(EntryKind kind)
    {
        if (_entries is null)
        {
            _entries = ArrayPool<Entry>.Shared.Rent(16);
        }
        else if (_count == _entries.Length)
        {
            Entry[] larger = ArrayPool<Entry>.Shared.Rent(checked(_entries.Length * 2));
            Array.Copy(_entries, larger, _count);
            ArrayPool<Entry>.Shared.Return(_entries, clearArray: true);
            _entries = larger;
        }

        _entries[_count++] = new Entry(kind, Transform, ClipBounds, Target, Layer, LayerParent, ElementRef);
    }

    private void PopEntry(EntryKind kind)
    {
        // The display list was validated before execution, so scopes are balanced and properly nested; a mismatch is a bug of the executor.
        if (_count == 0 || _entries![_count - 1].Kind != kind)
        {
            string found = _count == 0 ? "missing" : FormattableString.Invariant($"{_entries![_count - 1].Kind}");
            throw new InvalidOperationException(FormattableString.Invariant($"The innermost drawing-state entry is {found}, not {kind}."));
        }

        ref Entry entry = ref _entries[--_count];
        Transform = entry.Transform;
        ClipBounds = entry.ClipBounds;
        Target = entry.Target;
        Layer = entry.Layer;
        LayerParent = entry.LayerParent;
        ElementRef = entry.ElementRef;
        switch (kind)
        {
            case EntryKind.Clip:
                ClipDepth--;
                break;
            case EntryKind.Layer:
                LayerDepth--;
                break;
            case EntryKind.SubList:
                SubListDepth--;
                break;
            default:
                break;
        }

        entry = default;
    }

    // What a push changes, saved so that the matching pop restores it exactly.
    private readonly record struct Entry(
        EntryKind Kind,
        Matrix3x2 Transform,
        RectangleF ClipBounds,
        Surface Target,
        LayerParams? Layer,
        Surface? LayerParent,
        string? ElementRef);
}
