// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Threading;
using PowerSharp.Export.Svg.Diagnostics;
using PowerSharp.Export.Svg.Images;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;
using Path = PowerSharp.Graphics.Paths.Path;
using VectorImage = PowerSharp.Graphics.Images.VectorImage;

namespace PowerSharp.Export.Svg.Emf;

/// <summary>
/// Writes one display list as the records of a metafile (spec 29 section 6.9): it walks the commands in order and writes each drawing operation as EMF+ records and then as GDI
/// records with the same content. Element markers, tags, artifacts and links have no records (FR-SVG-133).
/// </summary>
internal sealed class EmfPageEmitter
{
    private readonly EmfCanvas _canvas;
    private readonly EmfIslands _islands;
    private readonly SvgImageEncoder _images;
    private readonly EmfTextWriter? _text;
    private readonly int? _jpegQuality;
    private readonly DiagnosticsReporter? _reporter;
    private readonly Action<long>? _checkSize;
    private readonly EmfLayerWriter _layers = new();
    private readonly List<OpenScope> _scopes = [];
    private readonly Dictionary<ImageResource, EmfPixels?> _pixels = [];
    private readonly Dictionary<PatternPaint, EmfPicture> _tiles = [];
    private DisplayList? _page;
    private SvgImageUsage? _usage;
    private float _opacity = 1f;

    // What of the page a picture replaces.
    private SvgPageReplacement? _replacement;

    /// <summary>Creates an emitter for one page.</summary>
    /// <param name="canvas">Receives the records.</param>
    /// <param name="islands">Renders what records cannot express.</param>
    /// <param name="images">Encodes pictures.</param>
    /// <param name="text">Writes glyph runs as text, or <see langword="null"/> for outlines.</param>
    /// <param name="jpegQuality">The quality for opaque rendered pictures as JPEG, or <see langword="null"/> for PNG.</param>
    /// <param name="reporter">Reports what falls back.</param>
    /// <param name="checkSize">Is given the size of the file while it grows and throws when it is too large.</param>
    public EmfPageEmitter(EmfCanvas canvas, EmfIslands islands, SvgImageEncoder images, EmfTextWriter? text = null, int? jpegQuality = null, DiagnosticsReporter? reporter = null, Action<long>? checkSize = null)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(islands);
        ArgumentNullException.ThrowIfNull(images);
        _canvas = canvas;
        _islands = islands;
        _images = images;
        _text = text;
        _jpegQuality = jpegQuality;
        _reporter = reporter;
        _checkSize = checkSize;
    }

    /// <summary>Writes a whole metafile: the header, the state, the background, the commands and the end.</summary>
    /// <param name="page">The page.</param>
    /// <param name="dpi">The resolution of the reference device.</param>
    /// <param name="title">The title in the description.</param>
    /// <param name="ct">Checked before every command.</param>
    public void EmitPage(DisplayList page, int dpi, string title, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (_page is not null)
        {
            throw new InvalidOperationException("A page emitter writes one page.");
        }

        _page = page;
        _usage = SvgImageUsage.Count(page, deleteCroppedAreas: true, ct);
        var device = new EmfDevice(page.PageSize, dpi);
        EmfHeaderWriter.Begin(_canvas.Records, device, title);
        _canvas.Plus?.Header(_canvas.HasGdi, dpi);
        _canvas.State.Start(device);
        WriteHints();
        var sheet = new RectangleF(0f, 0f, page.PageSize.Width, page.PageSize.Height);
        _replacement = _layers.FindReplacement(page, ct);
        if (_replacement is { } replaced)
        {
            // FR-DLS-079: the background is part of what the operator acts on.
            if (_islands.Render(page, replaced.First, replaced.Last - replaced.First + 1, sheet, IslandBackground.Backdrop, ct) is { } island)
            {
                DrawPicture(island.Picture, island.Placement, ct);
            }
        }
        else if (page.Background is { } background)
        {
            FillSolid(Rectangle(sheet), FillRule.NonZero, background, ct);
        }

        EmitCommands(page.Commands, page.Payloads, 0, ct);
        _canvas.State.Finish();
        _canvas.Plus?.Write(EmfPlusRecordType.EndOfFile);
        _canvas.Plus?.Flush();
        EmfHeaderWriter.Complete(_canvas.Records);
    }

    private EmfStateWriter State => _canvas.State;

    private static Path Rectangle(RectangleF area)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(area.Left, area.Top)).LineTo(new Vector2(area.Right, area.Top)).LineTo(new Vector2(area.Right, area.Bottom)).LineTo(new Vector2(area.Left, area.Bottom))
            .Close().ToPath();
    }

    private static Matrix3x2 ToMatrix(RectangleF area)
    {
        return new Matrix3x2(area.Width, 0f, 0f, area.Height, area.X, area.Y);
    }

    private static ArgumentException Unbalanced(string message)
    {
        return new ArgumentException("The display list is not balanced: " + message);
    }

    // FR-SVG-132: once for the file; the interpolation changes with the images.
    private void WriteHints()
    {
        if (_canvas.Plus is not { } plus)
        {
            return;
        }

        const ushort AntiAlias8x8 = (5 << 1) | 1;
        const ushort TextAntiAlias = 4;

        // Colors are blended as they are, like everywhere in a presentation; the high quality of EMF+ would blend them in linear light ([MS-EMFPLUS] section 2.1.1.6).
        const ushort QualityDefault = 1;
        plus.Write(EmfPlusRecordType.SetAntiAliasMode, AntiAlias8x8);
        plus.Write(EmfPlusRecordType.SetTextRenderingHint, TextAntiAlias);
        _canvas.State.SetPixelOffset(half: false, force: true);
        plus.Write(EmfPlusRecordType.SetCompositingQuality, QualityDefault);
    }

    private void EmitCommands(ReadOnlySpan<Command> commands, CommandPayloads payloads, int depth, CancellationToken ct)
    {
        int floor = _scopes.Count;
        DisplayList page = _page!;
        Dictionary<int, SvgLayerExtent>? extents = null;
        for (int index = 0; index < commands.Length; index++)
        {
            ct.ThrowIfCancellationRequested();
            _checkSize?.Invoke(_canvas.Records.Data.Length);
            if (depth == 0 && _replacement is { } replaced && replaced.Holds(index))
            {
                continue;
            }

            Command command = commands[index];
            ReadOnlySpan<Command> alone = commands.Slice(index, 1);
            switch (command.Opcode)
            {
                case Opcode.BeginElement or Opcode.EndElement or Opcode.BeginArtifact or Opcode.EndArtifact or Opcode.BeginTag or Opcode.EndTag or Opcode.Link:
                    break;
                case Opcode.PushTransform:
                    Open(Opcode.PopTransform);
                    State.PushTransform(command.AsPushTransform(payloads).Transform);
                    break;
                case Opcode.PushClip:
                    PushClipView clip = command.AsPushClip();
                    Open(Opcode.PopClip);
                    PushClip(page.Resources[clip.Path], clip.FillRule, ct);
                    break;
                case Opcode.PushClipGlyphs:
                    Open(Opcode.PopClip);
                    PushClip(page.Resources[command.AsPushClipGlyphs().GlyphRun] is GlyphRun glyphs ? GlyphRunGeometry.GetOutline(glyphs) : Path.Empty, FillRule.NonZero, ct);
                    break;
                case Opcode.PushLayer:
                    extents ??= _layers.Scan(page, commands, payloads, ct);
                    index = PushLayer(command.AsPushLayer(payloads).Parameters, extents[index], commands, payloads, index, depth, ct);
                    break;
                case Opcode.PopTransform or Opcode.PopClip or Opcode.PopLayer:
                    Close(command.Opcode, floor);
                    break;
                case Opcode.FillPath:
                    FillPathView fill = command.AsFillPath();
                    Path filled = page.Resources[fill.Path];
                    Fill(filled, fill.FillRule, fill.Paint, ct);
                    break;
                case Opcode.StrokePath:
                    StrokePathView stroke = command.AsStrokePath();
                    if (NeedsIsland(page.Resources[stroke.Stroke], page.Resources[stroke.Paint]))
                    {
                        DrawAlone(alone, payloads, ct);
                    }
                    else
                    {
                        Stroke(page.Resources[stroke.Path], page.Resources[stroke.Stroke], stroke.Paint, alone, payloads, ct);
                    }

                    break;
                case Opcode.DrawImage:
                    DrawImage(command.AsDrawImage(payloads), alone, payloads, index, depth, ct);
                    break;
                case Opcode.DrawGlyphRun:
                    DrawGlyphRun(command.AsDrawGlyphRun(payloads), alone, payloads, ct);
                    break;
                case Opcode.DrawList:
                    DrawListView list = command.AsDrawList(payloads);
                    if (depth == 0 && SvgLayerWriter.HasExposedBlend(page, list.SubList, ct))
                    {
                        DrawBackdrop(index, 1, ct);
                    }
                    else
                    {
                        DrawSubList(list.SubList, list.Transform, depth, ct);
                    }

                    break;
                default:
                    throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Command {index} has the undefined opcode {(byte)command.Opcode}."), nameof(commands));
            }
        }

        if (_scopes.Count != floor)
        {
            throw Unbalanced("a scope is still open at the end of its command stream.");
        }
    }

    private void Open(Opcode end, bool saved = true)
    {
        if (_scopes.Count >= SvgPageEmitter.MaxScopeDepth)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The display list nests deeper than {SvgPageEmitter.MaxScopeDepth} scopes."));
        }

        _scopes.Add(new OpenScope(end, saved, _opacity));
    }

    private void Close(Opcode end, int floor)
    {
        if (_scopes.Count <= floor || _scopes[^1].End != end)
        {
            throw Unbalanced(end + " has no scope to close.");
        }

        OpenScope scope = _scopes[^1];
        _scopes.RemoveAt(_scopes.Count - 1);
        _opacity = scope.Opacity;
        if (scope.Saved)
        {
            State.Restore();
        }
    }

    // FR-SVG-129.
    private void PushClip(Path path, FillRule rule, CancellationToken ct)
    {
        State.Save();
        if (_canvas.Plus is not null)
        {
            EmfPathWriter.ClipPlus(_canvas, path, rule, ct);
        }

        if (_canvas.HasGdi)
        {
            EmfPathWriter.ClipGdi(_canvas, path, rule);
        }
    }

    // FR-SVG-128. Returns the index of the last command that was consumed.
    private int PushLayer(in LayerParams layer, SvgLayerExtent extent, ReadOnlySpan<Command> commands, CommandPayloads payloads, int index, int depth, CancellationToken ct)
    {
        EmfLayerTreatment treatment = _layers.Classify(_page!, layer, extent, commands[(index + 1)..extent.End], payloads, _opacity);
        switch (treatment)
        {
            case EmfLayerTreatment.Invisible:
                return extent.End;
            case EmfLayerTreatment.Backdrop when depth == 0:
                DrawBackdrop(index, extent.End - index + 1, ct);
                return extent.End;
            case EmfLayerTreatment.Backdrop or EmfLayerTreatment.Island:
                DrawAlone(commands[index..(extent.End + 1)], payloads, ct);
                return extent.End;
            default:
                Open(Opcode.PopLayer, layer.ClipPathId is not null);
                if (layer.ClipPathId is { } clip)
                {
                    PushClip(_page!.Resources[clip], FillRule.NonZero, ct);
                }

                _opacity *= Math.Clamp(layer.Opacity, 0f, 1f);
                return index;
        }
    }

    // A sub-list has no records of its own: it is written where it is drawn.
    private void DrawSubList(SubListId id, Matrix3x2 transform, int depth, CancellationToken ct)
    {
        if (depth >= SvgPageEmitter.MaxSubListDepth)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Sub-lists nest deeper than {SvgPageEmitter.MaxSubListDepth}."), nameof(id));
        }

        SubList list = _page!.Resources.SubLists[id];
        State.PushTransform(transform);
        EmitCommands(list.Commands, list.Payloads, depth + 1, ct);
        State.Restore();
    }

    // Commands as a picture with transparency.
    private void DrawAlone(ReadOnlySpan<Command> commands, CommandPayloads payloads, CancellationToken ct)
    {
        if (Affine.TryInvert(State.ToPage, out Matrix3x2 inverse) && _islands.Render(DisplayListExtract.Commands(_page!, commands, payloads, State.ToPage), ct) is { } island)
        {
            DrawPicture(island.Picture.WithOpacity(_opacity), island.Placement * inverse, ct);
        }
    }

    // Commands of the page as a picture of the page up to them. The renderer applies the scopes around them.
    private void DrawBackdrop(int index, int count, CancellationToken ct)
    {
        DisplayList page = _page!;
        RectangleF? bounds = page.HasCommandBounds ? page.GetCommandBounds(index) : null;
        if (Affine.TryInvert(State.ToPage, out Matrix3x2 inverse) && _islands.Render(page, index, count, bounds, IslandBackground.Backdrop, ct) is { } island)
        {
            DrawPicture(island.Picture, island.Placement * inverse, ct);
        }
    }

    private void DrawPicture(EmfPicture picture, Matrix3x2 placement, CancellationToken ct)
    {
        if (_canvas.Plus is not null)
        {
            EmfImageWriter.DrawPlus(_canvas, EmfImageWriter.ToObject(picture.Encode(_jpegQuality, ct)), picture.Width, picture.Height, placement, ImageInterpolation.HighQuality);
        }

        if (_canvas.HasGdi)
        {
            EmfImageWriter.DrawGdi(_canvas, picture, placement);
        }
    }

    // Strokes that neither a pen nor the outline of the stroke can show: a hairline has no outline, and an image paint is aligned to the path and not to the outline.
    private static bool NeedsIsland(StrokeStyle style, Paint paint)
    {
        return paint.Kind == PaintKind.Image || (style.IsHairline && paint.Kind is not (PaintKind.Solid or PaintKind.LinearGradient));
    }

    // FR-SVG-119 to FR-SVG-125: whether a paint paints something, and the one color that it has everywhere.
    private bool TryResolve(Paint paint, out ColorF? color)
    {
        color = null;
        if (paint is SolidPaint solid)
        {
            color = solid.Color;
            return EmfColor.IsVisible(solid.Color);
        }

        if (!PaintSpace.TryCompute(paint, State.ToPage, out _))
        {
            return false;
        }

        switch (paint)
        {
            case LinearGradientPaint or RadialGradientPaint:
                SvgGradientPlan plan = SvgGradientWriter.Plan(paint, SvgProfile.Svg11);
                color = plan.Outcome == SvgGradientOutcome.Solid ? plan.Color : null;
                return plan.Outcome != SvgGradientOutcome.Nothing;
            case RectGradientPaint rect:
                SvgRectGradientPlan rectPlan = SvgRectGradientWriter.Plan(rect, splitRectGradients: true);
                color = rectPlan.Outcome == SvgRectGradientOutcome.Solid ? rectPlan.Color : null;
                return rectPlan.Outcome != SvgRectGradientOutcome.Nothing;
            case ShapeGradientPaint shape when SvgGradientWriter.PlanStops(shape.Stops) is { } stops:
                color = stops.Color;
                return stops.Outcome != SvgGradientOutcome.Nothing;
            default:
                return true;
        }
    }

    private void Fill(Path path, FillRule rule, PaintId id, CancellationToken ct)
    {
        Paint paint = _page!.Resources[id];
        if (path.IsEmpty || !TryResolve(paint, out ColorF? color))
        {
            return;
        }

        if (color is { } solid)
        {
            FillSolid(path, rule, solid, ct);
        }
        else
        {
            var source = new PaintSource(this, id, paint, path.Bounds, ct);
            FillPlus(path, rule, source, ct);
            FillGdi(path, rule, source);
        }
    }

    private void FillSolid(Path path, FillRule rule, ColorF color, CancellationToken ct)
    {
        color = EmfColor.WithOpacity(color, _opacity);
        if (!EmfColor.IsVisible(color))
        {
            return;
        }

        if (_canvas.Plus is not null && EmfPathWriter.ToObject(EmfPathWriter.ToAlternate(_canvas, path, rule, ct)) is { } data)
        {
            EmfPathWriter.FillPlus(_canvas, data, color);
        }

        if (_canvas.HasGdi)
        {
            FillSolidGdi(path, rule, color);
        }
    }

    // GDI has no alpha for shapes: a pixel of the color is stretched over the area and cut to the path.
    private void FillSolidGdi(Path path, FillRule rule, ColorF color)
    {
        if (EmfColor.IsOpaque(color))
        {
            EmfPathWriter.FillGdi(_canvas, path, rule, color);
            return;
        }

        float margin = (float)(EmfDevice.UnitsPerPoint / State.Units);
        RectangleF area = path.Bounds;
        area = new RectangleF(area.X - margin, area.Y - margin, area.Width + (2f * margin), area.Height + (2f * margin));
        ClipPicture(path, rule, EmfPicture.From(color), ToMatrix(area));
    }

    private void FillPlus(Path path, FillRule rule, PaintSource source, CancellationToken ct)
    {
        if (_canvas.Plus is not null && EmfPathWriter.ToObject(EmfPathWriter.ToAlternate(_canvas, path, rule, ct)) is { } data && source.Brush() is { } brush)
        {
            EmfPathWriter.FillPlus(_canvas, data, brush);
        }
    }

    // FR-SVG-125.
    private void FillGdi(Path path, FillRule rule, PaintSource source)
    {
        if (_canvas.HasGdi && source.Island() is { } island)
        {
            ClipPicture(path, rule, island.Picture, island.Placement);
        }
    }

    private void ClipPicture(Path path, FillRule rule, EmfPicture picture, Matrix3x2 placement)
    {
        uint fillMode = State.FillMode;
        State.BeginGdi();
        EmfPathWriter.ClipGdi(_canvas, path, rule);
        EmfImageWriter.DrawBits(_canvas, picture, placement);
        State.EndGdi(fillMode);
    }

    // FR-SVG-120.
    private void Stroke(Path path, StrokeStyle style, PaintId id, ReadOnlySpan<Command> alone, CommandPayloads payloads, CancellationToken ct)
    {
        Paint paint = _page!.Resources[id];
        if (path.IsEmpty || !TryResolve(paint, out ColorF? color))
        {
            return;
        }

        if (color is { } plain)
        {
            color = EmfColor.WithOpacity(plain, _opacity);
            if (!EmfColor.IsVisible(color.Value))
            {
                return;
            }
        }

        bool isTooFine = false;
        Path? outline = style.IsHairline ? null : EmfPenWriter.Outline(_canvas, path, style, new RectangleF(0f, 0f, _page.PageSize.Width, _page.PageSize.Height), out isTooFine);
        if (isTooFine)
        {
            DrawAlone(alone, payloads, ct);
            return;
        }

        RectangleF bounds = path.Bounds;
        if (outline is not null)
        {
            bounds = outline.Bounds;
        }
        else
        {
            float margin = (float)(EmfDevice.UnitsPerPoint / State.Units) * 2f;
            bounds = new RectangleF(bounds.X - margin, bounds.Y - margin, bounds.Width + (2f * margin), bounds.Height + (2f * margin));
        }

        var source = new PaintSource(this, id, paint, bounds, ct);
        if (_canvas.Plus is not null)
        {
            if (outline is not null && (EmfPenWriter.NeedsOutlinePlus(path, style) || (color is null && paint.Kind != PaintKind.LinearGradient)))
            {
                if (color is { } fill)
                {
                    if (EmfPathWriter.ToObject(EmfPathWriter.ToAlternate(_canvas, outline, FillRule.NonZero, ct)) is { } filled)
                    {
                        EmfPathWriter.FillPlus(_canvas, filled, fill);
                    }
                }
                else
                {
                    FillPlus(outline, FillRule.NonZero, source, ct);
                }
            }
            else if (EmfPathWriter.ToObject(path) is { } data && (color is { } line ? SolidBrush(line) : source.Brush()) is { } brush)
            {
                EmfPenWriter.StrokePlus(_canvas, data, style, brush);
            }
        }

        if (!_canvas.HasGdi)
        {
            return;
        }

        if (color is { } solid && EmfColor.IsOpaque(solid) && (outline is null || !EmfPenWriter.NeedsOutlineGdi(path, style)))
        {
            EmfPenWriter.StrokeGdi(_canvas, path, style, solid);
        }
        else if (outline is null)
        {
            // A hairline with transparency or a gradient.
            if (Affine.TryInvert(State.ToPage, out Matrix3x2 inverse) && _islands.Render(DisplayListExtract.Commands(_page, alone, payloads, State.ToPage), ct) is { } island)
            {
                EmfImageWriter.DrawGdi(_canvas, island.Picture.WithOpacity(_opacity), island.Placement * inverse);
            }
        }
        else if (color is { } outlined)
        {
            FillSolidGdi(outline, FillRule.NonZero, outlined);
        }
        else
        {
            FillGdi(outline, FillRule.NonZero, source);
        }
    }

    // EmfPlusSolidBrushData ([MS-EMFPLUS] section 2.2.2.43) in a brush object.
    private static byte[] SolidBrush(ColorF color)
    {
        var data = new EmfBuffer(16);
        data.U32(EmfPlusCommentWriter.Version);
        data.U32(0);
        data.U32(EmfColor.ToArgb(color));
        return data.Written.ToArray();
    }

    // FR-SVG-126.
    private void DrawImage(DrawImageView view, ReadOnlySpan<Command> alone, CommandPayloads payloads, int index, int depth, CancellationToken ct)
    {
        float opacity = Math.Clamp(view.Opacity, 0f, 1f) * _opacity;
        if (opacity * 255f < 0.5f || _page!.Resources[view.Image] is not ImageResource image)
        {
            return;
        }

        if (image.VectorContent is { } content)
        {
            if (depth == 0 && SvgLayerWriter.HasExposedBlend(_page, content, ct))
            {
                DrawBackdrop(index, 1, ct);
            }
            else if (opacity < 1f || SvgCropPolicy.HidesContent(image, view.SourceRect))
            {
                DrawAlone(alone, payloads, ct);
            }
            else
            {
                PushClip(SvgCropPolicy.UnitSquare(view.Transform), FillRule.NonZero, ct);
                DrawSubList(content, VectorImage.DestinationTransform(image, view.Transform, view.SourceRect), depth, ct);
                State.Restore();
            }

            return;
        }

        SvgImagePlacement placed = SvgCropPolicy.Resolve(image, view.SourceRect, view.Transform, deleteCroppedAreas: true);
        if (Pixels(placed.Image, ct) is not { } pixels)
        {
            // The renderer draws its placeholder.
            DrawAlone(alone, payloads, ct);
            return;
        }

        EmfPicture picture = pixels.Picture.WithOpacity(opacity);
        if (_canvas.Plus is not null)
        {
            byte[] data = opacity < 1f ? EmfImageWriter.ToObject(picture.Encode(_jpegQuality, ct)) : pixels.Object;
            EmfImageWriter.DrawPlus(_canvas, data, picture.Width, picture.Height, placed.Transform, view.Interpolation);
        }

        if (_canvas.HasGdi)
        {
            EmfImageWriter.DrawGdi(_canvas, picture, placed.Transform);
        }
    }

    private EmfPixels? Pixels(ImageResource image, CancellationToken ct)
    {
        if (_pixels.TryGetValue(image, out EmfPixels? known))
        {
            return known;
        }

        SvgImageUse use = _usage!.Get(image);
        EmfPixels? result = null;
        using (RasterImage? decoded = _images.Decode(image, use, ct))
        {
            if (decoded is not null)
            {
                var picture = EmfPicture.From(decoded);

                // A JPEG file stays one; other files are written in the format of the options.
                byte[] data = [];
                if (_canvas.Plus is not null)
                {
                    data = _images.Encode(image, use, ct) is { } encoded && (encoded.IsJpeg || _jpegQuality is null || !picture.IsOpaque)
                        ? EmfImageWriter.ToObject(encoded.Bytes.Span)
                        : EmfImageWriter.ToObject(picture.Encode(_jpegQuality, ct));
                }

                result = new EmfPixels(picture, data);
            }
        }

        _pixels.Add(image, result);
        return result;
    }

    // FR-SVG-127.
    private void DrawGlyphRun(DrawGlyphRunView view, ReadOnlySpan<Command> alone, CommandPayloads payloads, CancellationToken ct)
    {
        DisplayList page = _page!;
        if (page.Resources[view.GlyphRun] is not GlyphRun run || run.GlyphCount == 0)
        {
            return;
        }

        if (view.Stroke is { } strokeId && view.StrokePaint is { } strokePaint && NeedsIsland(page.Resources[strokeId], page.Resources[strokePaint]))
        {
            DrawAlone(alone, payloads, ct);
            return;
        }

        if (_text is not null)
        {
            if (!_text.CanWrite(run, out FontFace face))
            {
                if (_reporter is { } reporter && reporter.IsEnabled(DiagnosticDescriptors.EMFGlyphModeFellBack))
                {
                    reporter.Report(DiagnosticDescriptors.EMFGlyphModeFellBack);
                }
            }
            else if (view.StrokePaint is null && view.FillPaint is { } only && page.Resources[only] is SolidPaint { Color: var plain })
            {
                ColorF color = EmfColor.WithOpacity(plain, _opacity);
                if (EmfColor.IsVisible(color))
                {
                    WriteText(run, face, color);
                }

                return;
            }
        }

        Path outline = GlyphRunGeometry.GetOutline(run);
        if (view.FillPaint is { } fill)
        {
            Fill(outline, FillRule.NonZero, fill, ct);
        }

        if (view.Stroke is { } stroke && view.StrokePaint is { } paint)
        {
            Stroke(outline, page.Resources[stroke], paint, alone, payloads, ct);
        }
    }

    private void WriteText(GlyphRun run, FontFace face, ColorF color)
    {
        if (_canvas.Plus is not null)
        {
            EmfTextWriter.WritePlus(_canvas, run, face, color);
        }

        if (!_canvas.HasGdi)
        {
            return;
        }

        if (EmfColor.IsOpaque(color))
        {
            EmfTextWriter.WriteGdi(_canvas, run, face, color);
        }
        else
        {
            Path outline = GlyphRunGeometry.GetOutline(run);
            if (!outline.IsEmpty)
            {
                FillSolidGdi(outline, FillRule.NonZero, color);
            }
        }
    }

    private EmfPicture Tile(PatternPaint paint, SubListId tile, CancellationToken ct)
    {
        if (!_tiles.TryGetValue(paint, out EmfPicture? picture))
        {
            picture = _islands.RenderTile(DisplayListExtract.Tile(_page!, tile, paint.TileRect), paint.Transform * State.ToPage, ct);
            _tiles.Add(paint, picture);
        }

        return picture;
    }

    private readonly record struct OpenScope(Opcode End, bool Saved, float Opacity);

    private sealed record EmfPixels(EmfPicture Picture, byte[] Object);

    // A paint that is not one color, over an area of the current space: as an EMF+ brush, and as a picture, which is rendered once for both record sets.
    private sealed class PaintSource(EmfPageEmitter owner, PaintId id, Paint paint, RectangleF area, CancellationToken ct)
    {
        private bool _rendered;
        private EmfIsland? _island;

        // The picture with its place in the current space.
        public EmfIsland? Island()
        {
            if (!_rendered)
            {
                _rendered = true;
                Matrix3x2 toPage = owner.State.ToPage;
                Matrix3x2 tile = paint is PatternPaint pattern ? pattern.Transform * toPage : default;
                double tileWidth = paint is PatternPaint { TileRect.Width: var width } ? width * EmfIslands.Length(tile.M11, tile.M12) : 0;
                if (Affine.TryInvert(toPage, out Matrix3x2 inverse)
                    && owner._islands.Render(DisplayListExtract.Paint(owner._page!, id, Rectangle(area), toPage), ct, tileWidth) is { } island)
                {
                    _island = new EmfIsland(island.Picture.WithOpacity(owner._opacity), island.Placement * inverse);
                }
            }

            return _island;
        }

        public byte[]? Brush()
        {
            float opacity = owner._opacity;
            byte[]? brush = paint switch
            {
                LinearGradientPaint linear => EmfGradientWriter.Linear(linear, area, opacity),
                RadialGradientPaint radial => EmfGradientWriter.Radial(radial, area, opacity),
                RectGradientPaint rect => EmfGradientWriter.Rectangle(rect, area, opacity),
                PatternPaint pattern => Pattern(pattern),
                ImagePaint image => Image(image),
                _ => null,
            };
            if (brush is not null || Island() is not { } island)
            {
                return brush;
            }

            // The mirrored tiles outside of the picture keep its edges opaque.
            return Texture(EmfImageWriter.ToObject(island.Picture.Encode(owner._jpegQuality, ct)), island.Picture, island.Placement, EmfWrapMode.TileFlipXY);
        }

        private byte[] Texture(byte[] image, EmfPicture picture, Matrix3x2 placement, EmfWrapMode wrap)
        {
            owner.State.SetInterpolation(EmfImageWriter.Mode(ImageInterpolation.HighQuality));
            return EmfTextureBrushWriter.Create(image, picture.Width, picture.Height, placement, wrap);
        }

        private byte[]? Pattern(PatternPaint pattern)
        {
            if (owner._opacity < 1f)
            {
                return null;
            }

            Matrix3x2 placement = SvgPatternWriter.ImagePlacement(SvgPatternWriter.GridOf(pattern), pattern.Transform);
            if (pattern.TileSubList is { } tile)
            {
                EmfPicture picture = owner.Tile(pattern, tile, ct);
                return Texture(EmfImageWriter.ToObject(picture.Encode(null, ct)), picture, placement, EmfWrapMode.Tile);
            }

            return pattern.TileImage is { } image && owner._page!.Resources[image] is ImageResource { IsVector: false } resource && owner.Pixels(resource, ct) is { } pixels
                ? Texture(pixels.Object, pixels.Picture, placement, EmfWrapMode.Tile)
                : null;
        }

        private byte[]? Image(ImagePaint image)
        {
            if (owner._opacity < 1f
                || owner._page!.Resources[image.Image] is not ImageResource { IsVector: false } resource
                || !Affine.TryInvert(image.Transform, out Matrix3x2 inverse)
                || !SvgPatternWriter.TryCreateGrid(image, resource, Affine.TransformBounds(area, inverse), out SvgTileGrid grid)
                || owner.Pixels(resource, ct) is not { } pixels)
            {
                return null;
            }

            EmfWrapMode wrap = image.TileMode switch
            {
                ImageTileMode.None => EmfWrapMode.Clamp,
                ImageTileMode.FlipX => EmfWrapMode.TileFlipX,
                ImageTileMode.FlipY => EmfWrapMode.TileFlipY,
                ImageTileMode.FlipXY => EmfWrapMode.TileFlipXY,
                _ => EmfWrapMode.Tile,
            };
            return Texture(pixels.Object, pixels.Picture, SvgPatternWriter.ImagePlacement(grid, image.Transform), wrap);
        }
    }
}
