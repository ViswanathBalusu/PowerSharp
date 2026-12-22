// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tags;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Debug;

/// <summary>
/// Walks one display list and writes its canonical PSDL text (docs/formats/psdl-text.md, FR-DLS-090, FR-DLS-091): the header, then the
/// commands in drawing order, each resource defined on the line before its first use under a name numbered per kind in the order the
/// definitions are written. One emitter writes one list; it is not thread-safe.
/// </summary>
internal sealed class PsdlTextEmitter
{
    // Resource definitions refer to one another through IDs that earlier resources hold, so a chain of definitions is as long as the
    // sub-list nesting at most; a list that nests deeper than this was not made by the builder.
    private const int MaxNesting = 512;

    private readonly DisplayList _list;
    private readonly PsdlTextSink _out;
    private readonly int[] _pathNames;
    private readonly int[] _paintNames;
    private readonly int[] _strokeNames;
    private readonly int[] _imageNames;
    private readonly int[] _runNames;
    private readonly int[] _subListNames;
    private readonly int[] _linkNames;
    private readonly int[] _tagNames;
    private readonly Dictionary<FontFaceIdentity, int> _faceNames = [];
    private int _pathCount;
    private int _paintCount;
    private int _strokeCount;
    private int _imageCount;
    private int _runCount;
    private int _subListCount;
    private int _linkCount;
    private int _tagCount;
    private int _indent;
    private int _nesting;

    internal PsdlTextEmitter(DisplayList list, PsdlTextSink output)
    {
        _list = list;
        _out = output;
        _pathNames = new int[list.Resources.PathCount];
        _paintNames = new int[list.Resources.PaintCount];
        _strokeNames = new int[list.Resources.StrokeCount];
        _imageNames = new int[list.Resources.ImageCount];
        _runNames = new int[list.Resources.GlyphRunCount];
        _subListNames = new int[list.Resources.SubListCount];
        _linkNames = new int[list.Resources.LinkCount];
        _tagNames = new int[list.Resources.TagCount];
    }

    internal void Write()
    {
        WriteHeader();
        WriteCommands(_list.Commands, _list.Payloads, 0);
        _out.Flush();
    }

    // ------------------------------------------------------------------ header

    private void WriteHeader()
    {
        _out.Append("psdl-text 1");
        _out.EndLine();

        PageInfo info = _list.Info;
        _out.Append("page ");
        _out.Append(PsdlNames.Of(info.Kind));
        _out.Append(' ');
        AppendInteger(info.Index);
        _out.Append(' ');
        AppendString(info.Label);
        if (info.Language is { } language)
        {
            _out.Append(" lang ");
            AppendString(language);
        }

        if (info.SourceElementRef is { } elementRef)
        {
            _out.Append(" ref ");
            AppendString(elementRef);
        }

        _out.EndLine();

        _out.Append("size ");
        AppendNumber(_list.PageSize.Width);
        _out.Append(' ');
        AppendNumber(_list.PageSize.Height);
        _out.EndLine();

        _out.Append("background");
        if (_list.Background is { } background)
        {
            AppendColor(background);
        }
        else
        {
            _out.Append(" none");
        }

        _out.EndLine();
    }

    // ------------------------------------------------------------------ commands

    private void WriteCommands(ReadOnlySpan<Command> commands, CommandPayloads payloads, int baseIndent)
    {
        int depth = 0;
        foreach (Command command in commands)
        {
            switch (command.Opcode)
            {
                case Opcode.PopTransform:
                    CloseScope(ref depth, baseIndent, "PopTransform");
                    break;
                case Opcode.PopClip:
                    CloseScope(ref depth, baseIndent, "PopClip");
                    break;
                case Opcode.PopLayer:
                    CloseScope(ref depth, baseIndent, "PopLayer");
                    break;
                case Opcode.EndTag:
                    CloseScope(ref depth, baseIndent, "EndTag");
                    break;
                case Opcode.EndArtifact:
                    CloseScope(ref depth, baseIndent, "EndArtifact");
                    break;
                case Opcode.EndElement:
                    CloseScope(ref depth, baseIndent, "EndElement");
                    break;
                default:
                    _indent = baseIndent + depth;
                    if (WriteCommand(command, payloads))
                    {
                        depth++;
                    }

                    break;
            }
        }

        if (depth != 0)
        {
            throw new InvalidOperationException("The display list has an unbalanced scope, so it has no text form.");
        }
    }

    private void CloseScope(ref int depth, int baseIndent, string keyword)
    {
        if (depth == 0)
        {
            throw new InvalidOperationException("The display list closes a scope that it did not open, so it has no text form.");
        }

        depth--;
        _indent = baseIndent + depth;
        StartLine();
        _out.Append(keyword);
        _out.EndLine();
    }

    // Writes the definitions that the command needs and then its line; returns true when the command opens a scope.
    private bool WriteCommand(Command command, CommandPayloads payloads)
    {
        switch (command.Opcode)
        {
            case Opcode.PushTransform:
                {
                    Matrix3x2 transform = command.AsPushTransform(payloads).Transform;
                    StartLine();
                    _out.Append("PushTransform");
                    AppendMatrix(transform);
                    _out.EndLine();
                    return true;
                }

            case Opcode.PushClip:
                {
                    PushClipView view = command.AsPushClip();
                    int path = EnsurePath(view.Path);
                    StartLine();
                    _out.Append("PushClip path");
                    AppendInteger(path);
                    AppendWord(PsdlNames.Of(view.FillRule));
                    AppendWord(view.Antialias ? "antialias" : "aliased");
                    _out.EndLine();
                    return true;
                }

            case Opcode.PushClipGlyphs:
                {
                    int run = EnsureRun(command.AsPushClipGlyphs().GlyphRun);
                    StartLine();
                    _out.Append("PushClipGlyphs run");
                    AppendInteger(run);
                    _out.EndLine();
                    return true;
                }

            case Opcode.PushLayer:
                WritePushLayer(command.AsPushLayer(payloads).Parameters);
                return true;

            case Opcode.FillPath:
                {
                    FillPathView view = command.AsFillPath();
                    int path = EnsurePath(view.Path);
                    int paint = EnsurePaint(view.Paint);
                    StartLine();
                    _out.Append("FillPath path");
                    AppendInteger(path);
                    _out.Append(" paint");
                    AppendInteger(paint);
                    AppendWord(PsdlNames.Of(view.FillRule));
                    _out.EndLine();
                    return false;
                }

            case Opcode.StrokePath:
                {
                    StrokePathView view = command.AsStrokePath();
                    int path = EnsurePath(view.Path);
                    int stroke = EnsureStroke(view.Stroke);
                    int paint = EnsurePaint(view.Paint);
                    StartLine();
                    _out.Append("StrokePath path");
                    AppendInteger(path);
                    _out.Append(" stroke");
                    AppendInteger(stroke);
                    _out.Append(" paint");
                    AppendInteger(paint);
                    _out.EndLine();
                    return false;
                }

            case Opcode.DrawImage:
                WriteDrawImage(command.AsDrawImage(payloads));
                return false;

            case Opcode.DrawGlyphRun:
                WriteDrawGlyphRun(command.AsDrawGlyphRun(payloads));
                return false;

            case Opcode.DrawList:
                {
                    DrawListView view = command.AsDrawList(payloads);
                    int subList = EnsureSubList(view.SubList);
                    StartLine();
                    _out.Append("DrawList sub");
                    AppendInteger(subList);
                    AppendMatrix(view.Transform);
                    _out.EndLine();
                    return false;
                }

            case Opcode.BeginTag:
                {
                    int tag = EnsureTag(command.AsBeginTag().Tag);
                    StartLine();
                    _out.Append("BeginTag tag");
                    AppendInteger(tag);
                    _out.EndLine();
                    return true;
                }

            case Opcode.BeginArtifact:
                StartLine();
                _out.Append("BeginArtifact ");
                _out.Append(PsdlNames.Of(command.AsBeginArtifact().Kind));
                _out.EndLine();
                return true;

            case Opcode.Link:
                {
                    LinkView view = command.AsLink();
                    int region = EnsurePath(view.Region);
                    int link = EnsureLink(view.Target);
                    StartLine();
                    _out.Append("Link path");
                    AppendInteger(region);
                    _out.Append(" link");
                    AppendInteger(link);
                    _out.EndLine();
                    return false;
                }

            case Opcode.BeginElement:
                StartLine();
                _out.Append("BeginElement ");
                AppendString(command.AsBeginElement(payloads).ElementRef);
                _out.EndLine();
                return true;

            default:
                throw new InvalidOperationException(
                    string.Create(CultureInfo.InvariantCulture, $"The display list has a command with the opcode {command.Opcode}, which has no text form."));
        }
    }

    private void WritePushLayer(LayerParams layer)
    {
        int clip = layer.ClipPathId is { } clipId ? EnsurePath(clipId) : 0;
        int maskSubList = layer.Mask is { } mask ? EnsureSubList(mask.SubList) : 0;
        if (layer.Effects is { } effects)
        {
            foreach (Effect effect in effects.AsSpan())
            {
                if (effect is FillOverlayEffect overlay)
                {
                    EnsurePaint(overlay.Paint);
                }
            }
        }

        StartLine();
        _out.Append("PushLayer opacity");
        AppendNumberToken(layer.Opacity);
        if (layer.Blend != BlendMode.Normal)
        {
            _out.Append(" blend ");
            _out.Append(PsdlNames.Of(layer.Blend));
        }

        if (layer.Composite != CompositeOperator.SourceOver)
        {
            _out.Append(" composite ");
            _out.Append(PsdlNames.Of(layer.Composite));
        }

        if (layer.Isolated)
        {
            _out.Append(" isolated");
        }

        if (layer.ClipPathId is not null)
        {
            _out.Append(" clip path");
            AppendInteger(clip);
        }

        if (layer.Mask is { } softMask)
        {
            _out.Append(" mask ");
            WriteSoftMask(softMask, maskSubList);
        }

        if (layer.Bounds is { } bounds)
        {
            _out.Append(" bounds");
            AppendRect(bounds);
        }

        if (layer.Effects is { } effectStack)
        {
            foreach (Effect effect in effectStack.AsSpan())
            {
                _out.Append(" effect ");
                WriteLayerEffect(effect);
            }
        }

        _out.EndLine();
    }

    private void WriteSoftMask(SoftMask mask, int subList)
    {
        _out.Append(mask.Kind == SoftMaskKind.Alpha ? "Alpha sub" : "Luminosity sub");
        AppendInteger(subList);
        if (mask.Kind == SoftMaskKind.Luminosity && mask.BackdropColor is { } backdrop && !IsOpaqueBlack(backdrop))
        {
            _out.Append(" backdrop");
            AppendColor(backdrop);
        }

        if (mask.HasTransferTable)
        {
            _out.Append(" table hex:");
            AppendHex(mask.TransferTable);
        }
    }

    private void WriteLayerEffect(Effect effect)
    {
        switch (effect)
        {
            case OuterShadowEffect shadow:
                _out.Append("OuterShadow color");
                AppendColor(shadow.Color);
                AppendLabeled("blur", shadow.BlurRadius);
                AppendLabeled("distance", shadow.Distance);
                AppendLabeled("direction", shadow.Direction);
                AppendLabeled("scale", shadow.ScaleX, shadow.ScaleY);
                AppendLabeled("skew", shadow.SkewX, shadow.SkewY);
                _out.Append(" align ");
                _out.Append(PsdlNames.Of(shadow.Alignment));
                AppendLabeled("rotateWithShape", shadow.RotateWithShape);
                break;
            case InnerShadowEffect inner:
                _out.Append("InnerShadow color");
                AppendColor(inner.Color);
                AppendLabeled("blur", inner.BlurRadius);
                AppendLabeled("distance", inner.Distance);
                AppendLabeled("direction", inner.Direction);
                break;
            case GlowEffect glow:
                _out.Append("Glow color");
                AppendColor(glow.Color);
                AppendLabeled("radius", glow.Radius);
                break;
            case SoftEdgeEffect softEdge:
                _out.Append("SoftEdge");
                AppendLabeled("radius", softEdge.Radius);
                break;
            case ReflectionEffect reflection:
                _out.Append("Reflection");
                AppendLabeled("blur", reflection.BlurRadius);
                AppendLabeled("startOpacity", reflection.StartOpacity);
                AppendLabeled("endOpacity", reflection.EndOpacity);
                AppendLabeled("startPosition", reflection.StartPosition);
                AppendLabeled("endPosition", reflection.EndPosition);
                AppendLabeled("distance", reflection.Distance);
                AppendLabeled("direction", reflection.Direction);
                AppendLabeled("fadeDirection", reflection.FadeDirection);
                AppendLabeled("scale", reflection.ScaleX, reflection.ScaleY);
                AppendLabeled("skew", reflection.SkewX, reflection.SkewY);
                _out.Append(" align ");
                _out.Append(PsdlNames.Of(reflection.Alignment));
                AppendLabeled("rotateWithShape", reflection.RotateWithShape);
                break;
            case BlurEffect blur:
                _out.Append("Blur");
                AppendLabeled("radius", blur.Radius);
                AppendLabeled("grow", blur.GrowBounds);
                break;
            case FillOverlayEffect overlay:
                _out.Append("FillOverlay paint");
                AppendInteger(EnsurePaint(overlay.Paint));
                _out.Append(" blend ");
                _out.Append(PsdlNames.Of(overlay.Blend));
                break;
            default:
                throw new NotSupportedException(
                    string.Create(CultureInfo.InvariantCulture, $"The text form has no clause for the layer effect {effect.GetType().Name}."));
        }
    }

    private void WriteDrawImage(DrawImageView view)
    {
        int image = EnsureImage(view.Image);
        StartLine();
        _out.Append("DrawImage img");
        AppendInteger(image);
        AppendMatrix(view.Transform);
        RectangleF source = view.SourceRect;
        if (!IsUnitRect(source))
        {
            _out.Append(" src");
            AppendRect(source);
        }

        if (view.Interpolation != ImageInterpolation.Bilinear)
        {
            _out.Append(" interpolation ");
            _out.Append(PsdlNames.Of(view.Interpolation));
        }

        if (!PsdlNumber.IsWhole(view.Opacity, 1))
        {
            AppendLabeled("opacity", view.Opacity);
        }

        _out.EndLine();
    }

    private void WriteDrawGlyphRun(DrawGlyphRunView view)
    {
        int run = EnsureRun(view.GlyphRun);
        int fill = view.FillPaint is { } fillPaint ? EnsurePaint(fillPaint) : 0;
        int stroke = 0;
        int strokePaint = 0;
        if (view.Stroke is { } strokeId && view.StrokePaint is { } strokePaintId)
        {
            stroke = EnsureStroke(strokeId);
            strokePaint = EnsurePaint(strokePaintId);
        }

        StartLine();
        _out.Append("DrawGlyphRun run");
        AppendInteger(run);
        if (view.FillPaint is not null)
        {
            _out.Append(" fill paint");
            AppendInteger(fill);
        }

        if (view.Stroke is not null)
        {
            _out.Append(" stroke stroke");
            AppendInteger(stroke);
            _out.Append(" paint");
            AppendInteger(strokePaint);
        }

        _out.EndLine();
    }

    // ------------------------------------------------------------------ definitions on first use

    private int EnsurePath(PathId id)
    {
        int name = _pathNames[id.Index];
        if (name != 0)
        {
            return name;
        }

        Path path = _list.Resources[id];
        name = ++_pathCount;
        _pathNames[id.Index] = name;
        StartLine();
        _out.Append("path");
        AppendInteger(name);
        _out.Append(" =");
        if (path.IsEmpty)
        {
            _out.Append(" empty");
        }
        else
        {
            ReadOnlySpan<Vector2> points = path.Points;
            int next = 0;
            foreach (PathVerb verb in path.Verbs)
            {
                switch (verb)
                {
                    case PathVerb.MoveTo:
                        AppendVerb('M', points, ref next, 1);
                        break;
                    case PathVerb.LineTo:
                        AppendVerb('L', points, ref next, 1);
                        break;
                    case PathVerb.QuadTo:
                        AppendVerb('Q', points, ref next, 2);
                        break;
                    case PathVerb.CubicTo:
                        AppendVerb('C', points, ref next, 3);
                        break;
                    case PathVerb.Close:
                        _out.Append(" Z");
                        break;
                    default:
                        throw new InvalidOperationException("The path has a verb that is not defined, so it has no text form.");
                }
            }
        }

        _out.EndLine();
        return name;
    }

    private void AppendVerb(char letter, ReadOnlySpan<Vector2> points, ref int next, int pointCount)
    {
        _out.Append(' ');
        _out.Append(letter);
        for (int i = 0; i < pointCount; i++)
        {
            Vector2 point = points[next++];
            AppendNumberToken(point.X);
            AppendNumberToken(point.Y);
        }
    }

    private int EnsureStroke(StrokeId id)
    {
        int name = _strokeNames[id.Index];
        if (name != 0)
        {
            return name;
        }

        StrokeStyle stroke = _list.Resources[id];
        name = ++_strokeCount;
        _strokeNames[id.Index] = name;
        StartLine();
        _out.Append("stroke");
        AppendInteger(name);
        _out.Append(" = width");
        AppendNumberToken(stroke.Width);
        if (stroke.Cap != StrokeCap.Flat)
        {
            _out.Append(" cap ");
            _out.Append(PsdlNames.Of(stroke.Cap));
        }

        if (stroke.Join != StrokeJoin.Miter)
        {
            _out.Append(" join ");
            _out.Append(PsdlNames.Of(stroke.Join));
        }

        if (!PsdlNumber.IsWhole(stroke.MiterLimit, 10))
        {
            AppendLabeled("miterLimit", stroke.MiterLimit);
        }

        if (stroke.IsDashed)
        {
            _out.Append(" dash");
            foreach (float dash in stroke.DashArray)
            {
                AppendNumberToken(dash);
            }
        }

        if (!PsdlNumber.IsWhole(stroke.DashOffset, 0))
        {
            AppendLabeled("dashOffset", stroke.DashOffset);
        }

        if (!stroke.CapsOnDashes)
        {
            _out.Append(" capsOnDashes false");
        }

        _out.EndLine();
        return name;
    }

    private int EnsurePaint(PaintId id)
    {
        int name = _paintNames[id.Index];
        if (name != 0)
        {
            return name;
        }

        Paint paint = _list.Resources[id];
        Enter();
        switch (paint)
        {
            case ShapeGradientPaint shape:
                EnsurePath(shape.Boundary);
                break;
            case PatternPaint pattern:
                if (pattern.TileSubList is { } tile)
                {
                    EnsureSubList(tile);
                }
                else if (pattern.TileImage is { } tileImage)
                {
                    EnsureImage(tileImage);
                }

                break;
            case ImagePaint imagePaint:
                EnsureImage(imagePaint.Image);
                break;
        }

        Leave();
        name = ++_paintCount;
        _paintNames[id.Index] = name;
        StartLine();
        _out.Append("paint");
        AppendInteger(name);
        _out.Append(" = ");
        WritePaintBody(paint);
        _out.EndLine();
        return name;
    }

    private void WritePaintBody(Paint paint)
    {
        switch (paint)
        {
            case SolidPaint solid:
                _out.Append("Solid");
                AppendColor(solid.Color);
                break;
            case LinearGradientPaint linear:
                _out.Append("LinearGradient start");
                AppendPoint(linear.Start);
                _out.Append(" end");
                AppendPoint(linear.End);
                AppendStops(linear.Stops);
                if (linear.Extend != ExtendMode.Pad)
                {
                    _out.Append(" extend ");
                    _out.Append(PsdlNames.Of(linear.Extend));
                }

                AppendGradientTail(linear.Space, linear.AlphaInterpolation, linear.Transform);
                break;
            case RadialGradientPaint radial:
                _out.Append("RadialGradient focal");
                AppendPoint(radial.FocalCenter);
                AppendLabeled("focalRadius", radial.FocalRadius);
                _out.Append(" center");
                AppendPoint(radial.Center);
                AppendLabeled("radius", radial.Radius);
                AppendStops(radial.Stops);
                if (radial.Extend != ExtendMode.Pad)
                {
                    _out.Append(" extend ");
                    _out.Append(PsdlNames.Of(radial.Extend));
                }

                AppendGradientTail(radial.Space, radial.AlphaInterpolation, radial.Transform);
                break;
            case SweepGradientPaint sweep:
                _out.Append("SweepGradient center");
                AppendPoint(sweep.Center);
                AppendLabeled("startAngle", sweep.StartAngle);
                AppendLabeled("endAngle", sweep.EndAngle);
                AppendStops(sweep.Stops);
                if (sweep.Extend != ExtendMode.Pad)
                {
                    _out.Append(" extend ");
                    _out.Append(PsdlNames.Of(sweep.Extend));
                }

                AppendGradientTail(sweep.Space, sweep.AlphaInterpolation, sweep.Transform);
                break;
            case RectGradientPaint rect:
                _out.Append("RectGradient focus");
                AppendRect(rect.Focus);
                _out.Append(" bounds");
                AppendRect(rect.Bounds);
                AppendStops(rect.Stops);
                AppendGradientTail(rect.Space, rect.AlphaInterpolation, rect.Transform);
                break;
            case ShapeGradientPaint shape:
                _out.Append("ShapeGradient path");
                AppendInteger(_pathNames[shape.Boundary.Index]);
                _out.Append(" focus");
                AppendRect(shape.Focus);
                AppendStops(shape.Stops);
                AppendGradientTail(shape.Space, shape.AlphaInterpolation, shape.Transform);
                break;
            case PatternPaint pattern:
                if (pattern.TileSubList is { } tile)
                {
                    _out.Append("Pattern sub");
                    AppendInteger(_subListNames[tile.Index]);
                }
                else
                {
                    _out.Append("Pattern img");
                    AppendInteger(_imageNames[pattern.TileImage!.Value.Index]);
                }

                _out.Append(" tile");
                AppendRect(pattern.TileRect);
                AppendTransformClause(pattern.Transform);
                break;
            case ImagePaint image:
                _out.Append("Image img");
                AppendInteger(_imageNames[image.Image.Index]);
                if (image.TileMode != ImageTileMode.None)
                {
                    _out.Append(" mode ");
                    _out.Append(PsdlNames.Of(image.TileMode));
                }

                if (image.Alignment != ImageAlignment.TopLeft)
                {
                    _out.Append(" align ");
                    _out.Append(PsdlNames.Of(image.Alignment));
                }

                if (!PsdlNumber.IsWhole(image.ScaleX, 1) || !PsdlNumber.IsWhole(image.ScaleY, 1))
                {
                    AppendLabeled("scale", image.ScaleX, image.ScaleY);
                }

                AppendTransformClause(image.Transform);
                break;
            default:
                throw new NotSupportedException(
                    string.Create(CultureInfo.InvariantCulture, $"The text form has no clause for the paint type {paint.GetType().Name} yet."));
        }
    }

    private void AppendStops(GradientStops stops)
    {
        foreach (GradientStop stop in stops.AsSpan())
        {
            _out.Append(" stop");
            AppendNumberToken(stop.Offset);
            AppendColor(stop.Color);
        }
    }

    private void AppendGradientTail(GradientSpace space, AlphaInterpolation alpha, Matrix3x2 transform)
    {
        if (space != GradientSpace.Srgb)
        {
            _out.Append(" space ");
            _out.Append(PsdlNames.Of(space));
        }

        if (alpha != AlphaInterpolation.Premultiplied)
        {
            _out.Append(" alpha ");
            _out.Append(PsdlNames.Of(alpha));
        }

        AppendTransformClause(transform);
    }

    private void AppendTransformClause(Matrix3x2 transform)
    {
        if (!IsIdentity(transform))
        {
            _out.Append(" transform");
            AppendMatrix(transform);
        }
    }

    private int EnsureImage(ImageId id)
    {
        int name = _imageNames[id.Index];
        if (name != 0)
        {
            return name;
        }

        if (_list.Resources[id] is not ImageResource image)
        {
            throw new InvalidOperationException("The image table holds an entry that is not an ImageResource, so it has no text form.");
        }

        Enter();
        int content = image.VectorContent is { } contentId ? EnsureSubList(contentId) : 0;
        EnsureImageEffects(image.Effects);
        Leave();
        name = ++_imageCount;
        _imageNames[id.Index] = name;
        StartLine();
        _out.Append("img");
        AppendInteger(name);
        _out.Append(" = ");
        if (image.IsVector)
        {
            _out.Append("Vector blob ");
            AppendBlob(image.Source);
            _out.Append(" format ");
            _out.Append(PsdlNames.Of(image.Format));
            _out.Append(" content sub");
            AppendInteger(content);
            SizeF intrinsic = image.VectorSize.GetValueOrDefault();
            AppendLabeled("intrinsic", intrinsic.Width, intrinsic.Height);
            if (image.PixelSize.Width != 0 || image.PixelSize.Height != 0)
            {
                _out.Append(" size");
                AppendIntegerToken(image.PixelSize.Width);
                _out.Append(' ');
                AppendInteger(image.PixelSize.Height);
            }
        }
        else
        {
            _out.Append("Raster blob ");
            AppendBlob(image.Source);
            _out.Append(" format ");
            _out.Append(PsdlNames.Of(image.Format));
            _out.Append(" size");
            AppendIntegerToken(image.PixelSize.Width);
            _out.Append(' ');
            AppendInteger(image.PixelSize.Height);
        }

        if (!PsdlNumber.IsWhole(image.DpiX, 0) || !PsdlNumber.IsWhole(image.DpiY, 0))
        {
            AppendLabeled("dpi", image.DpiX, image.DpiY);
        }

        if (image.ColorSpace != ImageColorSpace.Srgb)
        {
            _out.Append(" colorSpace ");
            _out.Append(PsdlNames.Of(image.ColorSpace));
        }

        if (image.IccProfile is { } icc)
        {
            _out.Append(" icc ");
            AppendBlob(icc);
        }

        if (!IsUnitRect(image.Crop))
        {
            _out.Append(" crop");
            AppendRect(image.Crop);
        }

        foreach (ImageEffect effect in image.Effects.AsSpan())
        {
            _out.Append(" effect ");
            WriteImageEffect(effect);
        }

        _out.EndLine();
        return name;
    }

    private void EnsureImageEffects(ImageEffectChain chain)
    {
        foreach (ImageEffect effect in chain.AsSpan())
        {
            if (effect is FillOverlayImageEffect overlay)
            {
                EnsurePaint(overlay.Paint);
            }
            else if (effect is AlphaModulateEffect modulate)
            {
                EnsureImageEffects(modulate.Content);
            }
        }
    }

    private void WriteImageEffect(ImageEffect effect)
    {
        switch (effect)
        {
            case AlphaBiLevelEffect alphaBiLevel:
                _out.Append("AlphaBiLevel");
                AppendLabeled("threshold", alphaBiLevel.Threshold);
                break;
            case AlphaCeilingEffect:
                _out.Append("AlphaCeiling");
                break;
            case AlphaFloorEffect:
                _out.Append("AlphaFloor");
                break;
            case AlphaInverseEffect inverse:
                _out.Append("AlphaInverse");
                if (inverse.Color is { } color)
                {
                    _out.Append(" color");
                    AppendColor(color);
                }

                break;
            case AlphaModulateEffect modulate:
                _out.Append("AlphaModulate (");
                bool first = true;
                foreach (ImageEffect nested in modulate.Content.AsSpan())
                {
                    _out.Append(first ? "effect " : " effect ");
                    first = false;
                    WriteImageEffect(nested);
                }

                _out.Append(')');
                break;
            case AlphaModulateFixedEffect fixedAmount:
                _out.Append("AlphaModulateFixed");
                AppendLabeled("amount", fixedAmount.Amount);
                break;
            case AlphaReplaceEffect replace:
                _out.Append("AlphaReplace");
                AppendLabeled("alpha", replace.Alpha);
                break;
            case BiLevelEffect biLevel:
                _out.Append("BiLevel");
                AppendLabeled("threshold", biLevel.Threshold);
                break;
            case BlurImageEffect blur:
                _out.Append("BlurImage");
                AppendLabeled("radius", blur.Radius);
                AppendLabeled("grow", blur.Grow);
                break;
            case ColorChangeEffect change:
                _out.Append("ColorChange from");
                AppendColor(change.From);
                _out.Append(" to");
                AppendColor(change.To);
                AppendLabeled("useAlpha", change.UseAlpha);
                break;
            case ColorReplaceEffect replaceColor:
                _out.Append("ColorReplace color");
                AppendColor(replaceColor.Color);
                break;
            case DuotoneEffect duotone:
                _out.Append("Duotone color1");
                AppendColor(duotone.Color1);
                _out.Append(" color2");
                AppendColor(duotone.Color2);
                break;
            case FillOverlayImageEffect overlay:
                _out.Append("FillOverlayImage paint");
                AppendInteger(EnsurePaint(overlay.Paint));
                _out.Append(" blend ");
                _out.Append(PsdlNames.Of(overlay.Blend));
                break;
            case GrayscaleEffect:
                _out.Append("Grayscale");
                break;
            case HslEffect hsl:
                _out.Append("Hsl hue");
                AppendIntegerToken(hsl.Hue.Units);
                AppendLabeled("saturation", hsl.Saturation);
                AppendLabeled("luminance", hsl.Luminance);
                break;
            case LuminanceEffect luminance:
                _out.Append("Luminance");
                AppendLabeled("brightness", luminance.Brightness);
                AppendLabeled("contrast", luminance.Contrast);
                break;
            case TintEffect tint:
                _out.Append("Tint hue");
                AppendIntegerToken(tint.Hue.Units);
                AppendLabeled("amount", tint.Amount);
                break;
            default:
                throw new NotSupportedException(
                    string.Create(CultureInfo.InvariantCulture, $"The text form has no clause for the image effect {effect.GetType().Name}."));
        }
    }

    private int EnsureSubList(SubListId id)
    {
        int name = _subListNames[id.Index];
        if (name != 0)
        {
            return name;
        }

        SubList subList = _list.Resources[id];
        name = ++_subListCount;
        _subListNames[id.Index] = name;
        StartLine();
        _out.Append("sub");
        AppendInteger(name);
        _out.Append(" = {");
        _out.EndLine();
        int outer = _indent;
        Enter();
        WriteCommands(subList.Commands, subList.Payloads, outer + 1);
        Leave();
        _indent = outer;
        StartLine();
        _out.Append('}');
        _out.EndLine();
        return name;
    }

    private int EnsureRun(GlyphRunId id)
    {
        int name = _runNames[id.Index];
        if (name != 0)
        {
            return name;
        }

        if (_list.Resources[id] is not GlyphRun run)
        {
            throw new InvalidOperationException("The glyph-run table holds an entry that is not a GlyphRun, so it has no text form.");
        }

        int face = EnsureFace(run.Face.Identity);
        name = ++_runCount;
        _runNames[id.Index] = name;
        StartLine();
        _out.Append("run");
        AppendInteger(name);
        _out.Append(" = GlyphRun {");
        _out.EndLine();

        int inner = _indent + 1;
        StartLine(inner);
        _out.Append("face face");
        AppendInteger(face);
        _out.EndLine();
        StartLine(inner);
        _out.Append("em");
        AppendNumberToken(run.EmSize);
        _out.EndLine();
        StartLine(inner);
        _out.Append("origin");
        AppendPoint(run.Origin);
        _out.EndLine();
        if (run.Orientation != GlyphOrientation.Horizontal)
        {
            StartLine(inner);
            _out.Append("orientation ");
            _out.Append(PsdlNames.Of(run.Orientation));
            _out.EndLine();
        }

        if (run.BidiLevel != 0)
        {
            StartLine(inner);
            _out.Append("bidi");
            AppendIntegerToken(run.BidiLevel);
            _out.EndLine();
        }

        if (run.Language is { } language)
        {
            StartLine(inner);
            _out.Append("lang ");
            AppendString(language);
            _out.EndLine();
        }

        // A width or an angle that rounds to 0 in the text is the default, so the clause is left out as for every default.
        if (!PsdlNumber.IsWhole(run.SyntheticStyle.BoldWidth, 0))
        {
            StartLine(inner);
            _out.Append("bold");
            AppendNumberToken(run.SyntheticStyle.BoldWidth);
            _out.EndLine();
        }

        if (!PsdlNumber.IsWhole(run.SyntheticStyle.ObliqueAngle, 0))
        {
            StartLine(inner);
            _out.Append("oblique");
            AppendNumberToken(run.SyntheticStyle.ObliqueAngle);
            _out.EndLine();
        }

        StartLine(inner);
        _out.Append("text ");
        AppendString(run.SourceText);
        _out.EndLine();

        ReadOnlySpan<uint> glyphIds = run.GlyphIds;
        ReadOnlySpan<float> advances = run.Positions.Advances;
        ReadOnlySpan<PointF> offsets = run.Positions.Offsets;
        ReadOnlySpan<GlyphCluster> clusters = run.Clusters;
        ReadOnlySpan<VerticalGlyphForm> forms = run.GlyphForms;
        for (int i = 0; i < glyphIds.Length; i++)
        {
            StartLine(inner);
            _out.Append("glyph ");
            AppendUnsigned(glyphIds[i]);
            AppendNumberToken(advances[i]);
            AppendPoint(offsets[i]);
            _out.Append(' ');
            AppendInteger(clusters[i].Start);
            _out.Append(' ');
            AppendInteger(clusters[i].Length);
            if (forms[i] == VerticalGlyphForm.Rotated90)
            {
                _out.Append(" Rotated90");
            }

            _out.EndLine();
        }

        StartLine();
        _out.Append('}');
        _out.EndLine();
        return name;
    }

    private int EnsureFace(FontFaceIdentity identity)
    {
        if (_faceNames.TryGetValue(identity, out int name))
        {
            return name;
        }

        name = _faceNames.Count + 1;
        _faceNames.Add(identity, name);
        StartLine();
        _out.Append("face");
        AppendInteger(name);
        _out.Append(" = Face ");
        AppendString(identity.Family);
        _out.Append(" weight");
        AppendIntegerToken(identity.Weight);
        _out.Append(" stretch ");
        _out.Append(PsdlNames.Of(identity.Stretch));
        _out.Append(" style ");
        _out.Append(PsdlNames.Of(identity.Style));
        _out.Append(" index");
        AppendIntegerToken(identity.FaceIndex);
        _out.Append(" hash sha256:");
        AppendHex(identity.ContentHash);
        _out.EndLine();
        return name;
    }

    // A link target (section 5.7).
    private int EnsureLink(LinkId id)
    {
        int name = _linkNames[id.Index];
        if (name != 0)
        {
            return name;
        }

        if (_list.Resources[id] is not LinkTarget link)
        {
            throw new InvalidOperationException("The link-target table holds an entry that is not a LinkTarget, so it has no text form.");
        }

        name = ++_linkCount;
        _linkNames[id.Index] = name;
        StartLine();
        _out.Append("link");
        AppendInteger(name);
        _out.Append(" = ");
        switch (link.Kind)
        {
            case LinkTargetKind.Uri:
                _out.Append("Uri ");
                AppendString(link.Uri!);
                break;
            case LinkTargetKind.Page:
                _out.Append("Page");
                AppendIntegerToken(link.PageIndex!.Value);
                break;
            case LinkTargetKind.NamedAction:
                _out.Append("NamedAction ");
                _out.Append(PsdlNames.Of(link.Action!.Value));
                break;
            default:
                _out.Append("Email ");
                AppendString(link.EmailAddress!);
                if (link.EmailSubject is { } subject)
                {
                    _out.Append(" subject ");
                    AppendString(subject);
                }

                break;
        }

        if (link.ScreenTip is { } tip)
        {
            _out.Append(" tip ");
            AppendString(tip);
        }

        _out.EndLine();
        return name;
    }

    // A structure tag (section 5.7): the role, the attributes that are present and one clause per associated content item. The bytes of an
    // item stay out of the text; its media type, its length and its SHA-256 identify them.
    private int EnsureTag(TagId id)
    {
        int name = _tagNames[id.Index];
        if (name != 0)
        {
            return name;
        }

        if (_list.Resources[id] is not StructureTag tag)
        {
            throw new InvalidOperationException("The structure-tag table holds an entry that is not a StructureTag, so it has no text form.");
        }

        name = ++_tagCount;
        _tagNames[id.Index] = name;
        StartLine();
        _out.Append("tag");
        AppendInteger(name);
        _out.Append(" = Tag ");
        _out.Append(PsdlNames.Of(tag.Role));
        if (tag.AlternateText is { } alternateText)
        {
            _out.Append(" alt ");
            AppendString(alternateText);
        }

        if (tag.ActualText is { } actualText)
        {
            _out.Append(" actual ");
            AppendString(actualText);
        }

        if (tag.Language is { } language)
        {
            _out.Append(" lang ");
            AppendString(language);
        }

        if (tag.Title is { } title)
        {
            _out.Append(" title ");
            AppendString(title);
        }

        if (tag.BoundingBox is { } box)
        {
            _out.Append(" bbox");
            AppendRect(box);
        }

        if (tag.ReadingOrder is { } order)
        {
            _out.Append(" order");
            AppendIntegerToken(order);
        }

        if (tag.HeaderScope is { } scope)
        {
            _out.Append(" scope ");
            _out.Append(PsdlNames.Of(scope));
        }

        if (tag.RowSpan is { } rows)
        {
            _out.Append(" rowspan");
            AppendIntegerToken(rows);
        }

        if (tag.ColumnSpan is { } columns)
        {
            _out.Append(" colspan");
            AppendIntegerToken(columns);
        }

        if (tag.ListNumbering is { } numbering)
        {
            _out.Append(" numbering ");
            _out.Append(PsdlNames.Of(numbering));
        }

        foreach (AssociatedContent item in tag.AssociatedContent)
        {
            _out.Append(" content ");
            AppendString(item.MediaType);
            if (item.Name is { } itemName)
            {
                _out.Append(" name ");
                AppendString(itemName);
            }

            _out.Append(" length");
            AppendIntegerToken(item.Length);
            _out.Append(' ');
            AppendBlob(BlobId.Compute(item.Bytes.Span));
        }

        _out.EndLine();
        return name;
    }

    // ------------------------------------------------------------------ tokens

    private void StartLine()
    {
        StartLine(_indent);
    }

    private void StartLine(int indent)
    {
        if (indent > 0)
        {
            _out.Append(' ', indent * 2);
        }
    }

    private void Enter()
    {
        if (++_nesting > MaxNesting)
        {
            throw new InvalidOperationException("The resources of the display list refer to one another in a chain that is too long or a cycle, so it has no text form.");
        }
    }

    private void Leave()
    {
        _nesting--;
    }

    private void AppendWord(string word)
    {
        _out.Append(' ');
        _out.Append(word);
    }

    private void AppendNumber(float value)
    {
        Span<char> span = _out.GetSpan(PsdlNumber.MaxPlainLength + 8);
        _out.Advance(PsdlNumber.Write(value, span));
    }

    // A space and then the number.
    private void AppendNumberToken(float value)
    {
        _out.Append(' ');
        AppendNumber(value);
    }

    private void AppendIntegerToken(long value)
    {
        _out.Append(' ');
        AppendInteger(value);
    }

    private void AppendInteger(long value)
    {
        Span<char> span = _out.GetSpan(24);
        value.TryFormat(span, out int written, default, CultureInfo.InvariantCulture);
        _out.Advance(written);
    }

    private void AppendUnsigned(uint value)
    {
        Span<char> span = _out.GetSpan(16);
        value.TryFormat(span, out int written, default, CultureInfo.InvariantCulture);
        _out.Advance(written);
    }

    private void AppendLabeled(string label, float value)
    {
        _out.Append(' ');
        _out.Append(label);
        AppendNumberToken(value);
    }

    private void AppendLabeled(string label, float first, float second)
    {
        _out.Append(' ');
        _out.Append(label);
        AppendNumberToken(first);
        AppendNumberToken(second);
    }

    private void AppendLabeled(string label, bool value)
    {
        _out.Append(' ');
        _out.Append(label);
        _out.Append(value ? " true" : " false");
    }

    private void AppendPoint(PointF point)
    {
        _out.Append(" (");
        AppendNumber(point.X);
        AppendNumberToken(point.Y);
        _out.Append(')');
    }

    private void AppendRect(RectangleF rect)
    {
        _out.Append(" (");
        AppendNumber(rect.X);
        AppendNumberToken(rect.Y);
        AppendNumberToken(rect.Width);
        AppendNumberToken(rect.Height);
        _out.Append(')');
    }

    private void AppendMatrix(Matrix3x2 matrix)
    {
        _out.Append(" [");
        AppendNumber(matrix.M11);
        AppendNumberToken(matrix.M12);
        AppendNumberToken(matrix.M21);
        AppendNumberToken(matrix.M22);
        AppendNumberToken(matrix.M31);
        AppendNumberToken(matrix.M32);
        _out.Append(']');
    }

    private void AppendColor(ColorF color)
    {
        _out.Append(" rgba(");
        AppendNumber(color.R);
        AppendNumberToken(color.G);
        AppendNumberToken(color.B);
        AppendNumberToken(color.A);
        _out.Append(')');
    }

    private void AppendBlob(BlobId blob)
    {
        _out.Append("sha256:");
        Span<char> span = _out.GetSpan(BlobId.HexLength);
        blob.TryFormat(span, out int written, default, CultureInfo.InvariantCulture);
        _out.Advance(written);
    }

    private void AppendHex(ReadOnlySpan<byte> bytes)
    {
        Span<char> span = _out.GetSpan(bytes.Length * 2);
        Convert.TryToHexStringLower(bytes, span, out int written);
        _out.Advance(written);
    }

    // The string of section 4: the characters themselves except those of the fixed table, which are escaped.
    private void AppendString(string text)
    {
        _out.Append('"');
        int runStart = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
                continue;
            }

            if (!NeedsEscape(c))
            {
                continue;
            }

            _out.Append(text.AsSpan(runStart, i - runStart));
            runStart = i + 1;
            switch (c)
            {
                case '"':
                    _out.Append("\\\"");
                    break;
                case '\\':
                    _out.Append("\\\\");
                    break;
                case '\n':
                    _out.Append("\\n");
                    break;
                case '\r':
                    _out.Append("\\r");
                    break;
                case '\t':
                    _out.Append("\\t");
                    break;
                default:
                    AppendUnicodeEscape(c);
                    break;
            }
        }

        _out.Append(text.AsSpan(runStart));
        _out.Append('"');
    }

    private static bool NeedsEscape(char c)
    {
        return c < 0x20
            || c == '"'
            || c == '\\'
            || (c >= 0x7F && c <= 0x9F)
            || c == 0xAD
            || c == 0x61C
            || c == 0x180E
            || (c >= 0x200B && c <= 0x200F)
            || (c >= 0x2028 && c <= 0x202E)
            || (c >= 0x2060 && c <= 0x206F)
            || c == 0xFEFF
            || (c >= 0xFFF9 && c <= 0xFFFB)
            || char.IsSurrogate(c);
    }

    private void AppendUnicodeEscape(char c)
    {
        const string Digits = "0123456789ABCDEF";
        _out.Append("\\u{");
        _out.Append(Digits[(c >> 12) & 0xF]);
        _out.Append(Digits[(c >> 8) & 0xF]);
        _out.Append(Digits[(c >> 4) & 0xF]);
        _out.Append(Digits[c & 0xF]);
        _out.Append('}');
    }

    // ------------------------------------------------------------------ defaults

    private static bool IsIdentity(Matrix3x2 m)
    {
        return PsdlNumber.IsWhole(m.M11, 1)
            && PsdlNumber.IsWhole(m.M12, 0)
            && PsdlNumber.IsWhole(m.M21, 0)
            && PsdlNumber.IsWhole(m.M22, 1)
            && PsdlNumber.IsWhole(m.M31, 0)
            && PsdlNumber.IsWhole(m.M32, 0);
    }

    private static bool IsUnitRect(RectangleF r)
    {
        return PsdlNumber.IsWhole(r.X, 0)
            && PsdlNumber.IsWhole(r.Y, 0)
            && PsdlNumber.IsWhole(r.Width, 1)
            && PsdlNumber.IsWhole(r.Height, 1);
    }

    private static bool IsOpaqueBlack(ColorF c)
    {
        return PsdlNumber.IsWhole(c.R, 0) && PsdlNumber.IsWhole(c.G, 0) && PsdlNumber.IsWhole(c.B, 0) && PsdlNumber.IsWhole(c.A, 1);
    }
}
