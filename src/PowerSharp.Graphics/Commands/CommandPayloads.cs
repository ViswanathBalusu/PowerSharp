// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Commands;

/// <summary>
/// The payload side tables of a display list: the command fields that do not fit in a 16-byte <see cref="Command"/>
/// (IR-DLS-004). Matrices of <see cref="Opcode.PushTransform"/> and <see cref="Opcode.DrawList"/>, layer parameters of
/// <see cref="Opcode.PushLayer"/>, image draw parameters of <see cref="Opcode.DrawImage"/>, glyph-run draw parameters of
/// <see cref="Opcode.DrawGlyphRun"/> and element refs of <see cref="Opcode.BeginElement"/>.
/// </summary>
/// <remarks>
/// <para>
/// Read the fields through the typed views of <see cref="Command"/>, for example <see cref="Command.AsDrawImage{TLayer}"/>.
/// Structure tags and link targets are resources, addressed by <see cref="TagId"/> and <see cref="LinkId"/> in the command
/// itself, and live in the resource tables of the display list.
/// </para>
/// <para>
/// The tables are created when the builder finishes and own private copies of their entries, so they never change
/// afterwards and can be read from any number of threads at once (IR-DLS-006). Entries are stored in the order the
/// builder appended them, so the same build sequence always gives the same tables.
/// </para>
/// <para>
/// The layer parameter type is a type parameter because <c>LayerParams</c> is defined by the layers story of chapter 03
/// (S03.05), like the element types of <see cref="DisplayListResources{TPath, TPaint, TStroke, TImage, TGlyphRun, TSubList, TLink, TTag}"/>.
/// </para>
/// </remarks>
/// <typeparam name="TLayer">The layer parameter type.</typeparam>
public sealed class CommandPayloads<TLayer>
{
    private readonly Matrix3x2[] _matrices;
    private readonly TLayer[] _layers;
    private readonly ImageDrawPayload[] _imageDraws;
    private readonly GlyphRunDrawPayload[] _glyphRunDraws;
    private readonly string[] _elementRefs;

    // The caller hands over ownership of the arrays; CommandPayloadWriter.Build copies before calling.
    internal CommandPayloads(
        Matrix3x2[] matrices,
        TLayer[] layers,
        ImageDrawPayload[] imageDraws,
        GlyphRunDrawPayload[] glyphRunDraws,
        string[] elementRefs)
    {
        _matrices = matrices;
        _layers = layers;
        _imageDraws = imageDraws;
        _glyphRunDraws = glyphRunDraws;
        _elementRefs = elementRefs;
    }

    /// <summary>Gets the number of matrices (of <see cref="Opcode.PushTransform"/> and <see cref="Opcode.DrawList"/> commands).</summary>
    public int MatrixCount => _matrices.Length;

    /// <summary>Gets the number of layer parameter entries (of <see cref="Opcode.PushLayer"/> commands).</summary>
    public int LayerCount => _layers.Length;

    /// <summary>Gets the number of image draw parameter entries (of <see cref="Opcode.DrawImage"/> commands).</summary>
    public int ImageDrawCount => _imageDraws.Length;

    /// <summary>Gets the number of glyph-run draw parameter entries (of <see cref="Opcode.DrawGlyphRun"/> commands).</summary>
    public int GlyphRunDrawCount => _glyphRunDraws.Length;

    /// <summary>Gets the number of element refs (of <see cref="Opcode.BeginElement"/> commands).</summary>
    public int ElementRefCount => _elementRefs.Length;

    /// <summary>Gets the shared tables without entries.</summary>
    internal static CommandPayloads<TLayer> EmptyInstance { get; } = new CommandPayloads<TLayer>([], [], [], [], []);

    /// <summary>Gets the matrices in index order, for encoders.</summary>
    internal ReadOnlySpan<Matrix3x2> Matrices => _matrices;

    /// <summary>Gets the layer parameters in index order, for encoders.</summary>
    internal ReadOnlySpan<TLayer> Layers => _layers;

    /// <summary>Gets the image draw parameters in index order, for encoders.</summary>
    internal ReadOnlySpan<ImageDrawPayload> ImageDraws => _imageDraws;

    /// <summary>Gets the glyph-run draw parameters in index order, for encoders.</summary>
    internal ReadOnlySpan<GlyphRunDrawPayload> GlyphRunDraws => _glyphRunDraws;

    /// <summary>Gets the element refs in index order, for encoders.</summary>
    internal ReadOnlySpan<string> ElementRefs => _elementRefs;

    internal Matrix3x2 GetMatrix(int index)
    {
        CheckIndex(index, _matrices.Length, "matrix");
        return _matrices[index];
    }

    internal TLayer GetLayer(int index)
    {
        CheckIndex(index, _layers.Length, "layer parameter entry");
        return _layers[index];
    }

    internal ref readonly ImageDrawPayload GetImageDraw(int index)
    {
        CheckIndex(index, _imageDraws.Length, "image draw entry");
        return ref _imageDraws[index];
    }

    internal ref readonly GlyphRunDrawPayload GetGlyphRunDraw(int index)
    {
        CheckIndex(index, _glyphRunDraws.Length, "glyph-run draw entry");
        return ref _glyphRunDraws[index];
    }

    internal string GetElementRef(int index)
    {
        CheckIndex(index, _elementRefs.Length, "element ref");
        return _elementRefs[index];
    }

    // The views of Command call the Get methods with the display list's tables as their "payloads" argument.
    private static void CheckIndex(int index, int count, string what, string paramName = "payloads")
    {
        if ((uint)index >= (uint)count)
        {
            throw new ArgumentException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The command refers to {what} {index}, but the side tables hold {count}; the command belongs to another display list."),
                paramName);
        }
    }
}

/// <summary>The side-table entry of a <see cref="Opcode.DrawImage"/> command (48 bytes, no references).</summary>
/// <param name="Transform">The matrix mapping the unit square to the destination parallelogram in the current space.</param>
/// <param name="SourceRect">The normalized source rectangle of the image; it may extend beyond [0, 1].</param>
/// <param name="Opacity">The opacity in [0, 1].</param>
/// <param name="Interpolation">The resampling filter.</param>
internal readonly record struct ImageDrawPayload(Matrix3x2 Transform, RectangleF SourceRect, float Opacity, ImageInterpolation Interpolation);

/// <summary>
/// The side-table entry of a <see cref="Opcode.DrawGlyphRun"/> command (12 bytes, no references). A negative
/// <see cref="FillPaint"/> means no fill; a negative <see cref="Stroke"/> means no stroke, and then <see cref="StrokePaint"/> is -1 too.
/// </summary>
/// <param name="FillPaint">The paint index of the fill, or -1.</param>
/// <param name="Stroke">The stroke style index, or -1.</param>
/// <param name="StrokePaint">The paint index of the stroke, or -1.</param>
internal readonly record struct GlyphRunDrawPayload(int FillPaint, int Stroke, int StrokePaint);

/// <summary>
/// Appends command payloads to growable side tables and creates the commands that refer to them; <see cref="Build"/>
/// freezes a copy as <see cref="CommandPayloads{TLayer}"/>. Used by the display list builder and the decoders; not thread-safe.
/// </summary>
/// <typeparam name="TLayer">The layer parameter type.</typeparam>
internal sealed class CommandPayloadWriter<TLayer>
{
    private readonly List<Matrix3x2> _matrices = [];
    private readonly List<TLayer> _layers = [];
    private readonly List<ImageDrawPayload> _imageDraws = [];
    private readonly List<GlyphRunDrawPayload> _glyphRunDraws = [];
    private readonly List<string> _elementRefs = [];

    /// <summary>Appends a matrix and creates the <see cref="Opcode.PushTransform"/> command that refers to it.</summary>
    public Command PushTransform(Matrix3x2 transform)
    {
        _matrices.Add(transform);
        return Command.PushTransform(_matrices.Count - 1);
    }

    /// <summary>Appends layer parameters and creates the <see cref="Opcode.PushLayer"/> command that refers to them.</summary>
    public Command PushLayer(TLayer parameters)
    {
        _layers.Add(parameters);
        return Command.PushLayer(_layers.Count - 1);
    }

    /// <summary>Appends image draw parameters and creates the <see cref="Opcode.DrawImage"/> command that refers to them.</summary>
    public Command DrawImage(ImageId image, Matrix3x2 transform, RectangleF sourceRect, ImageInterpolation interpolation, float opacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(image.Index, nameof(image));
        if (interpolation is not (ImageInterpolation.Bilinear or ImageInterpolation.Nearest or ImageInterpolation.Bicubic or ImageInterpolation.HighQuality))
        {
            throw new ArgumentOutOfRangeException(nameof(interpolation), interpolation, "The interpolation is not defined.");
        }

        _imageDraws.Add(new ImageDrawPayload(transform, sourceRect, opacity, interpolation));
        return Command.DrawImage(image, _imageDraws.Count - 1);
    }

    /// <summary>Appends glyph-run draw parameters and creates the <see cref="Opcode.DrawGlyphRun"/> command that refers to them.</summary>
    /// <exception cref="ArgumentException">Exactly one of <paramref name="stroke"/> and <paramref name="strokePaint"/> is given.</exception>
    public Command DrawGlyphRun(GlyphRunId glyphRun, PaintId? fillPaint, StrokeId? stroke, PaintId? strokePaint)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(glyphRun.Index, nameof(glyphRun));
        if (stroke.HasValue != strokePaint.HasValue)
        {
            throw new ArgumentException("A glyph-run stroke needs both a stroke style and a stroke paint, or neither.", stroke.HasValue ? nameof(strokePaint) : nameof(stroke));
        }

        int fill = fillPaint is { } f ? NonNegative(f.Index, nameof(fillPaint)) : -1;
        int strokeIndex = stroke is { } s ? NonNegative(s.Index, nameof(stroke)) : -1;
        int strokePaintIndex = strokePaint is { } p ? NonNegative(p.Index, nameof(strokePaint)) : -1;
        _glyphRunDraws.Add(new GlyphRunDrawPayload(fill, strokeIndex, strokePaintIndex));
        return Command.DrawGlyphRun(glyphRun, _glyphRunDraws.Count - 1);
    }

    /// <summary>Appends a matrix and creates the <see cref="Opcode.DrawList"/> command that refers to it.</summary>
    public Command DrawList(SubListId subList, Matrix3x2 transform)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(subList.Index, nameof(subList));
        _matrices.Add(transform);
        return Command.DrawList(subList, _matrices.Count - 1);
    }

    /// <summary>Appends an element ref and creates the <see cref="Opcode.BeginElement"/> command that refers to it.</summary>
    public Command BeginElement(string elementRef)
    {
        ArgumentException.ThrowIfNullOrEmpty(elementRef);
        _elementRefs.Add(elementRef);
        return Command.BeginElement(_elementRefs.Count - 1);
    }

    /// <summary>Freezes a copy of the side tables; the writer can keep appending without changing the result.</summary>
    public CommandPayloads<TLayer> Build()
    {
        if (_matrices.Count == 0 && _layers.Count == 0 && _imageDraws.Count == 0 && _glyphRunDraws.Count == 0 && _elementRefs.Count == 0)
        {
            return CommandPayloads<TLayer>.EmptyInstance;
        }

        return new CommandPayloads<TLayer>(
            _matrices.ToArray(),
            _layers.ToArray(),
            _imageDraws.ToArray(),
            _glyphRunDraws.ToArray(),
            _elementRefs.ToArray());
    }

    /// <summary>Removes every entry so the writer can start the next display list.</summary>
    public void Clear()
    {
        _matrices.Clear();
        _layers.Clear();
        _imageDraws.Clear();
        _glyphRunDraws.Clear();
        _elementRefs.Clear();
    }

    private static int NonNegative(int index, string paramName)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index, paramName);
        return index;
    }
}
