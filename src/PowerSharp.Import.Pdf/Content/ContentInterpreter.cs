// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Annotations;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Color.Functions;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Import.Pdf.Paint;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Import.Pdf.Text;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Pdf.Content;

/// <summary>
/// Interprets the content of pages (ISO 32000-2 sections 8 and 14.6, spec 31 section 4.7): it follows the graphics state and the marked content and records what is
/// painted. Damaged content is never an exception; an operator that cannot be applied is skipped (PS3107, PS3104).
/// </summary>
/// <remarks>
/// Text becomes one mark for each operator that shows it. A form is interpreted in place, or into a group mark when it
/// is a transparency group. The patterns and soft masks that marks use are interpreted when the first mark needs them. The operators of all of them count against
/// <see cref="PdfImportLimits.MaxOperatorsPerPage"/>.
/// </remarks>
internal sealed class ContentInterpreter
{
    // A form that is painted many times is decoded once, up to this size of all forms together.
    private const long MaxCachedFormBytes = 64 * 1024 * 1024;

    private readonly PdfDocument _document;
    private readonly PdfObjectStore _store;
    private readonly LimitGuard _guard;
    private readonly ColorOperators _colors;
    private readonly TilingPatterns _patterns;
    private readonly Transparency _transparency;
    private readonly TextOperators _text;
    private readonly TextMarkBuilder _textMarks;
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
    private PdfDictionary _resources = PdfDictionary.Empty;
    private int _depth;
    private int? _groupIndex;
    private FormInvocation? _form;

    /// <summary>Initializes an interpreter.</summary>
    /// <param name="document">The document.</param>
    /// <param name="fonts">The fonts of the document, or <see langword="null"/> for a factory without a font provider.</param>
    public ContentInterpreter(PdfDocument document, PdfFontFactory? fonts = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        _document = document;
        _store = document.Store;
        _guard = _store.Guard;
        var functions = new FunctionReader(_store, document.Streams);
        Spaces = new ColorSpaceReader(document, functions);
        Shadings = new ShadingReader(document, Spaces, functions);
        _colors = new ColorOperators(_store, Spaces);
        _patterns = new TilingPatterns(document, this, Shadings);
        _transparency = new Transparency(document, this);
        _text = new TextOperators(_store);
        _textMarks = new TextMarkBuilder(document, this, fonts ?? new PdfFontFactory(_store, document.Streams));
        _states = new GraphicsStateStack(_guard, _store.Limits);
        _scopes = new MarkedContentStack(document);
    }

    /// <summary>Gets the color spaces of the document.</summary>
    public ColorSpaceReader Spaces { get; }

    /// <summary>Gets the reader of the shadings.</summary>
    public ShadingReader Shadings { get; }

    /// <summary>Gets the graphics state at the end of the content that was interpreted last, for tests.</summary>
    public GraphicsState State => _states.Current;

    /// <summary>Interprets a page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="annotations">Which appearances of annotations are painted over the page.</param>
    /// <param name="skipsNotes">Whether the icons of notes are left out.</param>
    /// <returns>What it paints.</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">A limit that throws is exceeded.</exception>
    /// <exception cref="OperationCanceledException">The import is cancelled.</exception>
    public PageContent Interpret(PdfPage page, PdfAnnotationPolicy annotations = PdfAnnotationPolicy.None, bool skipsNotes = false)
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
        _depth = 0;
        _groupIndex = null;
        _form = null;
        _openForms.Clear();
        _patterns.Clear();
        _transparency.Clear();
        Shadings.Clear();
        _text.Position = new TextPosition();
        _textMarks.Clear();

        MarkedContentStack.State mark = _scopes.Enter(page.Dictionary);
        Run(page.ReadContent(_document.Streams), page.Resources, PdfMatrix.Identity);
        if (!_stopped)
        {
            _states.CloseOpen();
            _scopes.Leave(mark);
            PaintAppearances(page, annotations, skipsNotes);
        }

        return new PageContent(page, _marks, _points, _operators, _stopped);
    }

    private void PaintAppearances(PdfPage page, PdfAnnotationPolicy policy, bool skipsNotes)
    {
        GraphicsStateStack states = _states;
        foreach (PlacedAppearance appearance in AppearanceFlattener.Read(page, _document, policy, skipsNotes))
        {
            if (_stopped)
            {
                break;
            }

            _states = new GraphicsStateStack(_guard, _store.Limits, new GraphicsState { Matrix = appearance.Matrix });
            _ = PaintForm(appearance.Form, isGroup: true);
        }

        _states = states;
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
        return Isolate(
            start, isUncolored, () => Run(stream.Reference is { } reference ? ReadForm(reference, stream) : _document.Streams.Decode(stream).Data, resources, State.Matrix));
    }

    /// <summary>Interprets a form on its own: the group of a soft mask.</summary>
    /// <param name="form">The form.</param>
    /// <param name="start">The state to start with, which is not changed.</param>
    /// <returns>What the form paints, or <see langword="null"/> when it is being interpreted already, or nested too deeply.</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">A limit that throws is exceeded.</exception>
    /// <exception cref="OperationCanceledException">The import is cancelled.</exception>
    public PageContent? InterpretForm(PdfFormXObject form, GraphicsState start)
    {
        ArgumentNullException.ThrowIfNull(form);
        ArgumentNullException.ThrowIfNull(start);
        bool painted = false;
        PageContent content = Isolate(start, false, () => painted = PaintForm(form, isGroup: false));
        return painted ? content : null;
    }

    // Runs content with everything that belongs to a page put aside.
    private PageContent Isolate(GraphicsState start, bool isUncolored, Action run)
    {
        (GraphicsStateStack states, MarkedContentStack scopes, List<PageMark> marks, List<MarkedPoint> points) = (_states, _scopes, _marks, _points);
        (PathBuilder path, PdfFillRule? clip, bool stopped, bool nested, bool uncolored, PdfGlyphMetrics? glyph) = (_path, _pendingClip, _stopped, _isNested, _isUncolored, _glyph);
        int? group = _groupIndex;
        TextPosition position = _text.Position;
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
            _groupIndex = null;
            _text.Position = new TextPosition();
            MarkedContentStack.State mark = _scopes.Enter();
            if (RuntimeHelpers.TryEnsureSufficientExecutionStack())
            {
                run();
            }
            else
            {
                Recovered();
            }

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
            _groupIndex = group;
            _text.Position = position;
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

    private void Run(ReadOnlyMemory<byte> content, PdfDictionary resources, PdfMatrix baseMatrix)
    {
        PdfDictionary outer = _resources;
        _resources = resources;
        Read(content, resources, baseMatrix);
        _resources = outer;
    }

    private void Read(ReadOnlyMemory<byte> content, PdfDictionary resources, PdfMatrix baseMatrix)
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
                        Add(new ImageMark(Prepare(IsStencil(image.Dictionary), false), _scopes.Current, image.Dictionary, resources) { InlineData = data });
                    }

                    break;

                case PdfOperator.PaintXObject:
                    PaintXObject((PdfName)operands[0].Value!, resources);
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

        GraphicsState state = path.Verbs.IsEmpty ? State : Prepare(fill is not null, stroke);
        PdfPaint? area = fill is null || state.Fill.IsNone ? null : state.Fill;
        PdfStroke? line = !stroke || state.Stroke.IsNone
            ? null
            : PdfStroke.From(state);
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

    private bool ApplyText(PdfOperator operation, ReadOnlySpan<ContentOperand> operands, PdfDictionary resources)
    {
        if (!_text.TryApply(operation, operands, State, resources, out PdfObject? shown))
        {
            return false;
        }

        if (shown is not null)
        {
            int mode = State.Text.RenderingMode;
            GraphicsState state = Prepare(RenderModes.Fills(mode), RenderModes.Strokes(mode));
            if (_textMarks.Build(shown, _text.Position, state, _scopes.Current, _scopes.IsVisible, resources) is { } mark)
            {
                Add(mark);
            }
            else if (!_scopes.IsVisible)
            {
                _document.OptionalContent.ReportHidden();
            }

            _stopped |= _textMarks.IsFull;
        }

        return true;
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
            _points.Add(new MarkedPoint(tag, _store.Resolve(properties).AsDictionary(), _groupIndex ?? _marks.Count));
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

    private void PaintXObject(PdfName name, PdfDictionary resources)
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
            Add(new ImageMark(Prepare(IsStencil(stream.Dictionary), false), _scopes.GetScope(stream.Dictionary), stream.Dictionary, resources) { Stream = stream });
        }
        else
        {
            _ = PaintForm(PdfFormXObject.Read(stream, resources, _store), isGroup: true);
        }
    }

    // False when the form was not interpreted.
    private bool PaintForm(PdfFormXObject form, bool isGroup)
    {
        if (_guard.Check(_store.Limits[PdfLimitKind.MaxFormDepth], _depth + 1L) == LimitDecision.Clamp || !RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            return false;
        }

        PdfTransparencyGroup? group = isGroup ? form.Group : null;
        if (group is not null)
        {
            // Before the form counts as open, because its group can be its mask too.
            _ = Prepare(false, false);
        }

        // Streams are indirect objects, so a form that paints itself is found by its reference.
        if (form.Stream.Reference is not { } reference || !_openForms.Add(reference))
        {
            Recovered();
            return false;
        }

        List<PageMark> marks = _marks;
        int? groupIndex = _groupIndex;
        if (group is not null)
        {
            if (group.IsKnockout)
            {
                _guard.Aggregator?.Report(DiagnosticDescriptors.PdfTransparencyApproximated);
            }
        }

        _depth++;
        FormInvocation? outer = _form;
        _form = new FormInvocation(outer);
        int state = _states.Enter();
        MarkedContentStack.State scope = _scopes.Enter(form.Stream.Dictionary);
        PathBuilder path = _path;
        PdfFillRule? clip = _pendingClip;
        _path = new PathBuilder();
        _pendingClip = null;
        TextPosition position = _text.Position;
        _text.Position = new TextPosition();

        State.Matrix = form.Matrix * State.Matrix;
        if (form.Box is { } box)
        {
            State.Clip = ClipChain.Intersect(State.Clip, PdfPath.FromRectangle(box, State.Matrix), PdfFillRule.NonZero);
        }

        if (group is not null)
        {
            // Section 11.6.6: what the state says about transparency is for the group as a whole.
            _marks = [];
            _groupIndex ??= marks.Count;
            State.BlendMode = PdfBlendMode.Normal;
            State.StrokeAlpha = 1;
            State.FillAlpha = 1;
            State.SoftMask = null;
        }

        Run(ReadForm(reference, form.Stream), form.Resources, State.Matrix);

        _path = path;
        _pendingClip = clip;
        _text.Position = position;
        _ = _openForms.Remove(reference);
        _scopes.Leave(scope);
        _states.Leave(state);
        _depth--;
        _form = outer;
        if (group is not null)
        {
            List<PageMark> inner = _marks;
            _marks = marks;
            _groupIndex = groupIndex;
            if (inner.Count != 0)
            {
                Add(new GroupMark(State, _scopes.Current, inner, group.IsIsolated));
            }
        }

        return true;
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
        if (Shadings.Read(XObjectDispatch.FindResource(_store, resources, "Shading"u8, name), resources) is not { } shading)
        {
            ContentParser.ReportSkipped(_guard, name.Text);
            return;
        }

        GraphicsState state = Prepare(false, false);
        if (shading.Box is { } box)
        {
            state = state.Clone();
            state.Clip = ClipChain.Intersect(state.Clip, PdfPath.FromRectangle(box, state.Matrix), PdfFillRule.NonZero);
        }

        Add(new ShadingMark(state, _scopes.Current, shading));
    }

    private bool IsStencil(PdfDictionary image)
    {
        return _store.Resolve(image.Get("ImageMask"u8)).AsBoolean() == true;
    }

    // Reads the soft mask and the patterns that the next mark takes from the state.
    private GraphicsState Prepare(bool fill, bool stroke)
    {
        GraphicsState state = State;
        if (_scopes.IsVisible)
        {
            state.SoftMask = state.SoftMask is { } mask ? _transparency.Resolve(mask, _resources) : null;
            state.Fill = fill ? _patterns.Resolve(state.Fill, _resources) : state.Fill;
            state.Stroke = stroke ? _patterns.Resolve(state.Stroke, _resources) : state.Stroke;
        }

        return state;
    }

    private void Add(PageMark mark)
    {
        if (!_scopes.IsVisible)
        {
            _document.OptionalContent.ReportHidden();
        }
        else if (State.Matrix.IsInvertible)
        {
            mark.Form ??= _form;
            _marks.Add(mark);
        }
    }

    private void Recovered()
    {
        _guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
    }
}
