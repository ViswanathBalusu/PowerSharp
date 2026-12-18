// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Debug;

// The definitions of the resources (docs/formats/psdl-text.md sections 5.3 to 5.7): paths, paints, strokes, images with their effects,
// font faces and glyph runs.
internal sealed partial class PsdlTextInterpreter
{
    private readonly List<GradientStop> _stops = [];
    private readonly List<ImageEffect> _imageEffects = [];
    private ExtendMode _extend;
    private GradientSpace _space;
    private AlphaInterpolation _alpha;
    private Matrix3x2? _transform;

    // Reads the next clause keyword of a construct; false at the end of the line.
    private bool NextClause(out PsdlToken clause)
    {
        if (Peek().EndsStatement)
        {
            clause = default;
            return false;
        }

        clause = Next();
        if (clause.Kind != PsdlTokenKind.Word)
        {
            throw Fail(clause, "expected a clause keyword, found " + Describe(clause));
        }

        return true;
    }

    private DisplayListTextException UnknownClause(PsdlToken clause, PsdlToken construct)
    {
        return Fail(clause, "unknown clause " + Describe(clause) + " for " + Describe(construct));
    }

    // ------------------------------------------------------------------ paths (section 5.3)

    private PathId ReadPathDefinition()
    {
        PsdlToken first = Peek();
        _anchor = first;
        if (IsWord(first, "empty"))
        {
            Next();
            ExpectEndOfLine();
            return Builder.AddPath(Path.Empty);
        }

        _pathBuilder.Clear();
        bool open = false;
        bool hasSegment = false;
        bool closed = false;
        PsdlToken lastMove = first;
        while (!Peek().EndsStatement)
        {
            PsdlToken verb = Next();
            ReadOnlySpan<char> word = verb.Kind == PsdlTokenKind.Word ? _lex.Span(verb) : default;
            if (word.Length != 1)
            {
                throw Fail(verb, "expected a path verb (M, L, Q, C or Z) or 'empty', found " + Describe(verb));
            }

            switch (word[0])
            {
                case 'M':
                    if (open && !hasSegment)
                    {
                        throw Fail(lastMove, "the subpath started by this 'M' has no segment; follow it with L, Q, C or Z");
                    }

                    _pathBuilder.MoveTo(ReadVector());
                    lastMove = verb;
                    open = true;
                    hasSegment = false;
                    closed = false;
                    break;
                case 'L':
                    RequireSegmentPlace(verb, open, closed);
                    _pathBuilder.LineTo(ReadVector());
                    hasSegment = true;
                    break;
                case 'Q':
                    {
                        RequireSegmentPlace(verb, open, closed);
                        Vector2 control = ReadVector();
                        _pathBuilder.QuadTo(control, ReadVector());
                        hasSegment = true;
                        break;
                    }

                case 'C':
                    {
                        RequireSegmentPlace(verb, open, closed);
                        Vector2 control1 = ReadVector();
                        Vector2 control2 = ReadVector();
                        _pathBuilder.CubicTo(control1, control2, ReadVector());
                        hasSegment = true;
                        break;
                    }

                case 'Z':
                    RequireSegmentPlace(verb, open, closed);
                    _pathBuilder.Close();
                    closed = true;
                    hasSegment = true;
                    break;
                default:
                    throw Fail(verb, "expected a path verb (M, L, Q, C or Z), found " + Describe(verb));
            }
        }

        if (!open)
        {
            throw Fail(Peek(), "expected path data ('M' and a point) or 'empty'");
        }

        if (!hasSegment)
        {
            throw Fail(lastMove, "the subpath started by this 'M' has no segment; follow it with L, Q, C or Z");
        }

        ExpectEndOfLine();
        _anchor = first;
        return Builder.AddPath(_pathBuilder.ToPath());
    }

    private static void RequireSegmentPlace(PsdlToken verb, bool open, bool closed)
    {
        if (!open)
        {
            throw Fail(verb, "a segment needs a subpath that starts with 'M'");
        }

        if (closed)
        {
            throw Fail(verb, "a segment cannot follow 'Z'; start the next subpath with 'M'");
        }
    }

    // ------------------------------------------------------------------ strokes (section 5.5)

    private StrokeId ReadStrokeDefinition()
    {
        PsdlToken width = Next();
        _anchor = width;
        if (!IsWord(width, "width"))
        {
            throw Fail(width, "a stroke definition starts with 'width', found " + Describe(width));
        }

        float strokeWidth = ReadNumber();
        StrokeCap cap = StrokeCap.Flat;
        StrokeJoin join = StrokeJoin.Miter;
        float miterLimit = StrokeStyle.DefaultMiterLimit;
        float dashOffset = 0f;
        bool capsOnDashes = true;
        var dashes = new List<float>();
        int seen = 0;
        while (NextClause(out PsdlToken clause))
        {
            switch (_lex.Span(clause))
            {
                case "cap":
                    RequireOnce((seen & 1) == 0, clause);
                    seen |= 1;
                    cap = ReadEnum(s_strokeCaps, PsdlNames.Of, "stroke cap");
                    break;
                case "join":
                    RequireOnce((seen & 2) == 0, clause);
                    seen |= 2;
                    join = ReadEnum(s_strokeJoins, PsdlNames.Of, "stroke join");
                    break;
                case "miterLimit":
                    RequireOnce((seen & 4) == 0, clause);
                    seen |= 4;
                    miterLimit = ReadNumber();
                    break;
                case "dash":
                    RequireOnce((seen & 8) == 0, clause);
                    seen |= 8;
                    while (PeekIsNumber())
                    {
                        dashes.Add(ReadNumber());
                    }

                    if (dashes.Count < 2 || (dashes.Count & 1) != 0)
                    {
                        throw Fail(clause, "'dash' needs an even number of entries, at least two (on and off lengths)");
                    }

                    break;
                case "dashOffset":
                    RequireOnce((seen & 16) == 0, clause);
                    seen |= 16;
                    dashOffset = ReadNumber();
                    break;
                case "capsOnDashes":
                    RequireOnce((seen & 32) == 0, clause);
                    seen |= 32;
                    capsOnDashes = ReadBool();
                    break;
                default:
                    throw UnknownClause(clause, width);
            }
        }

        ExpectEndOfLine();
        _anchor = width;
        return Builder.AddStroke(new StrokeStyle(strokeWidth, cap, join, miterLimit, CollectionsMarshal.AsSpan(dashes), dashOffset, capsOnDashes));
    }

    // ------------------------------------------------------------------ paints (section 5.4)

    private PaintId ReadPaintDefinition()
    {
        PsdlToken kind = Next();
        _anchor = kind;
        if (kind.Kind != PsdlTokenKind.Word)
        {
            throw Fail(kind, "expected a paint kind (Solid, LinearGradient, ...), found " + Describe(kind));
        }

        Paint paint;
        switch (_lex.Span(kind))
        {
            case "Solid":
                {
                    ColorF color = ReadColor();
                    ExpectEndOfLine();
                    _anchor = kind;
                    paint = new SolidPaint(color);
                    break;
                }

            case "LinearGradient":
                paint = ReadLinearGradient(kind);
                break;
            case "RadialGradient":
                paint = ReadRadialGradient(kind);
                break;
            case "SweepGradient":
                paint = ReadSweepGradient(kind);
                break;
            case "RectGradient":
                paint = ReadRectGradient(kind);
                break;
            case "ShapeGradient":
                paint = ReadShapeGradient(kind);
                break;
            case "Pattern":
                paint = ReadPattern(kind);
                break;
            case "Image":
                paint = ReadImagePaint(kind);
                break;
            default:
                throw Fail(kind, "unknown paint kind " + Describe(kind) + "; expected Solid, LinearGradient, RadialGradient, SweepGradient, RectGradient, ShapeGradient, Pattern or Image");
        }

        _anchor = kind;
        return Builder.AddPaint(paint);
    }

    private void ResetGradient()
    {
        _stops.Clear();
        _extend = ExtendMode.Pad;
        _space = GradientSpace.Srgb;
        _alpha = AlphaInterpolation.Premultiplied;
        _transform = null;
    }

    // The clauses that the gradients share. Bits 16 to 19 of seen mark extend, space, alpha and transform; stop repeats.
    private bool ReadGradientClause(PsdlToken clause, ref int seen, bool allowExtend)
    {
        switch (_lex.Span(clause))
        {
            case "stop":
                {
                    float offset = ReadNumber();
                    _stops.Add(new GradientStop(offset, ReadColor()));
                    return true;
                }

            case "extend" when allowExtend:
                RequireOnce((seen & (1 << 16)) == 0, clause);
                seen |= 1 << 16;
                _extend = ReadEnum(s_extendModes, PsdlNames.Of, "extend mode");
                return true;
            case "space":
                RequireOnce((seen & (1 << 17)) == 0, clause);
                seen |= 1 << 17;
                _space = ReadEnum(s_gradientSpaces, PsdlNames.Of, "gradient space");
                return true;
            case "alpha":
                RequireOnce((seen & (1 << 18)) == 0, clause);
                seen |= 1 << 18;
                _alpha = ReadEnum(s_alphaInterpolations, PsdlNames.Of, "alpha interpolation");
                return true;
            case "transform":
                RequireOnce((seen & (1 << 19)) == 0, clause);
                seen |= 1 << 19;
                _transform = ReadMatrix();
                return true;
            default:
                return false;
        }
    }

    private GradientStops CollectStops(PsdlToken kind)
    {
        if (_stops.Count == 0)
        {
            throw Fail(kind, Describe(kind) + " needs at least one 'stop'");
        }

        return GradientStops.Create(CollectionsMarshal.AsSpan(_stops));
    }

    private LinearGradientPaint ReadLinearGradient(PsdlToken kind)
    {
        ResetGradient();
        PointF start = default;
        PointF end = default;
        int seen = 0;
        while (NextClause(out PsdlToken clause))
        {
            switch (_lex.Span(clause))
            {
                case "start":
                    RequireOnce((seen & 1) == 0, clause);
                    seen |= 1;
                    start = ReadPoint();
                    break;
                case "end":
                    RequireOnce((seen & 2) == 0, clause);
                    seen |= 2;
                    end = ReadPoint();
                    break;
                default:
                    if (!ReadGradientClause(clause, ref seen, allowExtend: true))
                    {
                        throw UnknownClause(clause, kind);
                    }

                    break;
            }
        }

        ExpectEndOfLine();
        RequireParam(seen, 0, kind, "start");
        RequireParam(seen, 1, kind, "end");
        GradientStops stops = CollectStops(kind);
        _anchor = kind;
        return new LinearGradientPaint(start, end, stops, _extend, _space, _alpha, _transform);
    }

    private RadialGradientPaint ReadRadialGradient(PsdlToken kind)
    {
        ResetGradient();
        PointF focal = default;
        float focalRadius = 0f;
        PointF center = default;
        float radius = 0f;
        int seen = 0;
        while (NextClause(out PsdlToken clause))
        {
            switch (_lex.Span(clause))
            {
                case "focal":
                    RequireOnce((seen & 1) == 0, clause);
                    seen |= 1;
                    focal = ReadPoint();
                    break;
                case "focalRadius":
                    RequireOnce((seen & 2) == 0, clause);
                    seen |= 2;
                    focalRadius = ReadNumber();
                    break;
                case "center":
                    RequireOnce((seen & 4) == 0, clause);
                    seen |= 4;
                    center = ReadPoint();
                    break;
                case "radius":
                    RequireOnce((seen & 8) == 0, clause);
                    seen |= 8;
                    radius = ReadNumber();
                    break;
                default:
                    if (!ReadGradientClause(clause, ref seen, allowExtend: true))
                    {
                        throw UnknownClause(clause, kind);
                    }

                    break;
            }
        }

        ExpectEndOfLine();
        RequireParam(seen, 0, kind, "focal");
        RequireParam(seen, 1, kind, "focalRadius");
        RequireParam(seen, 2, kind, "center");
        RequireParam(seen, 3, kind, "radius");
        GradientStops stops = CollectStops(kind);
        _anchor = kind;
        return new RadialGradientPaint(focal, focalRadius, center, radius, stops, _extend, _space, _alpha, _transform);
    }

    private SweepGradientPaint ReadSweepGradient(PsdlToken kind)
    {
        ResetGradient();
        PointF center = default;
        float startAngle = 0f;
        float endAngle = 0f;
        int seen = 0;
        while (NextClause(out PsdlToken clause))
        {
            switch (_lex.Span(clause))
            {
                case "center":
                    RequireOnce((seen & 1) == 0, clause);
                    seen |= 1;
                    center = ReadPoint();
                    break;
                case "startAngle":
                    RequireOnce((seen & 2) == 0, clause);
                    seen |= 2;
                    startAngle = ReadNumber();
                    break;
                case "endAngle":
                    RequireOnce((seen & 4) == 0, clause);
                    seen |= 4;
                    endAngle = ReadNumber();
                    break;
                default:
                    if (!ReadGradientClause(clause, ref seen, allowExtend: true))
                    {
                        throw UnknownClause(clause, kind);
                    }

                    break;
            }
        }

        ExpectEndOfLine();
        RequireParam(seen, 0, kind, "center");
        RequireParam(seen, 1, kind, "startAngle");
        RequireParam(seen, 2, kind, "endAngle");
        GradientStops stops = CollectStops(kind);
        _anchor = kind;
        return new SweepGradientPaint(center, startAngle, endAngle, stops, _extend, _space, _alpha, _transform);
    }

    private RectGradientPaint ReadRectGradient(PsdlToken kind)
    {
        ResetGradient();
        RectangleF focus = default;
        RectangleF bounds = default;
        int seen = 0;
        while (NextClause(out PsdlToken clause))
        {
            switch (_lex.Span(clause))
            {
                case "focus":
                    RequireOnce((seen & 1) == 0, clause);
                    seen |= 1;
                    focus = ReadRect();
                    break;
                case "bounds":
                    RequireOnce((seen & 2) == 0, clause);
                    seen |= 2;
                    bounds = ReadRect();
                    break;
                default:
                    if (!ReadGradientClause(clause, ref seen, allowExtend: false))
                    {
                        throw UnknownClause(clause, kind);
                    }

                    break;
            }
        }

        ExpectEndOfLine();
        RequireParam(seen, 0, kind, "focus");
        RequireParam(seen, 1, kind, "bounds");
        GradientStops stops = CollectStops(kind);
        _anchor = kind;
        return new RectGradientPaint(focus, bounds, stops, _space, _alpha, _transform);
    }

    private ShapeGradientPaint ReadShapeGradient(PsdlToken kind)
    {
        ResetGradient();
        PathId boundary = ReadPathName();
        RectangleF focus = default;
        int seen = 0;
        while (NextClause(out PsdlToken clause))
        {
            if (IsWord(clause, "focus"))
            {
                RequireOnce((seen & 1) == 0, clause);
                seen |= 1;
                focus = ReadRect();
            }
            else if (!ReadGradientClause(clause, ref seen, allowExtend: false))
            {
                throw UnknownClause(clause, kind);
            }
        }

        ExpectEndOfLine();
        RequireParam(seen, 0, kind, "focus");
        GradientStops stops = CollectStops(kind);
        _anchor = kind;
        return new ShapeGradientPaint(boundary, focus, stops, _space, _alpha, _transform);
    }

    private PatternPaint ReadPattern(PsdlToken kind)
    {
        PsdlToken target = Peek();
        NameKind targetKind = NameKind.Path;
        if (target.Kind != PsdlTokenKind.Word || !TryClassifyName(_lex.Span(target), out targetKind) || targetKind is not (NameKind.Sub or NameKind.Image))
        {
            throw Fail(Next(), "expected a sub-list name (for example sub1) or an image name (for example img1) after 'Pattern', found " + Describe(target));
        }

        SubListId subList = default;
        ImageId image = default;
        if (targetKind == NameKind.Sub)
        {
            subList = ReadSubListName();
        }
        else
        {
            image = ReadImageName();
        }

        RectangleF tile = default;
        Matrix3x2? transform = null;
        int seen = 0;
        while (NextClause(out PsdlToken clause))
        {
            switch (_lex.Span(clause))
            {
                case "tile":
                    RequireOnce((seen & 1) == 0, clause);
                    seen |= 1;
                    tile = ReadRect();
                    break;
                case "transform":
                    RequireOnce((seen & 2) == 0, clause);
                    seen |= 2;
                    transform = ReadMatrix();
                    break;
                default:
                    throw UnknownClause(clause, kind);
            }
        }

        ExpectEndOfLine();
        RequireParam(seen, 0, kind, "tile");
        _anchor = kind;
        return targetKind == NameKind.Sub ? PatternPaint.FromSubList(subList, tile, transform) : PatternPaint.FromImage(image, tile, transform);
    }

    private ImagePaint ReadImagePaint(PsdlToken kind)
    {
        ImageId image = ReadImageName();
        ImageTileMode mode = ImageTileMode.None;
        ImageAlignment alignment = ImageAlignment.TopLeft;
        float scaleX = 1f;
        float scaleY = 1f;
        Matrix3x2? transform = null;
        int seen = 0;
        while (NextClause(out PsdlToken clause))
        {
            switch (_lex.Span(clause))
            {
                case "mode":
                    RequireOnce((seen & 1) == 0, clause);
                    seen |= 1;
                    mode = ReadEnum(s_imageTileModes, PsdlNames.Of, "image tile mode");
                    break;
                case "align":
                    RequireOnce((seen & 2) == 0, clause);
                    seen |= 2;
                    alignment = ReadEnum(s_imageAlignments, PsdlNames.Of, "alignment");
                    break;
                case "scale":
                    RequireOnce((seen & 4) == 0, clause);
                    seen |= 4;
                    scaleX = ReadNumber();
                    scaleY = ReadNumber();
                    break;
                case "transform":
                    RequireOnce((seen & 8) == 0, clause);
                    seen |= 8;
                    transform = ReadMatrix();
                    break;
                default:
                    throw UnknownClause(clause, kind);
            }
        }

        ExpectEndOfLine();
        _anchor = kind;
        return new ImagePaint(image, mode, alignment, scaleX, scaleY, transform);
    }

    // ------------------------------------------------------------------ images (section 5.6)

    private ImageId ReadImageDefinition()
    {
        PsdlToken kind = Next();
        _anchor = kind;
        bool raster;
        if (IsWord(kind, "Raster"))
        {
            raster = true;
        }
        else if (IsWord(kind, "Vector"))
        {
            raster = false;
        }
        else
        {
            throw Fail(kind, "expected 'Raster' or 'Vector' after the image name, found " + Describe(kind));
        }

        BlobId blob = default;
        BlobId icc = default;
        ImageFormat format = ImageFormat.Png;
        Size2I pixelSize = default;
        float dpiX = 0f;
        float dpiY = 0f;
        ImageColorSpace colorSpace = ImageColorSpace.Srgb;
        RectangleF crop = default;
        SubListId content = default;
        SizeF intrinsic = default;
        int seen = 0;
        _imageEffects.Clear();
        while (NextClause(out PsdlToken clause))
        {
            switch (_lex.Span(clause))
            {
                case "blob":
                    RequireOnce((seen & 1) == 0, clause);
                    seen |= 1;
                    blob = ReadBlob();
                    break;
                case "format":
                    RequireOnce((seen & 2) == 0, clause);
                    seen |= 2;
                    format = ReadEnum(s_imageFormats, PsdlNames.Of, "image format");
                    break;
                case "size":
                    {
                        RequireOnce((seen & 4) == 0, clause);
                        seen |= 4;
                        int width = ReadInt32(0, int.MaxValue, "pixel width");
                        pixelSize = new Size2I(width, ReadInt32(0, int.MaxValue, "pixel height"));
                        break;
                    }

                case "dpi":
                    RequireOnce((seen & 8) == 0, clause);
                    seen |= 8;
                    dpiX = ReadNumber();
                    dpiY = ReadNumber();
                    break;
                case "colorSpace":
                    RequireOnce((seen & 16) == 0, clause);
                    seen |= 16;
                    colorSpace = ReadEnum(s_imageColorSpaces, PsdlNames.Of, "image color space");
                    break;
                case "icc":
                    RequireOnce((seen & 32) == 0, clause);
                    seen |= 32;
                    icc = ReadBlob();
                    break;
                case "crop":
                    RequireOnce((seen & 64) == 0, clause);
                    seen |= 64;
                    crop = ReadRect();
                    break;
                case "effect":
                    _imageEffects.Add(ReadImageEffect(0));
                    break;
                case "content":
                    RequireOnce((seen & 128) == 0, clause);
                    seen |= 128;
                    content = ReadSubListName();
                    break;
                case "intrinsic":
                    {
                        RequireOnce((seen & 256) == 0, clause);
                        seen |= 256;
                        float width = ReadNumber();
                        intrinsic = new SizeF(width, ReadNumber());
                        break;
                    }

                default:
                    throw UnknownClause(clause, kind);
            }
        }

        ExpectEndOfLine();
        RequireParam(seen, 0, kind, "blob");
        RequireParam(seen, 1, kind, "format");
        ImageEffectChain? effects = _imageEffects.Count == 0 ? null : ImageEffectChain.Create(CollectionsMarshal.AsSpan(_imageEffects));
        _imageEffects.Clear();
        _anchor = kind;
        ImageResource resource;
        if (raster)
        {
            RequireParam(seen, 2, kind, "size");
            RequireAbsent(seen, 7, kind, "content");
            RequireAbsent(seen, 8, kind, "intrinsic");
            resource = ImageResource.CreateRaster(
                blob,
                format,
                pixelSize,
                dpiX,
                dpiY,
                colorSpace,
                (seen & 32) != 0 ? icc : null,
                (seen & 64) != 0 ? crop : null,
                effects);
        }
        else
        {
            RequireParam(seen, 7, kind, "content");
            RequireParam(seen, 8, kind, "intrinsic");
            if (!PsdlNumber.IsWhole(dpiX, 0) || !PsdlNumber.IsWhole(dpiY, 0))
            {
                throw Fail(kind, "a vector image has no resolution; leave out 'dpi'");
            }

            if (colorSpace != ImageColorSpace.Srgb)
            {
                throw Fail(kind, "a vector image has no color space other than Srgb; leave out 'colorSpace'");
            }

            RequireAbsent(seen, 5, kind, "icc");
            resource = ImageResource.CreateVector(blob, format, content, intrinsic, (seen & 64) != 0 ? crop : null, effects, pixelSize);
        }

        return Builder.AddImage(resource);
    }

    private void RequireAbsent(int seen, int which, PsdlToken construct, string keyword)
    {
        if ((seen & (1 << which)) != 0)
        {
            throw Fail(construct, Describe(construct) + " does not use the clause '" + keyword + "'");
        }
    }

    // An effect of an image (section 5.6). Every parameter is read by its keyword, in any order, each once; a parameter that the
    // constructor has no default for must be there.
    private ImageEffect ReadImageEffect(int depth)
    {
        PsdlToken name = Next();
        if (name.Kind != PsdlTokenKind.Word)
        {
            throw Fail(name, "expected the name of an image effect, found " + Describe(name));
        }

        _anchor = name;
        int seen = 0;
        switch (_lex.Span(name))
        {
            case "AlphaBiLevel":
                {
                    float threshold = 0f;
                    while (NextParam(ref seen, out _, "threshold"))
                    {
                        threshold = ReadNumber();
                    }

                    RequireParam(seen, 0, name, "threshold");
                    _anchor = name;
                    return new AlphaBiLevelEffect(threshold);
                }

            case "AlphaCeiling":
                return new AlphaCeilingEffect();
            case "AlphaFloor":
                return new AlphaFloorEffect();
            case "AlphaInverse":
                {
                    ColorF? color = null;
                    while (NextParam(ref seen, out _, "color"))
                    {
                        color = ReadColor();
                    }

                    _anchor = name;
                    return new AlphaInverseEffect(color);
                }

            case "AlphaModulate":
                return ReadAlphaModulate(name, depth);
            case "AlphaModulateFixed":
                {
                    float amount = 1f;
                    while (NextParam(ref seen, out _, "amount"))
                    {
                        amount = ReadNumber();
                    }

                    _anchor = name;
                    return new AlphaModulateFixedEffect(amount);
                }

            case "AlphaReplace":
                {
                    float alpha = 0f;
                    while (NextParam(ref seen, out _, "alpha"))
                    {
                        alpha = ReadNumber();
                    }

                    RequireParam(seen, 0, name, "alpha");
                    _anchor = name;
                    return new AlphaReplaceEffect(alpha);
                }

            case "BiLevel":
                {
                    float threshold = 0f;
                    while (NextParam(ref seen, out _, "threshold"))
                    {
                        threshold = ReadNumber();
                    }

                    RequireParam(seen, 0, name, "threshold");
                    _anchor = name;
                    return new BiLevelEffect(threshold);
                }

            case "BlurImage":
                {
                    float radius = 0f;
                    bool grow = true;
                    while (NextParam(ref seen, out int which, "radius", "grow"))
                    {
                        if (which == 0)
                        {
                            radius = ReadNumber();
                        }
                        else
                        {
                            grow = ReadBool();
                        }
                    }

                    RequireParam(seen, 0, name, "radius");
                    _anchor = name;
                    return new BlurImageEffect(radius, grow);
                }

            case "ColorChange":
                {
                    ColorF from = default;
                    ColorF to = default;
                    bool useAlpha = true;
                    while (NextParam(ref seen, out int which, "from", "to", "useAlpha"))
                    {
                        switch (which)
                        {
                            case 0:
                                from = ReadColor();
                                break;
                            case 1:
                                to = ReadColor();
                                break;
                            default:
                                useAlpha = ReadBool();
                                break;
                        }
                    }

                    RequireParam(seen, 0, name, "from");
                    RequireParam(seen, 1, name, "to");
                    _anchor = name;
                    return new ColorChangeEffect(from, to, useAlpha);
                }

            case "ColorReplace":
                {
                    ColorF color = default;
                    while (NextParam(ref seen, out _, "color"))
                    {
                        color = ReadColor();
                    }

                    RequireParam(seen, 0, name, "color");
                    _anchor = name;
                    return new ColorReplaceEffect(color);
                }

            case "Duotone":
                {
                    ColorF first = default;
                    ColorF second = default;
                    while (NextParam(ref seen, out int which, "color1", "color2"))
                    {
                        if (which == 0)
                        {
                            first = ReadColor();
                        }
                        else
                        {
                            second = ReadColor();
                        }
                    }

                    RequireParam(seen, 0, name, "color1");
                    RequireParam(seen, 1, name, "color2");
                    _anchor = name;
                    return new DuotoneEffect(first, second);
                }

            case "FillOverlayImage":
                {
                    PaintId paint = ReadOverlayPaintName();
                    BlendMode blend = BlendMode.Normal;
                    while (NextParam(ref seen, out _, "blend"))
                    {
                        blend = ReadEnum(s_blendModes, PsdlNames.Of, "blend mode");
                    }

                    _anchor = name;
                    return new FillOverlayImageEffect(paint, blend);
                }

            case "Grayscale":
                return new GrayscaleEffect();
            case "Hsl":
                {
                    int hue = 0;
                    float saturation = 0f;
                    float luminance = 0f;
                    while (NextParam(ref seen, out int which, "hue", "saturation", "luminance"))
                    {
                        switch (which)
                        {
                            case 0:
                                hue = ReadInt32(int.MinValue, int.MaxValue, "hue");
                                break;
                            case 1:
                                saturation = ReadNumber();
                                break;
                            default:
                                luminance = ReadNumber();
                                break;
                        }
                    }

                    _anchor = name;
                    return new HslEffect(new Angle(hue), saturation, luminance);
                }

            case "Luminance":
                {
                    float brightness = 0f;
                    float contrast = 0f;
                    while (NextParam(ref seen, out int which, "brightness", "contrast"))
                    {
                        if (which == 0)
                        {
                            brightness = ReadNumber();
                        }
                        else
                        {
                            contrast = ReadNumber();
                        }
                    }

                    _anchor = name;
                    return new LuminanceEffect(brightness, contrast);
                }

            case "Tint":
                {
                    int hue = 0;
                    float amount = 0f;
                    while (NextParam(ref seen, out int which, "hue", "amount"))
                    {
                        if (which == 0)
                        {
                            hue = ReadInt32(int.MinValue, int.MaxValue, "hue");
                        }
                        else
                        {
                            amount = ReadNumber();
                        }
                    }

                    _anchor = name;
                    return new TintEffect(new Angle(hue), amount);
                }

            default:
                throw Fail(name, "unknown image effect " + Describe(name));
        }
    }

    // AlphaModulate ( effect ... effect ... ): the nested chain is read into the list of the image after the effects that are there.
    private AlphaModulateEffect ReadAlphaModulate(PsdlToken name, int depth)
    {
        ExpectPunct('(');
        if (depth >= AlphaModulateEffect.MaxNestingDepth)
        {
            throw Fail(name, string.Create(CultureInfo.InvariantCulture, $"AlphaModulate groups nest deeper than the limit of {AlphaModulateEffect.MaxNestingDepth}"));
        }

        int mark = _imageEffects.Count;
        while (true)
        {
            if (PeekPunct(')'))
            {
                Next();
                break;
            }

            PsdlToken token = Next();
            if (!IsWord(token, "effect"))
            {
                throw Fail(token, "expected 'effect' or ')' inside the AlphaModulate group, found " + Describe(token));
            }

            _imageEffects.Add(ReadImageEffect(depth + 1));
        }

        var chain = ImageEffectChain.Create(CollectionsMarshal.AsSpan(_imageEffects)[mark..]);
        _imageEffects.RemoveRange(mark, _imageEffects.Count - mark);
        _anchor = name;
        return new AlphaModulateEffect(chain);
    }

    // ------------------------------------------------------------------ font faces and glyph runs (section 5.7)

    private IFontFaceRef ReadFaceDefinition()
    {
        PsdlToken kind = Next();
        if (!IsWord(kind, "Face"))
        {
            throw Fail(kind, "expected 'Face' after the face name, found " + Describe(kind));
        }

        _anchor = kind;
        string family = ReadString();
        int weight = FontFaceIdentity.RegularWeight;
        FontFaceStretch stretch = FontFaceStretch.Normal;
        FontFaceStyle style = FontFaceStyle.Normal;
        int faceIndex = 0;
        byte[]? hash = null;
        int seen = 0;
        while (NextClause(out PsdlToken clause))
        {
            switch (_lex.Span(clause))
            {
                case "weight":
                    RequireOnce((seen & 1) == 0, clause);
                    seen |= 1;
                    weight = ReadInt32(FontFaceIdentity.MinWeight, FontFaceIdentity.MaxWeight, "weight");
                    break;
                case "stretch":
                    RequireOnce((seen & 2) == 0, clause);
                    seen |= 2;
                    stretch = ReadEnum(s_fontFaceStretches, PsdlNames.Of, "font stretch");
                    break;
                case "style":
                    RequireOnce((seen & 4) == 0, clause);
                    seen |= 4;
                    style = ReadEnum(s_fontFaceStyles, PsdlNames.Of, "font style");
                    break;
                case "index":
                    RequireOnce((seen & 8) == 0, clause);
                    seen |= 8;
                    faceIndex = ReadInt32(0, int.MaxValue, "face index");
                    break;
                case "hash":
                    RequireOnce((seen & 16) == 0, clause);
                    seen |= 16;
                    hash = ReadDigestBytes();
                    break;
                default:
                    throw UnknownClause(clause, kind);
            }
        }

        ExpectEndOfLine();
        if (hash is null)
        {
            throw Fail(kind, "a Face needs the clause 'hash' (the SHA-256 digest of the font program)");
        }

        _anchor = kind;
        var identity = FontFaceIdentity.Create(family, weight, stretch, style, faceIndex, hash);
        if (_faces is null)
        {
            throw Fail(kind, "the text names the font face \"" + family + "\" and the caller gave no IFontFaceResolver to supply it");
        }

        return _faces.Resolve(identity)
            ?? throw Fail(kind, "the font face resolver does not know the face \"" + family + "\" (weight " + weight.ToString(CultureInfo.InvariantCulture) + ", index " + faceIndex.ToString(CultureInfo.InvariantCulture) + ")");
    }

    // The state of a GlyphRun block that is being read.
    private sealed class RunState
    {
        internal RunState(PsdlToken anchor, string name)
        {
            Anchor = anchor;
            Name = name;
        }

        internal PsdlToken Anchor { get; }

        internal string Name { get; }

        internal int Seen { get; set; }

        internal IFontFaceRef? Face { get; set; }

        internal float EmSize { get; set; }

        internal PointF Origin { get; set; }

        internal GlyphOrientation Orientation { get; set; }

        internal int BidiLevel { get; set; }

        internal string? Language { get; set; }

        internal float BoldWidth { get; set; }

        internal float ObliqueAngle { get; set; }

        internal string? SourceText { get; set; }

        internal List<uint> GlyphIds { get; } = [];

        internal List<float> Advances { get; } = [];

        internal List<PointF> Offsets { get; } = [];

        internal List<GlyphCluster> Clusters { get; } = [];

        internal List<VerticalGlyphForm> Forms { get; } = [];
    }

    private void OpenRunBlock(PsdlToken nameToken, string name)
    {
        PsdlToken kind = Next();
        if (!IsWord(kind, "GlyphRun"))
        {
            throw Fail(kind, "expected 'GlyphRun' after the run name, found " + Describe(kind));
        }

        ExpectPunct('{');
        ExpectEndOfLine();
        _run = new RunState(kind, name);
    }

    private void ReadRunLine(PsdlToken first)
    {
        RunState run = _run ?? throw new InvalidOperationException("No GlyphRun block is open.");
        if (first.Kind == PsdlTokenKind.Punct && _lex.Span(first)[0] == '}')
        {
            ExpectEndOfLine();
            FinishRun(run, first);
            return;
        }

        if (first.Kind != PsdlTokenKind.Word)
        {
            throw Fail(first, "expected a GlyphRun clause or '}', found " + Describe(first));
        }

        switch (_lex.Span(first))
        {
            case "face":
                RequireOnce((run.Seen & 1) == 0, first);
                run.Seen |= 1;
                run.Face = ReadFaceName();
                break;
            case "em":
                RequireOnce((run.Seen & 2) == 0, first);
                run.Seen |= 2;
                run.EmSize = ReadNumber();
                break;
            case "origin":
                RequireOnce((run.Seen & 4) == 0, first);
                run.Seen |= 4;
                run.Origin = ReadPoint();
                break;
            case "orientation":
                RequireOnce((run.Seen & 8) == 0, first);
                run.Seen |= 8;
                run.Orientation = ReadEnum(s_glyphOrientations, PsdlNames.Of, "glyph orientation");
                break;
            case "bidi":
                RequireOnce((run.Seen & 16) == 0, first);
                run.Seen |= 16;
                run.BidiLevel = ReadInt32(0, GlyphRun.MaxBidiLevel, "bidi level");
                break;
            case "lang":
                RequireOnce((run.Seen & 32) == 0, first);
                run.Seen |= 32;
                run.Language = ReadString();
                break;
            case "bold":
                {
                    RequireOnce((run.Seen & 64) == 0, first);
                    run.Seen |= 64;
                    PsdlToken amountToken = Peek();
                    float width = ReadNumber();
                    if (!float.IsFinite(width) || width < 0f)
                    {
                        throw Fail(amountToken, "the synthetic bold width is a finite number of em units that is not negative");
                    }

                    run.BoldWidth = width;
                    break;
                }

            case "oblique":
                {
                    RequireOnce((run.Seen & 256) == 0, first);
                    run.Seen |= 256;
                    PsdlToken angleToken = Peek();
                    float angle = ReadNumber();
                    if (!(Math.Abs((double)angle) < Math.PI / 2d))
                    {
                        throw Fail(angleToken, "the synthetic oblique angle is in radians and lies strictly between -pi/2 and pi/2");
                    }

                    run.ObliqueAngle = angle;
                    break;
                }

            case "text":
                RequireOnce((run.Seen & 128) == 0, first);
                run.Seen |= 128;
                run.SourceText = ReadString();
                break;
            case "glyph":
                ReadGlyphLine(run);
                break;
            default:
                throw Fail(first, "unknown GlyphRun clause " + Describe(first));
        }

        ExpectEndOfLine();
    }

    private void ReadGlyphLine(RunState run)
    {
        PsdlToken idToken = Next();
        long id = IntegerOf(idToken);
        if (id < 0 || id > uint.MaxValue)
        {
            throw Fail(idToken, string.Create(CultureInfo.InvariantCulture, $"the glyph ID {id} is outside the range 0 to {uint.MaxValue}"));
        }

        float advance = ReadNumber();
        PointF offset = ReadPoint();
        int clusterStart = ReadInt32(0, int.MaxValue, "cluster start");
        int clusterLength = ReadInt32(0, int.MaxValue, "cluster length");
        VerticalGlyphForm form = VerticalGlyphForm.Upright;
        if (!Peek().EndsStatement)
        {
            PsdlToken formToken = Next();
            if (IsWord(formToken, "Rotated90"))
            {
                form = VerticalGlyphForm.Rotated90;
            }
            else if (!IsWord(formToken, "Upright"))
            {
                throw Fail(formToken, "expected 'Upright' or 'Rotated90' or the end of the line, found " + Describe(formToken));
            }
        }

        run.GlyphIds.Add((uint)id);
        run.Advances.Add(advance);
        run.Offsets.Add(offset);
        run.Clusters.Add(new GlyphCluster(clusterStart, clusterLength));
        run.Forms.Add(form);
    }

    private void FinishRun(RunState run, PsdlToken closing)
    {
        RequireRunClause(run, 1, closing, "face");
        RequireRunClause(run, 2, closing, "em");
        RequireRunClause(run, 4, closing, "origin");
        RequireRunClause(run, 128, closing, "text");
        _anchor = run.Anchor;
        var glyphRun = GlyphRun.Create(
            run.Face!,
            run.EmSize,
            CollectionsMarshal.AsSpan(run.GlyphIds),
            GlyphPositions.Create(CollectionsMarshal.AsSpan(run.Advances), CollectionsMarshal.AsSpan(run.Offsets)),
            run.Origin,
            run.Orientation,
            run.BidiLevel,
            run.Language,
            run.SourceText!,
            CollectionsMarshal.AsSpan(run.Clusters),
            CollectionsMarshal.AsSpan(run.Forms),
            new SyntheticStyle(run.BoldWidth, run.ObliqueAngle));
        GlyphRunId id = Builder.AddGlyphRun(glyphRun);
        _runs.Add(run.Name, id);
        _run = null;
    }

    private static void RequireRunClause(RunState run, int bit, PsdlToken closing, string keyword)
    {
        if ((run.Seen & bit) == 0)
        {
            throw Fail(closing, "the GlyphRun block needs the clause '" + keyword + "'");
        }
    }
}
