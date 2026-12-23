// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Color.Functions;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Pdf.Content;

/// <summary>
/// Interprets the content of pages (ISO 32000-2 sections 8 and 14.6, spec 31 section 4.7): it follows the graphics state and the marked content and records what is
/// painted. Damaged content is never an exception; an operator that cannot be applied is skipped (PS3107, PS3104).
/// </summary>
/// <remarks>
/// The operators that position and show text only change the state here; text marks are added by S31.13. A form is interpreted in place, and its transparency group
/// becomes a mark with T31.14.04. The operators of all forms of a page count against <see cref="PdfImportLimits.MaxOperatorsPerPage"/>.
/// </remarks>
internal sealed class ContentInterpreter
{
    // A form that is painted many times is decoded once, up to this size of all forms together.
    private const long MaxCachedFormBytes = 64 * 1024 * 1024;

    private const int MaxRenderingMode = 7;

    private readonly PdfDocument _document;
    private readonly PdfObjectStore _store;
    private readonly LimitGuard _guard;
    private readonly ColorOperators _colors;
    private readonly Dictionary<PdfReference, ReadOnlyMemory<byte>> _forms = [];
    private readonly HashSet<PdfReference> _openForms = [];
    private long _cachedFormBytes;

    // What belongs to the page that is interpreted.
    private GraphicsStateStack _states;
    private MarkedContentStack _scopes;
    private List<PageMark> _marks = [];
    private List<MarkedPoint> _points = [];
    private PathBuilder _path = new();
    private PdfFillRule? _pendingClip;
    private int _operators;
    private bool _stopped;
    private bool _isNested;
    private bool _isUncolored;
    private PdfGlyphMetrics? _glyph;

    /// <summary>Initializes an interpreter.</summary>
    /// <param name="document">The document.</param>
    public ContentInterpreter(PdfDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        _document = document;
        _store = document.Store;
        _guard = _store.Guard;
        Spaces = new ColorSpaceReader(document, new FunctionReader(_store, document.Streams));
        _colors = new ColorOperators(_store, Spaces);
        _states = new GraphicsStateStack(_guard, _store.Limits);
        _scopes = new MarkedContentStack(document);
    }

    /// <summary>Gets the color spaces of the document.</summary>
    public ColorSpaceReader Spaces { get; }

    /// <summary>Gets the graphics state at the end of the content that was interpreted last, for tests.</summary>
    public GraphicsState State => _states.Current;

    /// <summary>Interprets a page.</summary>
    /// <param name="page">The page.</param>
    /// <returns>What it paints.</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">A limit that throws is exceeded.</exception>
    /// <exception cref="OperationCanceledException">The import is cancelled.</exception>
    public PageContent Interpret(PdfPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        _states = new GraphicsStateStack(_guard, _store.Limits);
        _scopes = new MarkedContentStack(_document);
        _marks = [];
        _points = [];
        _path = new PathBuilder();
        _pendingClip = null;
        _operators = 0;
        _stopped = false;
        _isNested = false;
        _isUncolored = false;
        _openForms.Clear();

        (int, int) mark = _scopes.Enter();
        Run(page.ReadContent(_document.Streams), page.Resources, PdfMatrix.Identity, 0);
        if (!_stopped)
        {
            _states.CloseOpen();
            _scopes.Leave(mark);
        }

        return new PageContent(page, _marks, _points, _operators, _stopped);
    }

    /// <summary>
    /// Interprets a content stream on its own: the glyph of a Type 3 font, the cell of a tiling pattern or the group of a soft mask. Its operators count against the
    /// page that was interpreted last. The caller guards against streams that need themselves.
    /// </summary>
    /// <param name="stream">The stream.</param>
    /// <param name="resources">Its resources, or those of the page when it has none.</param>
    /// <param name="start">The state to start with, which is not changed.</param>
    /// <param name="isUncolored">Whether operators that set colors are ignored, as in an uncolored pattern; <c>d1</c> at the start of a glyph asks for it too.</param>
    /// <returns>What the stream paints, in the space that the matrix of the state leads to.</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">A limit that throws is exceeded.</exception>
    /// <exception cref="OperationCanceledException">The import is cancelled.</exception>
    public PageContent InterpretNested(PdfStream stream, PdfDictionary resources, GraphicsState start, bool isUncolored = false)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(start);
        (GraphicsStateStack states, MarkedContentStack scopes, List<PageMark> marks, List<MarkedPoint> points) = (_states, _scopes, _marks, _points);
        (PathBuilder path, PdfFillRule? clip, bool stopped, bool nested, bool uncolored, PdfGlyphMetrics? glyph) = (_path, _pendingClip, _stopped, _isNested, _isUncolored, _glyph);
        int before = _operators;
        try
        {
            _states = new GraphicsStateStack(_guard, _store.Limits, start);
            _scopes = new MarkedContentStack(_document);
            _marks = [];
            _points = [];
            _path = new PathBuilder();
            _pendingClip = null;
            _stopped = false;
            _isNested = true;
            _isUncolored = isUncolored;
            _glyph = null;
            (int, int) mark = _scopes.Enter();
            Run(stream.Reference is { } reference ? ReadForm(reference, stream) : _document.Streams.Decode(stream).Data, resources, State.Matrix, 0);
            if (!_stopped)
            {
                _states.CloseOpen();
                _scopes.Leave(mark);
            }

            return new PageContent(null, _marks, _points, _operators - before, _stopped) { Glyph = _glyph };
        }
        finally
        {
            (_states, _scopes, _marks, _points) = (states, scopes, marks, points);
            (_path, _pendingClip, _stopped, _isNested, _isUncolored, _glyph) = (path, clip, stopped, nested, uncolored, glyph);
        }
    }

    private static bool IsFinite(ReadOnlySpan<ContentOperand> operands)
    {
        foreach (ContentOperand operand in operands)
        {
            if (!double.IsFinite(operand.Number))
            {
                return false;
            }
        }

        return true;
    }

    private void Run(ReadOnlyMemory<byte> content, PdfDictionary resources, PdfMatrix baseMatrix, int depth)
    {
        ImportLimit limit = _store.Limits[PdfLimitKind.MaxOperatorsPerPage];
        var parser = new ContentParser(content.Span, _store.Names, _guard, _store.Limits);
        while (!_stopped && parser.TryRead(out PdfOperatorInfo info))
        {
            if (_operators >= limit.Value)
            {
                _ = _guard.Check(limit, (long)_operators + 1);
                _stopped = true;
                return;
            }

            _operators++;
            ReadOnlySpan<ContentOperand> operands = parser.Operands;
            if (!IsFinite(operands))
            {
                ContentParser.ReportSkipped(_guard, info.Name);
                continue;
            }

            switch (info.Operator)
            {
                case PdfOperator.InlineImage:
                    if (parser.Image is { } image)
                    {
                        ReadOnlyMemory<byte> data = content.Slice(image.Offset, image.Length);
                        Add(new ImageMark(State, _scopes.Current, image.Dictionary, resources) { InlineData = data });
                    }

                    break;

                case PdfOperator.PaintXObject:
                    PaintXObject((PdfName)operands[0].Value!, resources, depth);
                    break;

                case PdfOperator.PaintShading:
                    PaintShading((PdfName)operands[0].Value!, resources);
                    break;

                case PdfOperator.BeginMarkedContent or PdfOperator.BeginMarkedContentWithProperties or PdfOperator.EndMarkedContent or PdfOperator.MarkedPoint
                    or PdfOperator.MarkedPointWithProperties:
                    ApplyMarkedContent(info.Operator, operands, resources);
                    break;

                case PdfOperator.SetExtendedState:
                    var name = (PdfName)operands[0].Value!;
                    if (_store.Resolve(XObjectDispatch.FindResource(_store, resources, "ExtGState"u8, name)) is PdfDictionary extended)
                    {
                        ExtGState.Apply(extended, State, _store);
                    }
                    else
                    {
                        ContentParser.ReportSkipped(_guard, name.Text);
                    }

                    break;

                case PdfOperator.SetGlyphWidth or PdfOperator.SetGlyphWidthAndBounds:
                    SetGlyph(operands);
                    break;

                default:
                    if (!ApplyPath(info.Operator, operands) && !ApplyState(info.Operator, operands) && !ApplyText(info.Operator, operands, resources) && !_isUncolored)
                    {
                        _ = _colors.TryApply(info, operands, State, resources, baseMatrix);
                    }

                    break;
            }
        }
    }

    // Construction, painting and clipping of paths.
    private bool ApplyPath(PdfOperator operation, ReadOnlySpan<ContentOperand> operands)
    {
        PdfMatrix matrix = State.Matrix;
        bool valid = true;
        switch (operation)
        {
            case PdfOperator.MoveTo:
                _path.MoveTo(matrix, operands[0].Number, operands[1].Number);
                break;

            case PdfOperator.LineTo:
                valid = _path.LineTo(matrix, operands[0].Number, operands[1].Number);
                break;

            case PdfOperator.CurveTo:
                valid = _path.CurveTo(matrix, Point(operands, 0), Point(operands, 2), Point(operands, 4));
                break;

            case PdfOperator.CurveToFirstImplied:
                valid = _path.CurveTo(matrix, null, Point(operands, 0), Point(operands, 2));
                break;

            case PdfOperator.CurveToSecondImplied:
                valid = _path.CurveTo(matrix, Point(operands, 0), Point(operands, 2), Point(operands, 2));
                break;

            case PdfOperator.ClosePath:
                valid = _path.Close();
                break;

            case PdfOperator.Rectangle:
                _path.Rectangle(matrix, operands[0].Number, operands[1].Number, operands[2].Number, operands[3].Number);
                break;

            case PdfOperator.Clip:
                _pendingClip = PdfFillRule.NonZero;
                break;

            case PdfOperator.ClipEvenOdd:
                _pendingClip = PdfFillRule.EvenOdd;
                break;

            case PdfOperator.EndPath:
                PaintPath(null, stroke: false, close: false);
                break;

            case PdfOperator.Stroke:
                PaintPath(null, stroke: true, close: false);
                break;

            case PdfOperator.CloseStroke:
                PaintPath(null, stroke: true, close: true);
                break;

            case PdfOperator.Fill:
                PaintPath(PdfFillRule.NonZero, stroke: false, close: false);
                break;

            case PdfOperator.FillEvenOdd:
                PaintPath(PdfFillRule.EvenOdd, stroke: false, close: false);
                break;

            case PdfOperator.FillStroke:
                PaintPath(PdfFillRule.NonZero, stroke: true, close: false);
                break;

            case PdfOperator.FillStrokeEvenOdd:
                PaintPath(PdfFillRule.EvenOdd, stroke: true, close: false);
                break;

            case PdfOperator.CloseFillStroke:
                PaintPath(PdfFillRule.NonZero, stroke: true, close: true);
                break;

            case PdfOperator.CloseFillStrokeEvenOdd:
                PaintPath(PdfFillRule.EvenOdd, stroke: true, close: true);
                break;

            default:
                return false;
        }

        if (!valid)
        {
            Recovered();
        }

        return true;
    }

    private static PdfPoint Point(ReadOnlySpan<ContentOperand> operands, int index)
    {
        return new PdfPoint(operands[index].Number, operands[index + 1].Number);
    }

    private void PaintPath(PdfFillRule? fill, bool stroke, bool close)
    {
        if (close)
        {
            _ = _path.Close();
        }

        bool finite = _path.IsFinite;
        PdfPath path = _path.Build();
        if (!finite)
        {
            // Coordinates beyond every page; nothing can be said about what is inside.
            Recovered();
            path = PdfPath.Empty;
        }

        GraphicsState state = State;
        PdfPaint? area = fill is null || state.Fill.IsNone ? null : state.Fill;
        PdfStroke? line = !stroke || state.Stroke.IsNone
            ? null
            : new PdfStroke(
                state.Stroke, state.StrokeAlpha, state.LineWidth, state.Matrix, state.LineCap, state.LineJoin, state.MiterLimit, state.Dash, state.StrokeAdjustment);
        if (!path.Verbs.IsEmpty && (area is not null || line is not null))
        {
            Add(new PathMark(state, _scopes.Current, path) { Fill = area, Rule = fill ?? PdfFillRule.NonZero, Stroke = line });
        }

        if (_pendingClip is { } rule)
        {
            // Section 8.5.4: the path is painted before it clips.
            _pendingClip = null;
            state.Clip = ClipChain.Intersect(state.Clip, path, rule);
        }
    }

    // The general graphics state.
    private bool ApplyState(PdfOperator operation, ReadOnlySpan<ContentOperand> operands)
    {
        GraphicsState state = State;
        double number = operands.IsEmpty ? 0 : operands[0].Number;
        bool valid = true;
        switch (operation)
        {
            case PdfOperator.Save:
                _stopped = !_states.TrySave();
                break;

            case PdfOperator.Restore:
                _states.Restore();
                break;

            case PdfOperator.ConcatMatrix:
                state.Matrix = new PdfMatrix(number, operands[1].Number, operands[2].Number, operands[3].Number, operands[4].Number, operands[5].Number) * state.Matrix;
                break;

            case PdfOperator.SetLineWidth:
                valid = number >= 0;
                state.LineWidth = valid ? number : state.LineWidth;
                break;

            case PdfOperator.SetLineCap:
                valid = number is 0 or 1 or 2;
                state.LineCap = valid ? (PdfLineCap)number : state.LineCap;
                break;

            case PdfOperator.SetLineJoin:
                valid = number is 0 or 1 or 2;
                state.LineJoin = valid ? (PdfLineJoin)number : state.LineJoin;
                break;

            case PdfOperator.SetMiterLimit:
                valid = number > 0;
                state.MiterLimit = valid ? number : state.MiterLimit;
                break;

            case PdfOperator.SetDash:
                state.Dash = StateValues.ReadDash((PdfArray)operands[0].Value!, operands[1].Number, _store.Resolve, out bool recovered);
                valid = !recovered;
                break;

            case PdfOperator.SetRenderingIntent:
                state.Intent = StateValues.ReadIntent((PdfName)operands[0].Value!);
                break;

            case PdfOperator.SetFlatness:
                valid = number is >= 0 and <= 100;
                state.Flatness = valid ? number : state.Flatness;
                break;

            default:
                return false;
        }

        if (!valid)
        {
            Recovered();
        }

        return true;
    }

    // The operators of text that change the graphics state.
    private bool ApplyText(PdfOperator operation, ReadOnlySpan<ContentOperand> operands, PdfDictionary resources)
    {
        GraphicsState state = State;
        double number = operands.IsEmpty ? 0 : operands[0].Number;
        switch (operation)
        {
            case PdfOperator.SetCharacterSpacing:
                state.Text = state.Text with { CharacterSpacing = number };
                return true;

            case PdfOperator.SetWordSpacing:
                state.Text = state.Text with { WordSpacing = number };
                return true;

            case PdfOperator.SetHorizontalScaling:
                state.Text = state.Text with { HorizontalScaling = number };
                return true;

            case PdfOperator.SetLeading:
                state.Text = state.Text with { Leading = number };
                return true;

            case PdfOperator.MoveTextSetLeading:
                state.Text = state.Text with { Leading = -operands[1].Number };
                return true;

            case PdfOperator.NextLineShowTextSpaced:
                state.Text = state.Text with { WordSpacing = number, CharacterSpacing = operands[1].Number };
                return true;

            case PdfOperator.SetTextRise:
                state.Text = state.Text with { Rise = number };
                return true;

            case PdfOperator.SetTextRendering:
                if (number is >= 0 and <= MaxRenderingMode && number == Math.Floor(number))
                {
                    state.Text = state.Text with { RenderingMode = (int)number };
                }
                else
                {
                    Recovered();
                }

                return true;

            case PdfOperator.SetFont:
                var name = (PdfName)operands[0].Value!;
                PdfObject? font = XObjectDispatch.FindResource(_store, resources, "Font"u8, name);
                if (_store.Resolve(font) is PdfDictionary dictionary)
                {
                    state.Text = state.Text with { Font = dictionary, FontReference = font as PdfReference, FontSize = operands[1].Number };
                }
                else
                {
                    ContentParser.ReportSkipped(_guard, name.Text);
                }

                return true;

            default:
                return false;
        }
    }

    private void ApplyMarkedContent(PdfOperator operation, ReadOnlySpan<ContentOperand> operands, PdfDictionary resources)
    {
        if (operation == PdfOperator.EndMarkedContent)
        {
            _scopes.End();
            return;
        }

        var tag = (PdfName)operands[0].Value!;
        PdfObject? properties = operands.Length > 1 ? operands[1].Value : null;
        if (properties is PdfName name)
        {
            // The sequence is there also when its properties are missing; its end would close another one otherwise.
            properties = XObjectDispatch.FindResource(_store, resources, "Properties"u8, name);
            if (properties is null)
            {
                ContentParser.ReportSkipped(_guard, name.Text);
            }
        }

        if (operation is PdfOperator.BeginMarkedContent or PdfOperator.BeginMarkedContentWithProperties)
        {
            _scopes.Begin(tag, properties);
        }
        else
        {
            _points.Add(new MarkedPoint(tag, _store.Resolve(properties).AsDictionary(), _marks.Count));
        }
    }

    // d0 and d1. Only the first counts, and on a page neither means anything.
    private void SetGlyph(ReadOnlySpan<ContentOperand> operands)
    {
        if (_isNested && _glyph is null)
        {
            PdfRectangle? bounds = operands.Length == 6 ? PdfRectangle.Around([Point(operands, 2), Point(operands, 4)]) : null;
            _glyph = new PdfGlyphMetrics(operands[0].Number, bounds);
            if (bounds is not null)
            {
                // The glyph has one color, the fill of the text (FR-IMP-191), so its lines have it too.
                _isUncolored = true;
                State.Stroke = State.Fill;
            }
        }
    }

    private void PaintXObject(PdfName name, PdfDictionary resources, int depth)
    {
        PdfXObjectKind kind = XObjectDispatch.Find(_store, resources, name, out PdfStream? stream);
        if (kind == PdfXObjectKind.None)
        {
            ContentParser.ReportSkipped(_guard, name.Text);
            return;
        }

        if (!_document.OptionalContent.IsVisible(stream!.Dictionary.Get("OC"u8)))
        {
            _document.OptionalContent.ReportHidden();
        }
        else if (kind == PdfXObjectKind.Image)
        {
            Add(new ImageMark(State, _scopes.Current, stream.Dictionary, resources) { Stream = stream });
        }
        else
        {
            PaintForm(stream, resources, depth + 1);
        }
    }

    private void PaintForm(PdfStream stream, PdfDictionary resources, int depth)
    {
        if (_guard.Check(_store.Limits[PdfLimitKind.MaxFormDepth], depth) == LimitDecision.Clamp || !RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            return;
        }

        // Streams are indirect objects, so a form that paints itself is found by its reference.
        if (stream.Reference is not { } reference || !_openForms.Add(reference))
        {
            Recovered();
            return;
        }

        int state = _states.Enter();
        (int, int) scope = _scopes.Enter();
        PathBuilder path = _path;
        PdfFillRule? clip = _pendingClip;
        _path = new PathBuilder();
        _pendingClip = null;

        PdfMatrix matrix = PdfMatrix.Read(stream.Dictionary.Get("Matrix"u8), _store.Resolve) ?? PdfMatrix.Identity;
        State.Matrix = matrix * State.Matrix;
        if (PdfRectangle.Read(stream.Dictionary.Get("BBox"u8), _store.Resolve) is { } box)
        {
            State.Clip = ClipChain.Intersect(State.Clip, PdfPath.FromRectangle(box, State.Matrix), PdfFillRule.NonZero);
        }

        PdfDictionary own = _store.Resolve(stream.Dictionary.Get("Resources"u8)).AsDictionary() ?? resources;
        Run(ReadForm(reference, stream), own, State.Matrix, depth);

        _path = path;
        _pendingClip = clip;
        _ = _openForms.Remove(reference);
        _scopes.Leave(scope);
        _states.Leave(state);
    }

    private ReadOnlyMemory<byte> ReadForm(PdfReference reference, PdfStream stream)
    {
        if (!_forms.TryGetValue(reference, out ReadOnlyMemory<byte> content))
        {
            content = _document.Streams.Decode(stream).Data;
            if (_cachedFormBytes + content.Length <= MaxCachedFormBytes)
            {
                _cachedFormBytes += content.Length;
                _forms.Add(reference, content);
            }
        }

        return content;
    }

    private void PaintShading(PdfName name, PdfDictionary resources)
    {
        PdfObject shading = _store.Resolve(XObjectDispatch.FindResource(_store, resources, "Shading"u8, name));
        PdfDictionary? dictionary = shading.AsDictionary() ?? shading.AsStream()?.Dictionary;
        if (dictionary is null)
        {
            ContentParser.ReportSkipped(_guard, name.Text);
            return;
        }

        GraphicsState state = State;
        if (PdfRectangle.Read(dictionary.Get("BBox"u8), _store.Resolve) is { } box)
        {
            state = state.Clone();
            state.Clip = ClipChain.Intersect(state.Clip, PdfPath.FromRectangle(box, state.Matrix), PdfFillRule.NonZero);
        }

        Add(new ShadingMark(state, _scopes.Current, shading, resources));
    }

    private void Add(PageMark mark)
    {
        if (!_scopes.IsVisible)
        {
            _document.OptionalContent.ReportHidden();
        }
        else if (State.Matrix.IsInvertible)
        {
            _marks.Add(mark);
        }
    }

    private void Recovered()
    {
        _guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
    }
}
