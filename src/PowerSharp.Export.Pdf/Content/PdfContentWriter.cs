// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Pdf.Content;

/// <summary>The settings of one <see cref="PdfContentWriter"/>, which the page emitter derives from the resolved profile.</summary>
internal sealed record PdfContentWriterSettings
{
    /// <summary>The deepest <c>q</c> nesting that PDF 1.4 and PDF/A-1 allow (spec 27 FR-PDF-066).</summary>
    public const int Pdf14MaxSaveDepth = 28;

    /// <summary>The largest real magnitude of the PDF 1.4 and PDF/A-1 implementation limits (spec 27 FR-PDF-043).</summary>
    public const double Pdf14MaxRealMagnitude = 32_767;

    /// <summary>The default largest real magnitude, far beyond any page and below the formatting limit of <see cref="PdfValueWriter"/>.</summary>
    public const double DefaultMaxRealMagnitude = 1e9;

    /// <summary>The default tolerance of the stroke-to-outline conversion: 0.01 point in default user space (1/7,200 inch).</summary>
    public const float DefaultOutlineTolerance = 0.01f;

    /// <summary>Gets the default settings: compact output, a page content stream, no nesting limit.</summary>
    public static PdfContentWriterSettings Default { get; } = new();

    /// <summary>Gets a value that tells whether every operator ends a line, for uncompressed content streams that are diffed in tests (FR-PDF-067).</summary>
    public bool OneOperatorPerLine { get; init; }

    /// <summary>Gets a value that tells whether the stream inherits an unknown graphics state (Form XObjects and patterns) instead of starting from the page defaults.</summary>
    public bool InheritsGraphicsState { get; init; }

    /// <summary>
    /// Gets a value that tells whether the stream is the content of a transparency group, which starts with both constant opacities 1
    /// whatever the state it is painted in (ISO 32000-2 section 11.6.6); used together with <see cref="InheritsGraphicsState"/>.
    /// </summary>
    public bool StartsTransparencyGroup { get; init; }

    /// <summary>Gets the deepest <c>q</c> nesting allowed, 1 or more; <see cref="Pdf14MaxSaveDepth"/> for PDF 1.4 and PDF/A-1.</summary>
    public int MaxSaveDepth { get; init; } = int.MaxValue;

    /// <summary>Gets the largest magnitude of a real operand; larger values are clamped and counted (FR-PDF-043).</summary>
    public double MaxRealMagnitude { get; init; } = DefaultMaxRealMagnitude;

    /// <summary>Gets the largest distance in default user space between a stroke outline and the exact stroke boundary (FR-PDF-056).</summary>
    public float OutlineTolerance { get; init; } = DefaultOutlineTolerance;

    /// <summary>
    /// Gets the source of the ExtGStates that apply the alpha of colors (<c>/ca</c>, <c>/CA</c>), or <see langword="null"/> when the writer
    /// cannot apply an alpha below 1 and ignores it (FR-PDF-080); the page emitter then refuses such colors instead.
    /// </summary>
    public OpacityStateBinding? OpacityStates { get; init; }
}

/// <summary>
/// Writes the operators of one PDF content stream (ISO 32000-2 sections 8.2 to 8.5) for the page emitter: the page flip, scopes for
/// transforms and clips, paths, fills, strokes and the graphics-state operators, with redundant state operators left out (spec 27
/// FR-PDF-050 to FR-PDF-058, FR-PDF-066, FR-PDF-067, SR-PDF-020, SR-PDF-021, SR-PDF-024, SR-PDF-025).
/// </summary>
/// <remarks>
/// <para>
/// <b>Scopes.</b> <see cref="TryPushTransform"/> and <see cref="TryPushClip"/> open scopes that the matching pops close. Scopes are
/// written lazily, when something is drawn inside them: transforms that follow each other with nothing drawn between are folded into
/// one <c>q … cm</c> (FR-PDF-051), a clip takes the transforms below it into its own <c>q … cm path W n</c>, transforms whose product
/// is the identity are not written at all, and a scope in which nothing is drawn writes nothing. When a folded scope is closed by
/// <c>Q</c>, the transforms it took with it are written again before the next drawing (a <c>cm</c>, never a clip path). This keeps the
/// <c>q</c> depth low; <see cref="SaveDepth"/> is the depth written so far. When opening a scope could make the depth exceed
/// <see cref="PdfContentWriterSettings.MaxSaveDepth"/>, the push returns <see langword="false"/> and opens nothing: that is the signal
/// for the emitter to draw the subtree as a raster island with <c>PS2707</c> (FR-PDF-066).
/// </para>
/// <para>
/// <b>Graphics state.</b> Every state operator goes through a <see cref="GraphicsStateTracker"/>, which leaves out <c>w</c>, <c>J</c>,
/// <c>j</c>, <c>M</c>, <c>d</c>, <c>rg</c>, <c>RG</c> and <c>gs</c> when they set the value in effect and restores its knowledge on
/// <c>Q</c> (FR-PDF-057). Colors are DeviceRGB (<see cref="ColorWriter"/>); components are clipped to [0, 1], and an alpha below 1 is applied with an ExtGState when the settings give a source of them (FR-PDF-080) and ignored otherwise.
/// </para>
/// <para>
/// <b>Strokes.</b> Widths, caps, joins, miter limits and dashes map as SR-PDF-050 states, a hairline as <c>0 w</c>. PDF caps every
/// dash and paints no square cap on a zero-length subpath, so a dashed stroke whose <see cref="StrokeStyle.CapsOnDashes"/> is
/// <see langword="false"/> and whose caps are not flat, and a square-capped stroke with a zero-length subpath, are drawn as their
/// outline from <see cref="Stroker"/>, filled with the stroke color (FR-PDF-056). Flat caps add nothing to a dash, so a flat-capped
/// dashed stroke is written with <c>d</c> whatever <see cref="StrokeStyle.CapsOnDashes"/> says.
/// </para>
/// <para>
/// <b>Output.</b> Reals are rounded to 1/10,000 as <see cref="PdfValueWriter"/> formats them, after clamping to
/// <see cref="PdfContentWriterSettings.MaxRealMagnitude"/> (NaN becomes 0); <see cref="ClampedValueCount"/> counts the clamped values
/// for <c>PS2706</c>. With <see cref="PdfContentWriterSettings.OneOperatorPerLine"/> every operator, with its operands, is one line
/// (FR-PDF-067); otherwise operators are separated by spaces and a line ends after the operator that passes 200 bytes. The bytes
/// depend only on the calls, never on the culture or the platform. An instance is not thread-safe.
/// </para>
/// </remarks>
internal sealed partial class PdfContentWriter
{
    private const int CompactLineLength = 200;
    private const long UnitsPerPoint = 10_000;

    private readonly IBufferWriter<byte> _output;
    private readonly PdfContentWriterSettings _settings;
    private readonly GraphicsStateTracker _tracker;
    private readonly ColorWriter _colors;
    private readonly List<Scope> _scopes = [];
    private int _pendingStart;
    private bool _needSpace;
    private int _lineLength;
    private long _written;
    private (Path Path, StrokeStyle Style, PdfMatrix Transform, Path Outline)? _prepared;

    /// <summary>Creates a writer.</summary>
    /// <param name="output">The destination of the content-stream bytes; the writer neither flushes nor disposes it.</param>
    /// <param name="settings">The settings; <see langword="null"/> for <see cref="PdfContentWriterSettings.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A setting is out of range: the depth below 1, the real limit not positive or not below <see cref="PdfValueWriter.MaxRealMagnitude"/>, or the tolerance not positive and finite.</exception>
    public PdfContentWriter(IBufferWriter<byte> output, PdfContentWriterSettings? settings = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        settings ??= PdfContentWriterSettings.Default;
        if (settings.MaxSaveDepth < 1)
        {
            throw new ArgumentException("MaxSaveDepth must be 1 or more.", nameof(settings));
        }

        if (!(settings.MaxRealMagnitude > 0) || settings.MaxRealMagnitude >= PdfValueWriter.MaxRealMagnitude)
        {
            throw new ArgumentException("MaxRealMagnitude must be positive and below 1e12.", nameof(settings));
        }

        if (!float.IsFinite(settings.OutlineTolerance) || settings.OutlineTolerance <= 0f)
        {
            throw new ArgumentException("OutlineTolerance must be positive and finite.", nameof(settings));
        }

        _output = output;
        _settings = settings;
        _tracker = new GraphicsStateTracker(settings.InheritsGraphicsState, settings.StartsTransparencyGroup);
        _colors = new ColorWriter(this, _tracker, settings.OpacityStates);
    }

    private enum ScopeKind : byte
    {
        Transform,
        Clip,
        Save,
    }

    private enum ScopeState : byte
    {
        // Not written yet.
        Pending,

        // Written inside the q of the scope above it, which owns that q.
        Folded,

        // Owns a q that its pop closes with Q.
        Owner,

        // Written as nothing, because its transforms multiply to the identity.
        Elided,
    }

    /// <summary>Gets the <c>q</c> nesting depth written so far.</summary>
    public int SaveDepth => _tracker.Depth;

    /// <summary>Gets the number of open scopes, written or not.</summary>
    public int ScopeDepth => _scopes.Count;

    /// <summary>Gets a value that tells whether a color with an alpha below 1 is written with an ExtGState; otherwise the alpha is ignored.</summary>
    public bool AppliesColorAlpha => _colors.AppliesAlpha;

    /// <summary>Gets the number of real operands clamped to the real limit (or NaN written as 0), for <c>PS2706</c>.</summary>
    public int ClampedValueCount { get; private set; }

    /// <summary>Gets the transformation from the current user space to the space at the start of the stream, including scopes not yet written.</summary>
    public PdfMatrix CurrentTransform
    {
        get
        {
            PdfMatrix matrix = PdfMatrix.Identity;
            for (int index = _scopes.Count - 1; index >= _pendingStart; index--)
            {
                if (_scopes[index].Kind == ScopeKind.Transform)
                {
                    matrix = matrix.Then(_scopes[index].Matrix);
                }
            }

            return matrix.Then(_tracker.Ctm);
        }
    }

    /// <summary>
    /// Tells whether a stroke is drawn as a filled outline because PDF would cap it differently: a dashed stroke without caps on the
    /// dashes and with round or square caps, or a square-capped stroke with a zero-length subpath (FR-PDF-056). Hairlines never are.
    /// </summary>
    /// <param name="path">The stroked path.</param>
    /// <param name="style">The stroke style.</param>
    /// <returns><see langword="true"/> when <see cref="StrokePath"/> writes the outline instead of <c>S</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="style"/> is <see langword="null"/>.</exception>
    public static bool NeedsOutline(Path path, StrokeStyle style)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(style);
        if (style.IsHairline)
        {
            return false;
        }

        return (style.IsDashed && !style.CapsOnDashes && style.Cap != StrokeCap.Flat)
            || (style.Cap == StrokeCap.Square && PathWriter.HasDegenerateSubpath(path));
    }

    /// <summary>Starts a page content stream with <c>1 0 0 -1 0 H cm</c>, so display-list coordinates (origin top left, y down) are written unchanged (FR-PDF-050).</summary>
    /// <param name="pageHeight">The page height H in points.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageHeight"/> is not positive and finite.</exception>
    /// <exception cref="InvalidOperationException">Something was written already.</exception>
    public void BeginPage(double pageHeight)
    {
        if (!double.IsFinite(pageHeight) || pageHeight <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(pageHeight), pageHeight, "The page height must be positive and finite.");
        }

        if (_written != 0 || _scopes.Count != 0)
        {
            throw new InvalidOperationException("The page flip must be the first operator of the content stream.");
        }

        _ = EmitConcatenate(new PdfMatrix(1, 0, 0, -1, 0, pageHeight));
    }

    /// <summary>Opens a transform scope, written as <c>q m11 m12 m21 m22 m31 m32 cm</c> when something is drawn in it (FR-PDF-051, SR-PDF-020).</summary>
    /// <param name="transform">The matrix that pre-multiplies the current transform.</param>
    /// <returns><see langword="false"/>, with nothing opened, when the scope could exceed the <c>q</c> depth limit.</returns>
    public bool TryPushTransform(Matrix3x2 transform)
    {
        if (ProjectedDepth(ScopeKind.Transform) > _settings.MaxSaveDepth)
        {
            return false;
        }

        _scopes.Add(new Scope { Kind = ScopeKind.Transform, State = ScopeState.Pending, Matrix = PdfMatrix.From(transform) });
        return true;
    }

    /// <summary>Closes the innermost scope, which must be a transform scope, with <c>Q</c> when it owns one.</summary>
    /// <exception cref="InvalidOperationException">The innermost scope is not a transform scope.</exception>
    public void PopTransform()
    {
        Pop(ScopeKind.Transform);
    }

    /// <summary>Opens a clip scope, written as <c>q path W n</c> or <c>q path W* n</c> when something is drawn in it; an empty path clips everything away (FR-PDF-052, SR-PDF-021).</summary>
    /// <param name="path">The clip path in the current user space.</param>
    /// <param name="fillRule">The rule that decides the inside of the path.</param>
    /// <returns><see langword="false"/>, with nothing opened, when the scope could exceed the <c>q</c> depth limit.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public bool TryPushClip(Path path, FillRule fillRule)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (ProjectedDepth(ScopeKind.Clip) > _settings.MaxSaveDepth)
        {
            return false;
        }

        _scopes.Add(new Scope { Kind = ScopeKind.Clip, State = ScopeState.Pending, Path = path, FillRule = fillRule });
        return true;
    }

    /// <summary>Closes the innermost scope, which must be a clip scope, with <c>Q</c> when it was written.</summary>
    /// <exception cref="InvalidOperationException">The innermost scope is not a clip scope.</exception>
    public void PopClip()
    {
        Pop(ScopeKind.Clip);
    }

    /// <summary>Writes <c>q</c> now, after the scopes that are not written yet, for an operation that needs a scope of its own (images, shadings, layers).</summary>
    /// <returns><see langword="false"/>, with nothing written, when the <c>q</c> would exceed the depth limit.</returns>
    public bool TrySaveState()
    {
        if (ProjectedDepth(ScopeKind.Save) > _settings.MaxSaveDepth)
        {
            return false;
        }

        Materialize();
        EmitSave();
        _scopes.Add(new Scope { Kind = ScopeKind.Save, State = ScopeState.Owner });
        _pendingStart = _scopes.Count;
        return true;
    }

    /// <summary>Closes the scope of <see cref="TrySaveState"/> with <c>Q</c>.</summary>
    /// <exception cref="InvalidOperationException">The innermost scope was not opened by <see cref="TrySaveState"/>.</exception>
    public void RestoreState()
    {
        Pop(ScopeKind.Save);
    }

    /// <summary>Concatenates a matrix to the current transformation matrix in the current scope with <c>cm</c>; the identity writes nothing.</summary>
    /// <param name="matrix">The matrix.</param>
    public void Concatenate(Matrix3x2 matrix)
    {
        Materialize();
        _ = EmitConcatenate(PdfMatrix.From(matrix));
    }

    /// <summary>Intersects the clip of the current scope with a path: <c>path W n</c> or <c>path W* n</c>; an empty path clips everything away.</summary>
    /// <param name="path">The clip path.</param>
    /// <param name="fillRule">The rule that decides the inside of the path.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public void ClipPath(Path path, FillRule fillRule)
    {
        ArgumentNullException.ThrowIfNull(path);
        Materialize();
        EmitClip(path, fillRule);
    }

    /// <summary>Fills a path with a DeviceRGB color: <c>r g b rg</c> when the color changes, the path and <c>f</c> or <c>f*</c> (FR-PDF-054, SR-PDF-024). An empty path draws nothing.</summary>
    /// <param name="path">The path.</param>
    /// <param name="fillRule">The fill rule.</param>
    /// <param name="color">The color; an alpha below 1 is applied with an ExtGState when <see cref="AppliesColorAlpha"/> is set and ignored otherwise.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    public void FillPath(Path path, FillRule fillRule, ColorF color)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (path.IsEmpty)
        {
            return;
        }

        Materialize();
        SetFillColor(color);
        PathWriter.Write(this, path, forStroke: false);
        EmitOperator(fillRule == FillRule.EvenOdd ? "f*"u8 : "f"u8);
    }

    /// <summary>
    /// Strokes a path with a DeviceRGB color: the changed stroke parameters, <c>r g b RG</c> when the color changes, the path and <c>S</c>
    /// (FR-PDF-055, SR-PDF-025); or, when <see cref="NeedsOutline"/> says so, the outline filled with the color (FR-PDF-056). An empty
    /// path draws nothing.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <param name="style">The stroke style.</param>
    /// <param name="color">The color; an alpha below 1 is applied with an ExtGState when <see cref="AppliesColorAlpha"/> is set and ignored otherwise.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="style"/> is <see langword="null"/>.</exception>
    public void StrokePath(Path path, StrokeStyle style, ColorF color)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(style);
        if (path.IsEmpty)
        {
            return;
        }

        Materialize();
        if (NeedsOutline(path, style) && TryCreateStrokeOutline(path, style, out Path outline))
        {
            if (!outline.IsEmpty)
            {
                SetFillColor(color);
                PathWriter.Write(this, outline, forStroke: false);
                EmitOperator("f"u8);
            }

            return;
        }

        SetStrokeStyle(style);
        SetStrokeColor(color);
        PathWriter.Write(this, path, forStroke: true);
        EmitOperator("S"u8);
    }

    /// <summary>
    /// Fills and then strokes the same path in one <c>B</c> or <c>B*</c> operation (FR-PDF-058). PDF paints the two as one knockout
    /// object, so the caller merges only opaque solid fills and strokes with the normal blend mode. When the stroke needs an outline
    /// (<see cref="NeedsOutline"/>), the fill and the outline are written as two operations.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <param name="fillRule">The fill rule.</param>
    /// <param name="fillColor">The fill color; alpha is ignored.</param>
    /// <param name="style">The stroke style.</param>
    /// <param name="strokeColor">The stroke color; alpha is ignored.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="style"/> is <see langword="null"/>.</exception>
    public void FillAndStrokePath(Path path, FillRule fillRule, ColorF fillColor, StrokeStyle style, ColorF strokeColor)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(style);
        if (path.IsEmpty)
        {
            return;
        }

        if (NeedsOutline(path, style))
        {
            FillPath(path, fillRule, fillColor);
            StrokePath(path, style, strokeColor);
            return;
        }

        Materialize();
        SetStrokeStyle(style);
        SetFillColor(fillColor);
        SetStrokeColor(strokeColor);
        PathWriter.Write(this, path, forStroke: true);
        EmitOperator(fillRule == FillRule.EvenOdd ? "B*"u8 : "B"u8);
    }

    /// <summary>
    /// Builds the outline of a stroke in the current user space, within <see cref="PdfContentWriterSettings.OutlineTolerance"/> in the
    /// space at the start of the stream, for strokes drawn as fills (FR-PDF-056, and non-solid stroke paints).
    /// </summary>
    /// <param name="path">The stroked path.</param>
    /// <param name="style">The stroke style; a hairline has no outline.</param>
    /// <param name="outline">The outline, to be filled with the nonzero rule; <see cref="Path.Empty"/> when nothing is drawn or on failure.</param>
    /// <returns><see langword="false"/> for a hairline, or when the outline overflows the single-precision range; the stroke is then written with <c>S</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="style"/> is <see langword="null"/>.</exception>
    public bool TryCreateStrokeOutline(Path path, StrokeStyle style, out Path outline)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(style);
        if (_prepared is { } prepared && ReferenceEquals(prepared.Path, path) && ReferenceEquals(prepared.Style, style) && prepared.Transform == CurrentTransform)
        {
            outline = prepared.Outline;
            return true;
        }

        return StrokeOutliner.TryCreate(path, style, CurrentTransform.ToMatrix3x2(), _settings.OutlineTolerance, visible: null, out outline, out _);
    }

    /// <summary>
    /// Makes the outline that the next stroke of the same path and style in the same space is written with: of a path with many dashes only those near what is seen (FR-PDF-056).
    /// </summary>
    /// <param name="path">The stroked path.</param>
    /// <param name="style">The stroke style.</param>
    /// <param name="visible">What is seen in the current user space, or <see langword="null"/> when it is not known.</param>
    /// <returns><see langword="false"/> when the stroke has more dashes than a file can hold, so that it has to be a picture.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="style"/> is <see langword="null"/>.</exception>
    public bool TryPrepareStrokeOutline(Path path, StrokeStyle style, RectangleF? visible)
    {
        PdfMatrix transform = CurrentTransform;
        bool isMade = StrokeOutliner.TryCreate(path, style, transform.ToMatrix3x2(), _settings.OutlineTolerance, visible, out Path outline, out bool isTooFine);
        _prepared = isMade ? (path, style, transform, outline) : null;
        return !isTooFine;
    }

    /// <summary>Sets the DeviceRGB fill color with <c>r g b rg</c> unless it is in effect, and the fill opacity <c>/ca</c> with an ExtGState when the alpha differs from the one in effect.</summary>
    /// <param name="color">The color; components are clipped to [0, 1], and the alpha too.</param>
    public void SetFillColor(ColorF color)
    {
        Materialize();
        _colors.SetFillColor(color);
    }

    /// <summary>Sets the DeviceRGB stroke color with <c>r g b RG</c> unless it is in effect, and the stroke opacity <c>/CA</c> with an ExtGState when the alpha differs from the one in effect.</summary>
    /// <param name="color">The color; components are clipped to [0, 1], and the alpha too.</param>
    public void SetStrokeColor(ColorF color)
    {
        Materialize();
        _colors.SetStrokeColor(color);
    }

    /// <summary>
    /// Sets the stroke parameters of a style with <c>w</c>, <c>J</c>, <c>j</c>, <c>M</c> and <c>d</c>, each only when it changes
    /// (SR-PDF-025, SR-PDF-050): cap Flat, Round, Square as 0, 1, 2; join Miter, Round, Bevel as 0, 1, 2; the dash phase reduced into
    /// [0, pattern length) because PDF has no negative phase; <c>[] 0 d</c> for a solid line.
    /// </summary>
    /// <param name="style">The stroke style.</param>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is <see langword="null"/>.</exception>
    public void SetStrokeStyle(StrokeStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        Materialize();
        long width = Quantize(style.Width);
        if (_tracker.SetLineWidth(width))
        {
            EmitUnits(width);
            EmitOperator("w"u8);
        }

        int cap = style.Cap switch
        {
            StrokeCap.Round => 1,
            StrokeCap.Square => 2,
            _ => 0,
        };
        if (_tracker.SetLineCap(cap))
        {
            EmitInteger(cap);
            EmitOperator("J"u8);
        }

        int join = style.Join switch
        {
            StrokeJoin.Round => 1,
            StrokeJoin.Bevel => 2,
            _ => 0,
        };
        if (_tracker.SetLineJoin(join))
        {
            EmitInteger(join);
            EmitOperator("j"u8);
        }

        long miterLimit = Quantize(style.MiterLimit);
        if (_tracker.SetMiterLimit(miterLimit))
        {
            EmitUnits(miterLimit);
            EmitOperator("M"u8);
        }

        SetDash(style);
    }

    /// <summary>Sets the text rendering mode with <c>Tr</c> unless it is in effect. The mode is part of the graphics state, so it outlives the text object.</summary>
    /// <param name="mode">The mode, 0 to 7.</param>
    public void SetTextRenderMode(int mode)
    {
        Materialize();
        if (_tracker.SetTextRenderMode(mode))
        {
            EmitInteger(mode);
            EmitOperator("Tr"u8);
        }
    }

    /// <summary>Applies an ExtGState with <c>/name gs</c> unless it was the last one applied in the current state.</summary>
    /// <param name="name">The resource name, such as <c>GS1</c>; the ExtGState must not set a parameter this writer tracks (see <see cref="GraphicsStateTracker"/>).</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not a valid PDF name.</exception>
    public void SetExtGState(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        Span<byte> utf8 = stackalloc byte[PdfName.MaxLength];
        int length = PdfName.Encode(name, utf8);
        Materialize();
        if (_tracker.SetExtGState(name))
        {
            EmitName(utf8[..length]);
            EmitOperator("gs"u8);
        }
    }

    /// <summary>Writes a real operand for an operator that this writer has no method for; written scopes come first.</summary>
    /// <param name="value">The value, clamped to the real limit.</param>
    public void WriteOperand(double value)
    {
        Materialize();
        EmitReal(value);
    }

    /// <summary>Writes an integer operand.</summary>
    /// <param name="value">The value.</param>
    public void WriteIntegerOperand(long value)
    {
        Materialize();
        EmitInteger(value);
    }

    /// <summary>Writes a name operand, such as the resource name before <c>Do</c> or <c>sh</c>.</summary>
    /// <param name="name">The bytes of the name without the solidus.</param>
    /// <exception cref="ArgumentException">The name is longer than 127 bytes or contains a zero byte.</exception>
    public void WriteNameOperand(ReadOnlySpan<byte> name)
    {
        _ = PdfName.EncodedLength(name);
        Materialize();
        EmitName(name);
    }

    /// <summary>
    /// Writes an operator after its operands, such as <c>Do</c>, <c>sh</c>, <c>BT</c> or <c>EMC</c>. The operator must not change a parameter
    /// that the tracker follows; use the methods of this class for those.
    /// </summary>
    /// <param name="name">The operator, ASCII without spaces.</param>
    public void WriteOperator(ReadOnlySpan<byte> name)
    {
        Materialize();
        EmitOperator(name);
    }

    /// <summary>Ends the content stream: every scope must be closed. A compact stream gets a final line feed.</summary>
    /// <exception cref="InvalidOperationException">A scope is still open.</exception>
    public void Finish()
    {
        if (_scopes.Count != 0)
        {
            throw new InvalidOperationException("A transform, clip or save scope is still open at the end of the content stream.");
        }

        if (_lineLength != 0)
        {
            EndLine();
        }
    }

    // Operand and operator output, used by PathWriter inside written scopes.
    internal void EmitReal(double value)
    {
        Span<byte> text = stackalloc byte[PdfValueWriter.MaxRealLength];
        _ = PdfValueWriter.TryFormatReal(Clamp(value), PdfRealPrecision.Standard, text, out int length);
        EmitToken(text[..length]);
    }

    internal void EmitPoint(Vector2 point)
    {
        EmitReal(point.X);
        EmitReal(point.Y);
    }

    internal void EmitOperator(ReadOnlySpan<byte> name)
    {
        EmitToken(name);
        if (_settings.OneOperatorPerLine || _lineLength >= CompactLineLength)
        {
            EndLine();
        }
    }

    private static long ParseUnits(ReadOnlySpan<byte> text)
    {
        int index = 0;
        bool negative = text[0] == (byte)'-';
        if (negative)
        {
            index++;
        }

        long whole = 0;
        while (index < text.Length && text[index] != (byte)'.')
        {
            whole = (whole * 10) + (text[index++] - '0');
        }

        long fraction = 0;
        long scale = UnitsPerPoint;
        if (index < text.Length)
        {
            index++;
            while (index < text.Length)
            {
                scale /= 10;
                fraction += (text[index++] - '0') * scale;
            }
        }

        long units = (whole * UnitsPerPoint) + fraction;
        return negative ? -units : units;
    }

    private void SetDash(StrokeStyle style)
    {
        ReadOnlySpan<float> dashes = style.DashArray;
        Span<long> units = dashes.Length <= 32 ? stackalloc long[dashes.Length] : new long[dashes.Length];
        bool anyPositive = false;
        for (int index = 0; index < dashes.Length; index++)
        {
            units[index] = Quantize(dashes[index]);
            anyPositive |= units[index] != 0;
        }

        // PDF rejects a dash array of zeros; lengths that round to zero everywhere are drawn solid.
        if (!anyPositive)
        {
            units = [];
        }

        long phase = 0;
        if (!units.IsEmpty)
        {
            double length = style.DashPatternLength;
            double offset = style.DashOffset % length;
            if (offset < 0)
            {
                offset += length;
            }

            phase = Quantize(offset >= length ? 0 : offset);
        }

        if (!_tracker.SetDash(units, phase))
        {
            return;
        }

        if (_needSpace)
        {
            WriteByte((byte)' ');
        }

        WriteByte((byte)'[');
        _needSpace = false;
        foreach (long entry in units)
        {
            EmitUnits(entry);
        }

        WriteByte((byte)']');
        _needSpace = true;
        EmitUnits(phase);
        EmitOperator("d"u8);
    }

    private int ProjectedDepth(ScopeKind adding)
    {
        int depth = _tracker.Depth;
        bool trailingTransforms = false;
        for (int index = _pendingStart; index < _scopes.Count; index++)
        {
            if (_scopes[index].Kind == ScopeKind.Clip)
            {
                depth++;
                trailingTransforms = false;
            }
            else
            {
                trailingTransforms = true;
            }
        }

        return adding switch
        {
            ScopeKind.Save => depth + (trailingTransforms ? 1 : 0) + 1,

            // A new transform joins the trailing group, and a new clip takes the trailing transforms into its own q.
            _ => depth + 1,
        };
    }

    // Writes the scopes that are not written yet: each clip with the transforms below it in one q, then the remaining transforms in one q.
    private void Materialize()
    {
        int count = _scopes.Count;
        if (_pendingStart >= count)
        {
            return;
        }

        Span<Scope> scopes = CollectionsMarshal.AsSpan(_scopes);
        int groupStart = _pendingStart;
        _pendingStart = count;
        for (int index = groupStart; index < count; index++)
        {
            if (scopes[index].Kind != ScopeKind.Clip)
            {
                continue;
            }

            EmitSave();
            _ = EmitConcatenate(Product(scopes, groupStart, index));
            for (int folded = groupStart; folded < index; folded++)
            {
                scopes[folded].State = ScopeState.Folded;
            }

            scopes[index].State = ScopeState.Owner;
            EmitClip(scopes[index].Path!, scopes[index].FillRule);
            groupStart = index + 1;
        }

        if (groupStart == count)
        {
            return;
        }

        PdfMatrix product = Product(scopes, groupStart, count);
        Span<long> units = stackalloc long[6];
        QuantizeMatrix(product, units);
        bool identity = IsIdentity(units);
        if (!identity)
        {
            EmitSave();
            EmitConcatenate(product, units);
        }

        for (int index = groupStart; index < count; index++)
        {
            scopes[index].State = identity ? ScopeState.Elided : (index == count - 1 ? ScopeState.Owner : ScopeState.Folded);
        }
    }

    private void Pop(ScopeKind kind)
    {
        if (_scopes.Count == 0)
        {
            throw new InvalidOperationException("No scope is open.");
        }

        Scope top = _scopes[^1];
        if (top.Kind != kind)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The innermost scope is a {top.Kind} scope, not a {kind} scope."));
        }

        _scopes.RemoveAt(_scopes.Count - 1);
        int count = _scopes.Count;
        switch (top.State)
        {
            case ScopeState.Pending:
                _pendingStart = Math.Min(_pendingStart, count);
                break;
            case ScopeState.Owner:
                // The transforms that shared the q are no longer in effect; they are written again before the next drawing.
                EmitRestore();
                RevertBelow(ScopeState.Folded);
                break;
            case ScopeState.Elided:
                // The transforms below multiplied to the identity together with this one; without it their product must be written.
                RevertBelow(ScopeState.Elided);
                break;
            default:
                break;
        }
    }

    // Turns the scopes of the given state just below the top back into pending scopes.
    private void RevertBelow(ScopeState state)
    {
        Span<Scope> scopes = CollectionsMarshal.AsSpan(_scopes);
        int first = scopes.Length;
        while (first > 0 && scopes[first - 1].State == state)
        {
            first--;
            scopes[first].State = ScopeState.Pending;
        }

        _pendingStart = Math.Min(_pendingStart, first);
    }

    // The product of the transforms of scopes[start..end), the innermost applied first.
    private static PdfMatrix Product(ReadOnlySpan<Scope> scopes, int start, int end)
    {
        PdfMatrix product = PdfMatrix.Identity;
        for (int index = end - 1; index >= start; index--)
        {
            if (scopes[index].Kind == ScopeKind.Transform)
            {
                product = product.Then(scopes[index].Matrix);
            }
        }

        return product;
    }

    private static bool IsIdentity(ReadOnlySpan<long> units)
    {
        return units[0] == UnitsPerPoint && units[1] == 0 && units[2] == 0 && units[3] == UnitsPerPoint && units[4] == 0 && units[5] == 0;
    }

    private void EmitClip(Path path, FillRule fillRule)
    {
        if (path.IsEmpty)
        {
            // W needs a current path; an empty rectangle clips everything away as the empty path does.
            EmitInteger(0);
            EmitInteger(0);
            EmitInteger(0);
            EmitInteger(0);
            EmitOperator("re"u8);
        }
        else
        {
            PathWriter.Write(this, path, forStroke: false);
        }

        EmitOperator(fillRule == FillRule.EvenOdd ? "W*"u8 : "W"u8);
        EmitOperator("n"u8);
    }

    private bool EmitConcatenate(in PdfMatrix matrix)
    {
        Span<long> units = stackalloc long[6];
        QuantizeMatrix(matrix, units);
        if (IsIdentity(units))
        {
            return false;
        }

        EmitConcatenate(matrix, units);
        return true;
    }

    private void EmitConcatenate(in PdfMatrix matrix, ReadOnlySpan<long> units)
    {
        foreach (long unit in units)
        {
            EmitUnits(unit);
        }

        EmitOperator("cm"u8);
        _tracker.Concatenate(matrix);
    }

    private void QuantizeMatrix(in PdfMatrix matrix, Span<long> units)
    {
        units[0] = Quantize(matrix.A);
        units[1] = Quantize(matrix.B);
        units[2] = Quantize(matrix.C);
        units[3] = Quantize(matrix.D);
        units[4] = Quantize(matrix.E);
        units[5] = Quantize(matrix.F);
    }

    private void EmitSave()
    {
        _tracker.Save();
        EmitOperator("q"u8);
    }

    private void EmitRestore()
    {
        _tracker.Restore();
        EmitOperator("Q"u8);
    }

    private double Clamp(double value)
    {
        double limit = _settings.MaxRealMagnitude;
        if (double.IsNaN(value))
        {
            ClampedValueCount++;
            return 0;
        }

        if (value > limit)
        {
            ClampedValueCount++;
            return limit;
        }

        if (value < -limit)
        {
            ClampedValueCount++;
            return -limit;
        }

        return value;
    }

    // The value as written, in units of 1/10,000: the formatting of PdfValueWriter read back, so equal units mean equal text.
    internal long Quantize(double value)
    {
        Span<byte> text = stackalloc byte[PdfValueWriter.MaxRealLength];
        _ = PdfValueWriter.TryFormatReal(Clamp(value), PdfRealPrecision.Standard, text, out int length);
        return ParseUnits(text[..length]);
    }

    internal void EmitUnits(long units)
    {
        Span<byte> text = stackalloc byte[24];
        int position = 0;
        if (units < 0)
        {
            text[position++] = (byte)'-';
            units = -units;
        }

        _ = (units / UnitsPerPoint).TryFormat(text[position..], out int digits, default, CultureInfo.InvariantCulture);
        position += digits;
        long fraction = units % UnitsPerPoint;
        if (fraction != 0)
        {
            text[position++] = (byte)'.';
            for (long scale = UnitsPerPoint / 10; fraction != 0; scale /= 10)
            {
                text[position++] = (byte)('0' + (fraction / scale));
                fraction %= scale;
            }
        }

        EmitToken(text[..position]);
    }

    private void EmitInteger(long value)
    {
        Span<byte> text = stackalloc byte[20];
        _ = value.TryFormat(text, out int length, default, CultureInfo.InvariantCulture);
        EmitToken(text[..length]);
    }

    internal void EmitName(ReadOnlySpan<byte> name)
    {
        int length = PdfName.EncodedLength(name);
        if (_needSpace)
        {
            WriteByte((byte)' ');
        }

        PdfName.Write(_output, name);
        _written += length;
        _lineLength += length;
        _needSpace = true;
    }

    private void EmitToken(ReadOnlySpan<byte> token)
    {
        if (_needSpace)
        {
            WriteByte((byte)' ');
        }

        Span<byte> destination = _output.GetSpan(token.Length);
        token.CopyTo(destination);
        _output.Advance(token.Length);
        _written += token.Length;
        _lineLength += token.Length;
        _needSpace = true;
    }

    private void EndLine()
    {
        WriteByte((byte)'\n');
        _lineLength = 0;
        _needSpace = false;
    }

    private void WriteByte(byte value)
    {
        Span<byte> destination = _output.GetSpan(1);
        destination[0] = value;
        _output.Advance(1);
        _written++;
        _lineLength++;
    }

    private struct Scope
    {
        public ScopeKind Kind;
        public ScopeState State;
        public PdfMatrix Matrix;
        public Path? Path;
        public FillRule FillRule;
    }
}
