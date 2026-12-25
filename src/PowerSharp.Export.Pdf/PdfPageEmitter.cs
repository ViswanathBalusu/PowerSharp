// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Threading;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Images;
using PowerSharp.Export.Pdf.Reuse;
using PowerSharp.Export.Pdf.Shading;
using PowerSharp.Export.Pdf.Structure;
using PowerSharp.Export.Pdf.Transparency;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf;

/// <summary>
/// Translates one display list into the operators of one page content stream (spec 27 section 3.1 "page emitter", FR-PDF-050,
/// FR-PDF-059 to FR-PDF-065, SR-PDF-020 to SR-PDF-031): it walks the commands in order, mirrors the scoped commands with the scopes of a
/// <see cref="PdfContentWriter"/>, and names the resources it uses in a <see cref="PdfResourceScope"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Dispatch.</b> Every opcode of the display list has a branch. What the writer core can draw today is written: transforms and clips
/// (FR-PDF-051, FR-PDF-052), fills and strokes with opaque solid paints (FR-PDF-054, FR-PDF-055) including the merged <c>B</c> of a fill
/// followed by a stroke of the same path (FR-PDF-058), the page background (FR-PDF-014, without its artifact while artifacts are
/// ignored), sub-lists under their matrix, as <c>Do</c> of a Form XObject when the document draws the sub-list more than once and else
/// inlined (FR-PDF-061, FR-PDF-131, SR-PDF-028; <see cref="FormXObjectRegistry"/>), fills and strokes with a pattern paint as colored tiling patterns whose matrix is the paint transform times the CTM at the point of use (FR-PDF-130, SR-PDF-045; <see cref="TilingPatternWriter"/>, tiles that are sub-lists or images), fills and strokes with a linear, radial or rectangle gradient as shadings
/// through the <see cref="NonSolidPaintRouter"/> of the document (S27.06: strokes as their filled outline, FR-PDF-119), and layers that change
/// nothing but the clip. A paint that is fully transparent draws nothing. Structure tags, artifacts, links and element annotations draw
/// nothing and are ignored until their stories land (tagging S27.16, links S27.12); their scopes are still checked for balance.
/// </para>
/// <para>
/// A construct whose writer belongs to a later story throws <see cref="NotSupportedException"/> naming that story, so the output is never
/// silently different from the display list: solid paints with an alpha between 0 and 1 unless the content writer is given the ExtGStates of T27.04.01 (the registry of T27.05.01 provides them), other
/// paints (gradients without a router, and the gradients that <see cref="GradientFillWriter"/> leaves to later stories, S27.06), layers with opacity, a blend mode, a soft mask, effects or a composite
/// operator without the writers of S27.05, pictures and image tiles of patterns without a materializer, glyph runs and glyph clips without a <see cref="Text.PdfTextWriter"/> (S27.10), and nesting
/// deeper than the profile allows (raster islands with <c>PS2707</c>, FR-PDF-066, T27.15.04).
/// </para>
/// <para>
/// <b>Raster islands.</b> A <c>DrawImage</c> whose image is an <see cref="IslandImageResource"/>, which the shared planner puts in place of
/// what PDF cannot express (effects, composite operators, shape and sweep gradients), is drawn by the <see cref="RasterIslandWriter"/> of the
/// emitter (T27.05.05, FR-PDF-096): an image with a soft mask at the island bounds, followed by the invisible text of the glyph runs inside it.
/// Pictures and image paints are written by the <see cref="PdfPictureWriter"/> of the document (S27.08, T27.07.03).
/// </para>
/// <para>
/// <b>Marked content (FR-PDF-065).</b> <see cref="BeginMarkedContent"/> and <see cref="EndMarkedContent"/> write <c>BMC</c> and
/// <c>EMC</c>; <see cref="BeginTextObject"/> and <see cref="EndTextObject"/> write <c>BT</c> and <c>ET</c>. Marked content may not start
/// or end inside a text object, and every sequence must be closed before the page ends, so the sequences of a content stream are
/// balanced and enclose whole text objects. The tagging and text stories write through these methods.
/// </para>
/// <para>An instance writes one page and is not thread-safe.</para>
/// </remarks>
internal sealed partial class PdfPageEmitter
{
    /// <summary>The deepest chain of sub-lists that is inlined; the display-list builder allows 32 by default.</summary>
    public const int MaxSubListDepth = 64;

    private readonly PdfContentWriter _content;
    private readonly List<OpenScope> _scopes = [];
    private readonly FormXObjectRegistry? _forms;
    private readonly TilingPatternWriter? _patterns;
    private readonly LayerWriter? _layers;
    private readonly RasterIslandWriter? _islands;
    private readonly NonSolidPaintRouter? _paints;
    private readonly PatternIslandWriter? _patternIslands;
    private DisplayList? _page;
    private PdfMatrix? _baseToPage;
    private float _scaledOpacity = 1f;
    private int _markedContentDepth;
    private bool _inTextObject;

    /// <summary>Creates an emitter.</summary>
    /// <param name="content">The writer of the page content stream; nothing may have been written to it.</param>
    /// <param name="resources">The resources of the page, which the emitter fills with what the content stream names.</param>
    /// <param name="forms">The registry that decides which sub-lists are Form XObjects (T27.07.01), or <see langword="null"/> to inline every sub-list.</param>
    /// <param name="patterns">The writer of the tiling patterns (T27.07.02), or <see langword="null"/> to refuse pattern paints.</param>
    /// <param name="layers">The writer of the layer groups (T27.05.02), or <see langword="null"/> to refuse layers that need one (an opacity below 1, a blend mode, a soft mask).</param>
    /// <param name="islands">The writer of the raster islands (T27.05.05), or <see langword="null"/> for <see cref="LayerWriter.Islands"/> of <paramref name="layers"/>; without either, islands are refused.</param>
    /// <param name="paints">The router of the gradient paints (S27.06), or <see langword="null"/> for <see cref="LayerWriter.Paints"/> of <paramref name="layers"/>; without either, gradients are refused.</param>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> or <paramref name="resources"/> is <see langword="null"/>.</exception>
    public PdfPageEmitter(
        PdfContentWriter content,
        PdfResourceScope resources,
        FormXObjectRegistry? forms = null,
        TilingPatternWriter? patterns = null,
        LayerWriter? layers = null,
        RasterIslandWriter? islands = null,
        NonSolidPaintRouter? paints = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(resources);
        _content = content;
        Resources = resources;
        _forms = forms;
        _patterns = patterns;
        _layers = layers;
        _islands = islands ?? layers?.Islands;
        _paints = paints ?? layers?.Paints;
        _patternIslands = layers?.PatternIslands;
        _text = layers?.Text;
    }

    private enum ScopeKind : byte
    {
        Transform,
        Clip,
        GlyphClip,

        // A layer that is written in place; its clip, when it has one, is the scope of the second kind.
        Layer,
        ClippedLayer,
        Tag,
        Artifact,
        Element,
    }

    /// <summary>Gets where the content stream is on the page, which the size of pattern tiles is measured on (FR-PDF-134).</summary>
    public StreamPlacement Placement { get; init; } = StreamPlacement.Unknown;

    /// <summary>Gets a value indicating whether a translucent page background is blended with the white of the paper, as PDF/A-1 needs (FR-PDF-102).</summary>
    public bool IsBackgroundOpaque { get; init; }

    /// <summary>Gets the resources that the content stream names.</summary>
    public PdfResourceScope Resources { get; }

    /// <summary>Gets the number of open marked-content sequences.</summary>
    public int MarkedContentDepth => _markedContentDepth;

    /// <summary>Gets a value that tells whether a text object (<c>BT</c>) is open.</summary>
    public bool InTextObject => _inTextObject;

    /// <summary>
    /// Writes the page: the flip <c>1 0 0 -1 0 H cm</c> (FR-PDF-050), the background, every command in order, and the end of the stream.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="ct">Checked before every command.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The page size is not positive, the scopes of the commands are not balanced, or sub-lists nest deeper than <see cref="MaxSubListDepth"/>.</exception>
    /// <exception cref="NotSupportedException">The page uses a construct whose writer belongs to a later story (see the remarks of the class).</exception>
    /// <exception cref="InvalidOperationException">The emitter has written a page already, or marked content is still open at the end.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public void EmitPage(DisplayList page, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (_page is not null)
        {
            throw new InvalidOperationException("A page emitter writes one page.");
        }

        if (!(page.PageSize.Width > 0f && page.PageSize.Height > 0f))
        {
            throw new ArgumentException("A PDF page needs a positive width and height.", nameof(page));
        }

        _page = page;

        // The flip is the first operator, so the default user space maps to page space by the same reflection.
        _baseToPage = new PdfMatrix(1, 0, 0, -1, 0, page.PageSize.Height);
        _content.BeginPage(page.PageSize.Height);
        if (page.Background is { } background && Visible(background, "a page background"))
        {
            // FR-PDF-014: a full-page rectangle first, in a Background artifact, which needs its bounds in the space of the page (y up).
            var rectangle = new PathBuilder()
                .MoveTo(Vector2.Zero)
                .LineTo(new Vector2(page.PageSize.Width, 0f))
                .LineTo(new Vector2(page.PageSize.Width, page.PageSize.Height))
                .LineTo(new Vector2(0f, page.PageSize.Height))
                .Close()
                .ToPath();
            _content.WriteNameOperand("Artifact"u8);
            _content.WriteSerializedOperand(Encoding.ASCII.GetBytes(string.Create(
                CultureInfo.InvariantCulture,
                $"<</Type/Background/BBox[0 0 {(decimal)page.PageSize.Width:0.####} {(decimal)page.PageSize.Height:0.####}]>>")));
            _content.WriteOperator("BDC"u8);
            _content.FillPath(rectangle, FillRule.NonZero, IsBackgroundOpaque ? OnPaper(background) : background);
            _content.WriteOperator("EMC"u8);
        }

        EmitCommands(page.Commands, page.Payloads, 0, ct);
        Tags?.EndContent();
        if (_markedContentDepth != 0 || _inTextObject)
        {
            throw new InvalidOperationException("A marked-content sequence or a text object is still open at the end of the page.");
        }

        _content.Finish();
    }

    private static ColorF OnPaper(ColorF color)
    {
        float paper = 1f - color.A;
        return new ColorF((color.R * color.A) + paper, (color.G * color.A) + paper, (color.B * color.A) + paper, 1f);
    }

    /// <summary>Opens a text object with <c>BT</c>; scopes that are not written yet are written first.</summary>
    /// <exception cref="InvalidOperationException">A text object is open already.</exception>
    public void BeginTextObject()
    {
        if (_inTextObject)
        {
            throw new InvalidOperationException("Text objects do not nest.");
        }

        _content.WriteOperator("BT"u8);
        _inTextObject = true;
    }

    /// <summary>Closes the text object with <c>ET</c>.</summary>
    /// <exception cref="InvalidOperationException">No text object is open.</exception>
    public void EndTextObject()
    {
        if (!_inTextObject)
        {
            throw new InvalidOperationException("No text object is open.");
        }

        _content.WriteOperator("ET"u8);
        _inTextObject = false;
    }

    /// <summary>Opens a marked-content sequence with <c>/tag BMC</c> (ISO 32000-2 section 14.6), outside any text object (FR-PDF-065).</summary>
    /// <param name="tag">The tag, a name without the solidus, such as <c>Artifact</c>.</param>
    /// <exception cref="ArgumentException">The tag is not a valid name.</exception>
    /// <exception cref="InvalidOperationException">A text object is open.</exception>
    public void BeginMarkedContent(ReadOnlySpan<byte> tag)
    {
        RequireOutsideText();
        _content.WriteNameOperand(tag);
        _content.WriteOperator("BMC"u8);
        _markedContentDepth++;
    }

    /// <summary>Closes the innermost marked-content sequence with <c>EMC</c>, outside any text object (FR-PDF-065).</summary>
    /// <exception cref="InvalidOperationException">No sequence is open, or a text object is open.</exception>
    public void EndMarkedContent()
    {
        RequireOutsideText();
        if (_markedContentDepth == 0)
        {
            throw new InvalidOperationException("No marked-content sequence is open.");
        }

        _content.WriteOperator("EMC"u8);
        _markedContentDepth--;
    }

    private static NotSupportedException NotYet(string construct, string owner)
    {
        return new NotSupportedException(construct + " cannot be written to PDF yet; it needs " + owner + ".");
    }

    private static string PaintOwner(PaintKind kind)
    {
        return kind switch
        {
            PaintKind.LinearGradient or PaintKind.RadialGradient or PaintKind.RectGradient or PaintKind.ShapeGradient or PaintKind.SweepGradient
                => "the shadings of S27.06",
            _ => "the patterns and image paints of S27.07",
        };
    }

    // Opaque colors draw, fully transparent ones draw nothing; anything between needs an ExtGState, which the content writer
    // applies when its settings give it the opacity states (T27.04.01) and which is refused otherwise.
    private bool Visible(ColorF color, string what)
    {
        if (color.A >= 1f)
        {
            return true;
        }

        if (color.A <= 0f)
        {
            return false;
        }

        if (_content.AppliesColorAlpha)
        {
            return true;
        }

        throw NotYet("The alpha of " + what, "the ExtGState of T27.04.01 and T27.05.01");
    }

    // The color of a solid paint, or an exception that names the story of any other paint.
    private static ColorF SolidColor(Paint paint)
    {
        return paint is SolidPaint solid ? solid.Color : throw NotYet("A paint of kind " + paint.Kind.ToString(), PaintOwner(paint.Kind));
    }

    private void RequireOutsideText()
    {
        if (_inTextObject)
        {
            throw new InvalidOperationException("Marked content must enclose whole text objects; it cannot start or end inside BT and ET.");
        }
    }

    private void EmitCommands(ReadOnlySpan<Command> commands, CommandPayloads payloads, int depth, CancellationToken ct)
    {
        DisplayList page = _page!;
        int scopesAtStart = _scopes.Count;
        for (int index = 0; index < commands.Length; index++)
        {
            ct.ThrowIfCancellationRequested();
            Command command = commands[index];
            if (Tags is not null)
            {
                MarkContent(command, payloads);
            }

            switch (command.Opcode)
            {
                case Opcode.PushTransform:
                    if (!_content.TryPushTransform(command.AsPushTransform(payloads).Transform))
                    {
                        throw DepthLimit();
                    }

                    Open(ScopeKind.Transform);
                    break;
                case Opcode.PopTransform:
                    Close(ScopeKind.Transform, command, index, scopesAtStart);
                    _content.PopTransform();
                    break;
                case Opcode.PushClip:
                    {
                        PushClipView clip = command.AsPushClip();
                        if (!_content.TryPushClip(page.Resources[clip.Path], clip.FillRule))
                        {
                            throw DepthLimit();
                        }

                        Open(ScopeKind.Clip);
                        break;
                    }

                case Opcode.PushClipGlyphs:
                    PushClipGlyphs(command.AsPushClipGlyphs().GlyphRun, commands, payloads, index);
                    break;
                case Opcode.PopClip:
                    if (Close(ScopeKind.Clip, command, index, scopesAtStart).Kind == ScopeKind.GlyphClip)
                    {
                        _content.RestoreState();
                    }
                    else
                    {
                        _content.PopClip();
                    }

                    break;
                case Opcode.PushLayer:
                    index = PushLayer(command.AsPushLayer(payloads).Parameters, commands, payloads, index, depth, ct);
                    break;
                case Opcode.PopLayer:
                    {
                        OpenScope closed = Close(ScopeKind.Layer, command, index, scopesAtStart);
                        if (closed.Kind == ScopeKind.ClippedLayer)
                        {
                            _content.PopClip();
                        }

                        if (closed.ScalesOpacity)
                        {
                            _scaledOpacity = 1f;
                        }

                        break;
                    }
                case Opcode.FillPath:
                    if (TryFillAndStroke(command, commands, index))
                    {
                        index++;
                    }
                    else
                    {
                        FillPathView fill = command.AsFillPath();
                        Paint fillPaint = page.Resources[fill.Paint];
                        if (fillPaint is PatternPaint fillPattern && _patterns is not null)
                        {
                            FillWithPattern(page.Resources[fill.Path], fill.FillRule, fillPattern, depth, ct);
                            break;
                        }

                        if (fillPaint is ImagePaint fillImage && _islands?.Images is { } fillPictures)
                        {
                            PaintWithImage(fillPictures, page.Resources[fill.Path], fill.FillRule, null, fillImage, depth, ct);
                            break;
                        }

                        if (DrawGradientAsPixels(page.Resources[fill.Path], fill.FillRule, null, fillPaint, ct))
                        {
                            break;
                        }

                        if (_paints is not null && NonSolidPaintRouter.Handles(fillPaint))
                        {
                            // S27.06: gradients become shadings, with the opacity of a layer written in place folded into the stops.
                            if (!_paints.TryFill(_content, Resources, page.Resources[fill.Path], fill.FillRule, fillPaint, _scaledOpacity))
                            {
                                throw DepthLimit();
                            }

                            break;
                        }

                        ColorF color = Scaled(SolidColor(fillPaint));
                        if (Visible(color, "a fill"))
                        {
                            _content.FillPath(page.Resources[fill.Path], fill.FillRule, color);
                        }
                    }

                    break;
                case Opcode.StrokePath:
                    {
                        StrokePathView stroke = command.AsStrokePath();
                        Paint strokePaint = page.Resources[stroke.Paint];
                        if (DrawStrokeAsPixels(page.Resources[stroke.Path], page.Resources[stroke.Stroke], strokePaint, ct))
                        {
                            break;
                        }

                        if (strokePaint is PatternPaint strokePattern && _patterns is not null)
                        {
                            StrokeWithPattern(page.Resources[stroke.Path], page.Resources[stroke.Stroke], strokePattern, depth, ct);
                            break;
                        }

                        if (strokePaint is ImagePaint strokeImage && _islands?.Images is { } strokePictures)
                        {
                            PaintWithImage(strokePictures, page.Resources[stroke.Path], default, page.Resources[stroke.Stroke], strokeImage, depth, ct);
                            break;
                        }

                        if (_paints is not null && NonSolidPaintRouter.Handles(strokePaint))
                        {
                            // FR-PDF-119: a gradient stroke is its outline filled with the shading.
                            if (!_paints.TryStroke(_content, Resources, page.Resources[stroke.Path], page.Resources[stroke.Stroke], strokePaint, _scaledOpacity))
                            {
                                throw DepthLimit();
                            }

                            break;
                        }

                        ColorF color = Scaled(SolidColor(strokePaint));
                        if (Visible(color, "a stroke"))
                        {
                            _content.StrokePath(page.Resources[stroke.Path], page.Resources[stroke.Stroke], color);
                        }

                        break;
                    }

                case Opcode.DrawImage:
                    DrawImage(command.AsDrawImage(payloads), depth, ct);
                    break;
                case Opcode.DrawGlyphRun:
                    DrawMarkedRun(command.AsDrawGlyphRun(payloads), depth, ct);
                    break;
                case Opcode.DrawList:
                    DrawList(command.AsDrawList(payloads), depth, ct);
                    break;
                case Opcode.BeginTag:
                    // FR-PDF-062: ignored while tagging is off.
                    Open(ScopeKind.Tag);
                    Tags?.BeginTag((StructureTag)page.Resources[command.AsBeginTag().Tag]);
                    break;
                case Opcode.EndTag:
                    _ = Close(ScopeKind.Tag, command, index, scopesAtStart);
                    Tags?.EndTag();
                    break;
                case Opcode.BeginArtifact:
                    // FR-PDF-063: artifacts become marked content with tagging.
                    Open(ScopeKind.Artifact);
                    Tags?.BeginArtifact(command.AsBeginArtifact().Kind);
                    break;
                case Opcode.EndArtifact:
                    _ = Close(ScopeKind.Artifact, command, index, scopesAtStart);
                    Tags?.EndArtifact();
                    break;
                case Opcode.Link:
                    // FR-PDF-064, SR-PDF-031: a link draws nothing; its annotation comes with S27.12.
                    break;
                case Opcode.BeginElement:
                    // Element annotations (FR-DLS-019) carry refs for vision marks and draw nothing.
                    Open(ScopeKind.Element);
                    Tags?.ElementRef = command.AsBeginElement(payloads).ElementRef;
                    break;
                case Opcode.EndElement:
                    _ = Close(ScopeKind.Element, command, index, scopesAtStart);
                    break;
                default:
                    throw new ArgumentException(
                        string.Create(CultureInfo.InvariantCulture, $"Command {index} has the undefined opcode {(byte)command.Opcode}."),
                        nameof(commands));
            }
        }

        if (_scopes.Count != scopesAtStart)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The display list is not balanced: a {_scopes[^1].Kind} scope is still open at the end of its command stream."),
                nameof(commands));
        }
    }

    // FR-PDF-130: a colored tiling pattern, named in the resources of this content stream and applied in a q of its own. A paint whose matrix
    // cannot be inverted draws nothing (FR-DLS-037).
    private void FillWithPattern(Path path, FillRule fillRule, PatternPaint paint, int depth, CancellationToken ct)
    {
        if (!path.IsEmpty && !DrawPatternAsPixels(path, fillRule, null, paint, paint.TileRect, paint.Transform, ct)
            && UsePattern(paint, depth, ct, out string? name) && !_content.TryFillPathWithPattern(path, fillRule, name!))
        {
            throw DepthLimit();
        }
    }

    private void StrokeWithPattern(Path path, StrokeStyle style, PatternPaint paint, int depth, CancellationToken ct)
    {
        if (!path.IsEmpty && !DrawPatternAsPixels(path, default, style, paint, paint.TileRect, paint.Transform, ct)
            && UsePattern(paint, depth, ct, out string? name) && !_content.TryStrokePathWithPattern(path, style, name!))
        {
            throw DepthLimit();
        }
    }

    // FR-PDF-134: a pattern with tiny or very many tiles becomes a raster island of the fill or stroke.
    private bool DrawPatternAsPixels(Path path, FillRule fillRule, StrokeStyle? style, Paint paint, RectangleF tile, in Matrix3x2 transform, CancellationToken ct)
    {
        if (_patternIslands is null || !_patternIslands.IsOver(tile, transform, path, style, _content.CurrentTransform.Then(Placement.ToPage)))
        {
            return false;
        }

        if (!_patternIslands.TryDraw(_content, _page!, path, fillRule, style, paint, _scaledOpacity, Placement, Resources, ct))
        {
            throw DepthLimit();
        }

        return true;
    }

    // FR-PDF-115 and FR-PDF-119: a gradient that no shading can express is a raster island of the fill or stroke. PDF/A-1 has it flattened before.
    private bool DrawGradientAsPixels(Path path, FillRule fillRule, StrokeStyle? style, Paint paint, CancellationToken ct)
    {
        if (_patternIslands is null || _paints is null || path.IsEmpty || !NonSolidPaintRouter.NeedsPixels(paint, PatternIslandWriter.GetCover(path, style), style))
        {
            return false;
        }

        if (style is not { IsHairline: true })
        {
            _ = _paints.Gradients.Extension.Check(paint, PatternIslandWriter.GetCover(path, style));
        }

        if (!_patternIslands.TryDraw(_content, _page!, path, fillRule, style, paint, _scaledOpacity, Placement, Resources, ct))
        {
            throw DepthLimit();
        }

        return true;
    }

    // FR-PDF-056: the outline of a dashed stroke has only the dashes near the page, and a stroke with more of them than a file can hold is a raster island.
    private bool DrawStrokeAsPixels(Path path, StrokeStyle style, Paint paint, CancellationToken ct)
    {
        if (DrawGradientAsPixels(path, default, style, paint, ct))
        {
            return true;
        }

        if (!IsTooFine(path, style, paint))
        {
            return false;
        }

        if (!_patternIslands!.TryDraw(_content, _page!, path, default, style, paint, _scaledOpacity, Placement, Resources, ct))
        {
            throw DepthLimit();
        }

        return true;
    }

    private bool IsTooFine(Path path, StrokeStyle style, Paint paint)
    {
        return style.IsDashed && !path.IsEmpty && _patternIslands is not null
            && (PdfContentWriter.NeedsOutline(path, style) || NonSolidPaintRouter.Handles(paint))
            && !_content.TryPrepareStrokeOutline(path, style, Placement.GetVisible(_page!.PageSize, _content.CurrentTransform));
    }

    // The placement of a stream that is drawn with the current transformation matrix.
    private StreamPlacement PlaceInside(bool isShared)
    {
        return Placement.Inside(_content.CurrentTransform, isShared);
    }

    // The pattern matrix maps pattern space to the default space of this content stream, so it is the paint transform times the current
    // transformation matrix at the point of use (FR-PDF-130, SR-PDF-045).
    private bool UsePattern(PatternPaint paint, int depth, CancellationToken ct, out string? name)
    {
        PdfMatrix effective = PdfMatrix.From(paint.Transform).Then(_content.CurrentTransform);
        return _patterns!.TryUse(_page!, paint, effective, depth + 1, Resources, ct, out name, Placement);
    }

    // FR-PDF-096: the image of a raster island that the planner made is rendered and drawn by the island writer; the other images are
    // pictures (S27.08). An island draws its whole construct at opacity 1 and with the whole image, which is how the planner writes it.
    private void DrawImage(DrawImageView view, int depth, CancellationToken ct)
    {
        if (view.Opacity <= 0f)
        {
            return;
        }

        object resource = _page!.Resources[view.Image];
        if (resource is ImageResource image && _islands?.Images is { } pictures)
        {
            DrawPicture(pictures, image, view.Transform, view.SourceRect, view.Interpolation, view.Opacity * _scaledOpacity, depth, ct);
            return;
        }

        if (resource is not IslandImageResource island || _islands is null)
        {
            throw NotYet("An image", "the image XObjects of S27.08 with a materializer for its pixels");
        }

        if (view.Opacity < 1f || view.SourceRect != new RectangleF(0f, 0f, 1f, 1f))
        {
            throw NotYet("A raster island with an opacity or a source rectangle", "a planner that asks for neither");
        }

        if (_inTextObject)
        {
            throw new InvalidOperationException("A raster island cannot be drawn inside a text object.");
        }

        if (!_islands.TryDraw(_content, island, view.Transform, Resources, ct))
        {
            throw DepthLimit();
        }
    }

    // A raster picture is an image XObject; a vector picture is its sub-list as a Form XObject, in a group when it is translucent, or
    // pixels for metafiles when the options ask for it (FR-PDF-155).
    private void DrawPicture(PdfPictureWriter pictures, ImageResource image, Matrix3x2 transform, RectangleF source, ImageInterpolation interpolation, float opacity, int depth, CancellationToken ct)
    {
        if (image.VectorContent is not { } vector)
        {
            if (!pictures.TryDraw(_content, image, transform, source, interpolation, opacity, Resources))
            {
                throw DepthLimit();
            }

            return;
        }

        if (!(opacity > 0f && source.Width > 0f && source.Height > 0f) || transform.GetDeterminant() == 0f)
        {
            return;
        }

        if (depth >= MaxSubListDepth)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Sub-lists nest deeper than {MaxSubListDepth}."), nameof(depth));
        }

        if (pictures.Vectors.IsRasterized(image))
        {
            if (!pictures.Vectors.TryDrawRaster(_content, _page!, image, transform, source, opacity, pictures.UserUnit, Resources, pictures.States, ct))
            {
                throw DepthLimit();
            }

            return;
        }

        if (!_content.TryPushClip(ImagePlacementWriter.UnitSquare(transform), FillRule.NonZero)
            || !_content.TryPushTransform(VectorImage.DestinationTransform(image, transform, source)))
        {
            throw DepthLimit();
        }

        SubList content = _page!.Resources.SubLists[vector];
        if (opacity < 1f && _layers is not null)
        {
            EmitGroup(new LayerParams(opacity), content.Commands, content.Payloads, depth, ct);
        }
        else if (opacity < 1f)
        {
            throw NotYet("A vector picture with an opacity", "the transparency groups of S27.05");
        }
        else if (_forms is not null && _forms.TryUse(_page!, vector, depth + 1, Resources, ct, out string? form, PlaceInside(isShared: true), always: true))
        {
            ImagePlacementWriter.WriteDo(_content, form!);
        }
        else
        {
            EmitCommands(content.Commands, content.Payloads, depth + 1, ct);
        }

        _content.PopTransform();
        _content.PopClip();
    }

    // FR-PDF-133, SR-PDF-046: a paint that does not tile fills a shape as a clipped Do; every other use of an image paint is a pattern.
    private void PaintWithImage(PdfPictureWriter pictures, Path path, FillRule fillRule, StrokeStyle? style, ImagePaint paint, int depth, CancellationToken ct)
    {
        if (path.IsEmpty || _scaledOpacity <= 0f
            || !_page!.Resources.Images.TryGet(paint.Image, out object resource) || resource is not ImageResource image
            || !ImagePaintWriter.TryLayout(paint, image, path.Bounds, out ImagePaintLayout layout))
        {
            return;
        }

        if (style is null && paint.TileMode == ImageTileMode.None)
        {
            if (!_content.TryPushClip(path, fillRule))
            {
                throw DepthLimit();
            }

            Matrix3x2 single = layout.Cell(0, 0) * Matrix3x2.CreateTranslation(layout.Origin) * paint.Transform;
            DrawPicture(pictures, image, single, new RectangleF(0f, 0f, 1f, 1f), ImageInterpolation.Bilinear, _scaledOpacity, depth, ct);
            _content.PopClip();
            return;
        }

        if (paint.TileMode != ImageTileMode.None
            && DrawPatternAsPixels(path, fillRule, style, paint, layout.Period, Matrix3x2.CreateTranslation(layout.Origin) * paint.Transform, ct))
        {
            return;
        }

        if (pictures.Paints.Use(_page!, paint, image, layout, _content.CurrentTransform, pictures, _forms, depth, Resources, ct, Placement) is not { } name)
        {
            return;
        }

        bool translucent = _scaledOpacity < 1f;
        if (translucent)
        {
            if (!_content.TrySaveState())
            {
                throw DepthLimit();
            }

            ImagePlacementWriter.SetOpacity(_content, _scaledOpacity, Resources, pictures.States);
        }

        if (!(style is null ? _content.TryFillPathWithPattern(path, fillRule, name) : _content.TryStrokePathWithPattern(path, style, name)))
        {
            throw DepthLimit();
        }

        if (translucent)
        {
            _content.RestoreState();
        }
    }
    // FR-PDF-058: a FillPath directly followed by a StrokePath of the same path, both opaque and solid, is one B or B* operation.
    private bool TryFillAndStroke(Command command, ReadOnlySpan<Command> commands, int index)
    {
        if (index + 1 >= commands.Length || commands[index + 1].Opcode != Opcode.StrokePath)
        {
            return false;
        }

        DisplayList page = _page!;
        FillPathView fill = command.AsFillPath();
        StrokePathView stroke = commands[index + 1].AsStrokePath();
        if (fill.Path != stroke.Path
            || page.Resources[fill.Paint] is not SolidPaint { Color.A: >= 1f } fillPaint
            || page.Resources[stroke.Paint] is not SolidPaint { Color.A: >= 1f } strokePaint
            || IsTooFine(page.Resources[stroke.Path], page.Resources[stroke.Stroke], strokePaint))
        {
            return false;
        }

        _content.FillAndStrokePath(page.Resources[fill.Path], fill.FillRule, fillPaint.Color, page.Resources[stroke.Stroke], strokePaint.Color);
        return true;
    }

    // The opacity of the layer around the one fill or stroke of ScaledInline layers, multiplied into the alpha of its color (FR-PDF-092).
    private ColorF Scaled(ColorF color)
    {
        return _scaledOpacity < 1f ? new ColorF(color.R, color.G, color.B, color.A * _scaledOpacity) : color;
    }

    // Writes a layer (FR-PDF-091, FR-PDF-092, FR-PDF-095, SR-PDF-023) and returns the index of the last command it consumed: the PushLayer itself
    // for a layer that is written in place, whose content and PopLayer follow in the loop, or the PopLayer for a group or an invisible layer, whose
    // content is written to a Form XObject or not at all.
    private int PushLayer(LayerParams layer, ReadOnlySpan<Command> commands, CommandPayloads payloads, int index, int depth, CancellationToken ct)
    {
        if (_layers is null)
        {
            // Isolation changes nothing without a blend mode, which the planner rewrites before the page gets here.
            if (layer.Opacity < 1f || layer.Blend != BlendMode.Normal || layer.Composite != CompositeOperator.SourceOver || layer.Mask is not null
                || layer.Effects is { IsEmpty: false })
            {
                throw NotYet("A layer with opacity, a blend mode, a soft mask, effects or a composite operator", "the transparency groups of S27.05");
            }

            OpenLayerScope(layer, scalesOpacity: false);
            return index;
        }

        int end = FindLayerEnd(commands, index);
        ReadOnlySpan<Command> content = commands[(index + 1)..end];
        switch (_layers.Classify(_page!, layer, content, payloads, _content.AppliesColorAlpha))
        {
            case LayerTreatment.Invisible:
                return end;
            case LayerTreatment.Group:
                EmitGroup(layer, content, payloads, depth, ct);
                return end;
            case LayerTreatment.ScaledInline:
                OpenLayerScope(layer, scalesOpacity: true);
                _scaledOpacity = layer.Opacity;
                return index;
            default:
                OpenLayerScope(layer, scalesOpacity: false);
                return index;
        }
    }

    // A layer that is written in place changes nothing but the clip, which wraps its content (spec 03 section 4.5); the display list gives
    // the clip no fill rule, so it is the nonzero rule.
    private void OpenLayerScope(LayerParams layer, bool scalesOpacity)
    {
        if (layer.ClipPathId is not { } clipPath)
        {
            Open(ScopeKind.Layer, scalesOpacity);
            return;
        }

        if (!_content.TryPushClip(_page!.Resources[clipPath], FillRule.NonZero))
        {
            throw DepthLimit();
        }

        Open(ScopeKind.ClippedLayer, scalesOpacity);
    }

    // The PopLayer that closes the PushLayer at an index: layers nest, and the other scopes between them are balanced on their own.
    private static int FindLayerEnd(ReadOnlySpan<Command> commands, int pushIndex)
    {
        int open = 0;
        for (int index = pushIndex + 1; index < commands.Length; index++)
        {
            switch (commands[index].Opcode)
            {
                case Opcode.PushLayer:
                    open++;
                    break;
                case Opcode.PopLayer:
                    if (open == 0)
                    {
                        return index;
                    }

                    open--;
                    break;
                default:
                    break;
            }
        }

        throw new ArgumentException(
            string.Create(CultureInfo.InvariantCulture, $"The display list is not balanced: the PushLayer at command {pushIndex} is never closed."),
            nameof(commands));
    }

    // SR-PDF-023: q, the clip around the group (FR-PDF-095), /GSn gs, /Xn Do, Q. A group that needs no ExtGState and no clip is just Do.
    private void EmitGroup(LayerParams layer, ReadOnlySpan<Command> content, CommandPayloads payloads, int depth, CancellationToken ct)
    {
        DisplayList page = _page!;
        PdfMatrix? localToPage = _baseToPage is { } baseToPage ? _content.CurrentTransform.Then(baseToPage) : null;
        MarkedContentWriter? formTags = MarkGroup(content, payloads);
        if (!_layers!.TryWriteGroup(page, layer, content, payloads, depth + 1, localToPage, Resources, ct, out string? state, out string? form, formTags, PlaceInside(isShared: false)))
        {
            return;
        }

        if (formTags is null)
        {
            Tags?.BeginContent();
        }

        bool clipped = layer.ClipPathId is not null;
        if (layer.ClipPathId is { } clipPath)
        {
            if (!_content.TryPushClip(page.Resources[clipPath], FillRule.NonZero))
            {
                throw DepthLimit();
            }
        }
        else if (state is not null && !_content.TrySaveState())
        {
            throw DepthLimit();
        }

        if (state is not null)
        {
            _content.SetExtGState(state);
        }

        // Resource names are a few ASCII letters and digits (FR-PDF-031).
        Span<byte> name = stackalloc byte[32];
        _content.WriteNameOperand(name[..Encoding.ASCII.GetBytes(form!, name)]);
        _content.WriteOperator("Do"u8);
        if (clipped)
        {
            _content.PopClip();
        }
        else if (state is not null)
        {
            _content.RestoreState();
        }
    }
    // FR-PDF-061, SR-PDF-028: q, the matrix as cm, then either Do of the Form XObject of a shared sub-list (T27.07.01, FR-PDF-131) or the
    // inlined commands, Q; the content writer folds and elides as it can.
    private void DrawList(DrawListView view, int depth, CancellationToken ct)
    {
        if (depth >= MaxSubListDepth)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"Sub-lists nest deeper than {MaxSubListDepth}."),
                nameof(view));
        }

        DisplayList page = _page!;
        string? form = null;
        StreamPlacement placement = Placement.Inside(PdfMatrix.From(view.Transform).Then(_content.CurrentTransform), isShared: true);
        bool shared = _forms is not null && _forms.TryUse(page, view.SubList, depth + 1, Resources, ct, out form, placement);
        SubList subList = page.Resources.SubLists[view.SubList];
        if (!_content.TryPushTransform(view.Transform))
        {
            throw DepthLimit();
        }

        if (shared)
        {
            Tags?.BeginContent();

            // Resource names are a few ASCII letters and digits (FR-PDF-031).
            Span<byte> name = stackalloc byte[32];
            _content.WriteNameOperand(name[..Encoding.ASCII.GetBytes(form!, name)]);
            _content.WriteOperator("Do"u8);
        }
        else
        {
            EmitCommands(subList.Commands, subList.Payloads, depth + 1, ct);
        }

        _content.PopTransform();
    }

    /// <summary>
    /// Writes the commands of one sub-list as a complete content stream, for the content of a Form XObject (FR-PDF-131, FR-PDF-135): no page
    /// flip, no background, and the resources go to the scope of this emitter.
    /// </summary>
    /// <param name="page">The page that holds the sub-list in its resources.</param>
    /// <param name="id">The ID of the sub-list.</param>
    /// <param name="depth">The number of sub-lists that the content is nested in.</param>
    /// <param name="ct">Checked before every command.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The scopes of the commands are not balanced, or sub-lists nest deeper than <see cref="MaxSubListDepth"/>.</exception>
    /// <exception cref="NotSupportedException">The sub-list uses a construct whose writer belongs to a later story.</exception>
    /// <exception cref="InvalidOperationException">The emitter has written a page or a sub-list already, or marked content is still open at the end.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public void EmitSubList(DisplayList page, SubListId id, int depth, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (_page is not null)
        {
            throw new InvalidOperationException("A page emitter writes one content stream.");
        }

        _page = page;
        SubList subList = page.Resources.SubLists[id];
        EmitCommands(subList.Commands, subList.Payloads, depth, ct);
        if (_markedContentDepth != 0 || _inTextObject)
        {
            throw new InvalidOperationException("A marked-content sequence or a text object is still open at the end of the sub-list.");
        }

        _content.Finish();
    }

    /// <summary>
    /// Writes the commands of one layer as the complete content stream of its group Form XObject (FR-PDF-091): no page flip and no
    /// background, in the space of the content that invokes the group, and the resources go to the scope of this emitter.
    /// </summary>
    /// <param name="page">The page that holds the resources the commands refer to.</param>
    /// <param name="commands">The commands between <c>PushLayer</c> and <c>PopLayer</c>.</param>
    /// <param name="payloads">The payloads of the commands.</param>
    /// <param name="depth">The number of sub-lists and layers that the content is nested in.</param>
    /// <param name="baseToPage">The matrix from the space in which the stream starts to page space, which nested layers need for their bounds hint, or <see langword="null"/> when it is not known.</param>
    /// <param name="ct">Checked before every command.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> or <paramref name="payloads"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The scopes of the commands are not balanced, or sub-lists nest deeper than <see cref="MaxSubListDepth"/>.</exception>
    /// <exception cref="NotSupportedException">The content uses a construct whose writer belongs to a later story.</exception>
    /// <exception cref="InvalidOperationException">The emitter has written a page or content already, or marked content is still open at the end.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    internal void EmitLayerContent(DisplayList page, ReadOnlySpan<Command> commands, CommandPayloads payloads, int depth, PdfMatrix? baseToPage, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(payloads);
        if (_page is not null)
        {
            throw new InvalidOperationException("A page emitter writes one content stream.");
        }

        _page = page;
        _baseToPage = baseToPage;
        EmitCommands(commands, payloads, depth, ct);
        Tags?.EndContent();
        if (_markedContentDepth != 0 || _inTextObject)
        {
            throw new InvalidOperationException("A marked-content sequence or a text object is still open at the end of the layer.");
        }

        _content.Finish();
    }

    private NotSupportedException DepthLimit()
    {
        return NotYet(
            string.Create(CultureInfo.InvariantCulture, $"Content nested deeper than the q limit of the profile (depth {_content.SaveDepth})"),
            "the nesting fallback of FR-PDF-066, which PdfDocumentWriter.PrepareForProfile applies");
    }

    private void Open(ScopeKind kind, bool scalesOpacity = false)
    {
        _scopes.Add(new OpenScope(kind, scalesOpacity));
    }

    // Pops the innermost scope, which must be of the expected kind (a layer matches both layer kinds, a clip both clip kinds), and returns it.
    private OpenScope Close(ScopeKind expected, Command command, int index, int floor)
    {
        if (_scopes.Count <= floor)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The display list is not balanced: {command.Opcode} at command {index} has no scope to close."),
                nameof(command));
        }

        ScopeKind kind = _scopes[^1].Kind;
        bool matches = kind == expected || (expected == ScopeKind.Layer && kind == ScopeKind.ClippedLayer) || (expected == ScopeKind.Clip && kind == ScopeKind.GlyphClip);
        if (!matches)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The display list is not balanced: {command.Opcode} at command {index} closes a {kind} scope."),
                nameof(command));
        }

        OpenScope closed = _scopes[^1];
        _scopes.RemoveAt(_scopes.Count - 1);
        return closed;
    }

    private readonly record struct OpenScope(ScopeKind Kind, bool ScalesOpacity = false);
}
