// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Debug;

// The comparison of resources (spec 03 section 9, FR-DLS-094): the matching of the IDs of the two lists by first use and the comparison of
// the contents of each resource the first time it is matched.
internal sealed partial class DisplayListComparison
{
    // ------------------------------------------------------------------ references to resources

    private bool PathRef(PathId a, PathId b, string leaf)
    {
        Path left = _left.Resources[a];
        Path right = _right.Resources[b];
        Push(leaf);
        if (!Match(_paths, a.Index, b.Index, out bool isNew) || (isNew && !PathContent(left, right)))
        {
            return false;
        }

        _paths.Complete(a.Index, b.Index);
        Pop();
        return true;
    }

    private bool OptionalPathRef(PathId? a, PathId? b, string leaf)
    {
        if (a is { } x && b is { } y)
        {
            return PathRef(x, y, leaf);
        }

        return (a is null && b is null) || Fail(leaf, a is null ? "none" : "a path", b is null ? "none" : "a path");
    }

    private bool PaintRef(PaintId a, PaintId b, string leaf)
    {
        Paint left = _left.Resources[a];
        Paint right = _right.Resources[b];
        Push(leaf);
        if (!Match(_paints, a.Index, b.Index, out bool isNew) || (isNew && !PaintContent(left, right)))
        {
            return false;
        }

        _paints.Complete(a.Index, b.Index);
        Pop();
        return true;
    }

    private bool OptionalPaintRef(PaintId? a, PaintId? b, string leaf)
    {
        if (a is { } x && b is { } y)
        {
            return PaintRef(x, y, leaf);
        }

        return (a is null && b is null) || Fail(leaf, a is null ? "none" : "a paint", b is null ? "none" : "a paint");
    }

    private bool StrokeRef(StrokeId a, StrokeId b, string leaf)
    {
        StrokeStyle left = _left.Resources[a];
        StrokeStyle right = _right.Resources[b];
        Push(leaf);
        if (!Match(_strokes, a.Index, b.Index, out bool isNew) || (isNew && !StrokeContent(left, right)))
        {
            return false;
        }

        _strokes.Complete(a.Index, b.Index);
        Pop();
        return true;
    }

    private bool OptionalStrokeRef(StrokeId? a, StrokeId? b, string leaf)
    {
        if (a is { } x && b is { } y)
        {
            return StrokeRef(x, y, leaf);
        }

        return (a is null && b is null) || Fail(leaf, a is null ? "none" : "a stroke", b is null ? "none" : "a stroke");
    }

    private bool ImageRef(ImageId a, ImageId b, string leaf)
    {
        object left = _left.Resources[a];
        object right = _right.Resources[b];
        Push(leaf);
        if (!Match(_images, a.Index, b.Index, out bool isNew) || (isNew && !ImageContent(left, right)))
        {
            return false;
        }

        _images.Complete(a.Index, b.Index);
        Pop();
        return true;
    }

    private bool OptionalImageRef(ImageId? a, ImageId? b, string leaf)
    {
        if (a is { } x && b is { } y)
        {
            return ImageRef(x, y, leaf);
        }

        return (a is null && b is null) || Fail(leaf, a is null ? "none" : "an image", b is null ? "none" : "an image");
    }

    private bool RunRef(GlyphRunId a, GlyphRunId b, string leaf)
    {
        object left = _left.Resources[a];
        object right = _right.Resources[b];
        Push(leaf);
        if (!Match(_glyphRuns, a.Index, b.Index, out bool isNew) || (isNew && !RunContent(left, right)))
        {
            return false;
        }

        _glyphRuns.Complete(a.Index, b.Index);
        Pop();
        return true;
    }

    // A sub-list is compared with its commands; a difference in them is reported with the scope path inside the sub-list, which the
    // segment of this reference receives (see FailAt).
    private bool SubListRef(SubListId a, SubListId b, string leaf)
    {
        SubList left = _left.Resources[a];
        SubList right = _right.Resources[b];
        Push(leaf);
        if (!Match(_subLists, a.Index, b.Index, out bool isNew))
        {
            return false;
        }

        if (isNew && !CompareStream(left.Commands, left.Payloads, right.Commands, right.Payloads, _fields.Count - 1))
        {
            return false;
        }

        _subLists.Complete(a.Index, b.Index);
        Pop();
        return true;
    }

    private bool OptionalSubListRef(SubListId? a, SubListId? b, string leaf)
    {
        if (a is { } x && b is { } y)
        {
            return SubListRef(x, y, leaf);
        }

        return (a is null && b is null) || Fail(leaf, a is null ? "none" : "a sub-list", b is null ? "none" : "a sub-list");
    }

    // Links and structure tags are still placeholder types of the display list (spec 03 section 4.8), so their contents are compared with
    // Equals and shown with ToString until the types define the fields.
    private bool LinkRef(LinkId a, LinkId b, string leaf)
    {
        object left = _left.Resources[a];
        object right = _right.Resources[b];
        Push(leaf);
        if (!Match(_links, a.Index, b.Index, out bool isNew) || (isNew && !OpaqueContent(left, right)))
        {
            return false;
        }

        _links.Complete(a.Index, b.Index);
        Pop();
        return true;
    }

    private bool TagRef(TagId a, TagId b, string leaf)
    {
        object left = _left.Resources[a];
        object right = _right.Resources[b];
        Push(leaf);
        if (!Match(_tags, a.Index, b.Index, out bool isNew) || (isNew && !OpaqueContent(left, right)))
        {
            return false;
        }

        _tags.Complete(a.Index, b.Index);
        Pop();
        return true;
    }

    // Pairs the IDs of the two lists; false (with the difference recorded) when one of them is already paired with another.
    private bool Match(ResourceMap map, int left, int right, out bool isNew)
    {
        switch (map.TryPair(left, right))
        {
            case PairResult.New:
                isNew = true;
                return true;
            case PairResult.Existing:
                isNew = false;
                return true;
            default:
                isNew = false;
                return Fail(string.Empty, map.LeftName(left), map.RightName(right));
        }
    }

    private bool OpaqueContent(object a, object b)
    {
        return a.Equals(b) || Fail(string.Empty, a.ToString() ?? string.Empty, b.ToString() ?? string.Empty);
    }

    // ------------------------------------------------------------------ paths and strokes

    private bool PathContent(Path a, Path b)
    {
        ReadOnlySpan<PathVerb> verbsA = a.Verbs;
        ReadOnlySpan<PathVerb> verbsB = b.Verbs;
        if (!Count(verbsA.Length, verbsB.Length, "verbs"))
        {
            return false;
        }

        for (int i = 0; i < verbsA.Length; i++)
        {
            if (verbsA[i] != verbsB[i])
            {
                Push("verbs", i);
                return Fail(string.Empty, verbsA[i].ToString(), verbsB[i].ToString());
            }
        }

        ReadOnlySpan<System.Numerics.Vector2> pointsA = a.Points;
        ReadOnlySpan<System.Numerics.Vector2> pointsB = b.Points;
        if (!Count(pointsA.Length, pointsB.Length, "points"))
        {
            return false;
        }

        for (int i = 0; i < pointsA.Length; i++)
        {
            Push("points", i);
            if (!Vec(pointsA[i], pointsB[i], string.Empty))
            {
                return false;
            }

            Pop();
        }

        return true;
    }

    private bool StrokeContent(StrokeStyle a, StrokeStyle b)
    {
        if (!(Num(a.Width, b.Width, "width")
            && Name(a.Cap, b.Cap, "cap")
            && Name(a.Join, b.Join, "join")
            && Num(a.MiterLimit, b.MiterLimit, "miterLimit")
            && Count(a.DashArray.Length, b.DashArray.Length, "dashArray")))
        {
            return false;
        }

        for (int i = 0; i < a.DashArray.Length; i++)
        {
            Push("dashArray", i);
            if (!Num(a.DashArray[i], b.DashArray[i], string.Empty))
            {
                return false;
            }

            Pop();
        }

        return Num(a.DashOffset, b.DashOffset, "dashOffset") && Flag(a.CapsOnDashes, b.CapsOnDashes, "capsOnDashes");
    }

    // ------------------------------------------------------------------ paints

    private bool PaintContent(Paint a, Paint b)
    {
        if (a.Kind != b.Kind)
        {
            return Fail("kind", a.Kind.ToString(), b.Kind.ToString());
        }

        Enter();
        bool same = PaintFields(a, b);
        if (same)
        {
            Leave();
        }

        return same;
    }

    private bool PaintFields(Paint a, Paint b)
    {
        switch (a)
        {
            case SolidPaint x when b is SolidPaint y:
                return Color(x.Color, y.Color, "color");

            case LinearGradientPaint x when b is LinearGradientPaint y:
                return Pt(x.Start, y.Start, "start")
                    && Pt(x.End, y.End, "end")
                    && Stops(x.Stops, y.Stops)
                    && Name(x.Extend, y.Extend, "extend")
                    && GradientTail(x.Space, y.Space, x.AlphaInterpolation, y.AlphaInterpolation, x.Transform, y.Transform);

            case RadialGradientPaint x when b is RadialGradientPaint y:
                return Pt(x.FocalCenter, y.FocalCenter, "focalCenter")
                    && Num(x.FocalRadius, y.FocalRadius, "focalRadius")
                    && Pt(x.Center, y.Center, "center")
                    && Num(x.Radius, y.Radius, "radius")
                    && Stops(x.Stops, y.Stops)
                    && Name(x.Extend, y.Extend, "extend")
                    && GradientTail(x.Space, y.Space, x.AlphaInterpolation, y.AlphaInterpolation, x.Transform, y.Transform);

            case SweepGradientPaint x when b is SweepGradientPaint y:
                return Pt(x.Center, y.Center, "center")
                    && Num(x.StartAngle, y.StartAngle, "startAngle")
                    && Num(x.EndAngle, y.EndAngle, "endAngle")
                    && Stops(x.Stops, y.Stops)
                    && Name(x.Extend, y.Extend, "extend")
                    && GradientTail(x.Space, y.Space, x.AlphaInterpolation, y.AlphaInterpolation, x.Transform, y.Transform);

            case RectGradientPaint x when b is RectGradientPaint y:
                return Rect(x.Focus, y.Focus, "focus")
                    && Rect(x.Bounds, y.Bounds, "bounds")
                    && Stops(x.Stops, y.Stops)
                    && GradientTail(x.Space, y.Space, x.AlphaInterpolation, y.AlphaInterpolation, x.Transform, y.Transform);

            case ShapeGradientPaint x when b is ShapeGradientPaint y:
                return PathRef(x.Boundary, y.Boundary, "boundary")
                    && Rect(x.Focus, y.Focus, "focus")
                    && Stops(x.Stops, y.Stops)
                    && GradientTail(x.Space, y.Space, x.AlphaInterpolation, y.AlphaInterpolation, x.Transform, y.Transform);

            case PatternPaint x when b is PatternPaint y:
                return PatternTile(x, y)
                    && Rect(x.TileRect, y.TileRect, "tileRect")
                    && Matrix(x.Transform, y.Transform, "transform");

            case ImagePaint x when b is ImagePaint y:
                return ImageRef(x.Image, y.Image, "image")
                    && Name(x.TileMode, y.TileMode, "tileMode")
                    && Name(x.Alignment, y.Alignment, "alignment")
                    && Num(x.ScaleX, y.ScaleX, "scaleX")
                    && Num(x.ScaleY, y.ScaleY, "scaleY")
                    && Matrix(x.Transform, y.Transform, "transform");

            default:
                return a.Equals(b) || Fail(string.Empty, a.ToString() ?? string.Empty, b.ToString() ?? string.Empty);
        }
    }

    private bool PatternTile(PatternPaint a, PatternPaint b)
    {
        if (a.TileSubList is { } listA && b.TileSubList is { } listB)
        {
            return SubListRef(listA, listB, "tileSubList");
        }

        if (a.TileImage is { } imageA && b.TileImage is { } imageB)
        {
            return ImageRef(imageA, imageB, "tileImage");
        }

        return Fail("tile", a.TileSubList is not null ? "a sub-list" : "an image", b.TileSubList is not null ? "a sub-list" : "an image");
    }

    private bool Stops(GradientStops a, GradientStops b)
    {
        ReadOnlySpan<GradientStop> stopsA = a.AsSpan();
        ReadOnlySpan<GradientStop> stopsB = b.AsSpan();
        if (!Count(stopsA.Length, stopsB.Length, "stops"))
        {
            return false;
        }

        for (int i = 0; i < stopsA.Length; i++)
        {
            Push("stops", i);
            if (!(Num(stopsA[i].Offset, stopsB[i].Offset, "offset") && Color(stopsA[i].Color, stopsB[i].Color, "color")))
            {
                return false;
            }

            Pop();
        }

        return true;
    }

    private bool GradientTail(GradientSpace spaceA, GradientSpace spaceB, AlphaInterpolation alphaA, AlphaInterpolation alphaB, System.Numerics.Matrix3x2 transformA, System.Numerics.Matrix3x2 transformB)
    {
        return Name(spaceA, spaceB, "space")
            && Name(alphaA, alphaB, "alphaInterpolation")
            && Matrix(transformA, transformB, "transform");
    }

    // ------------------------------------------------------------------ images

    private bool ImageContent(object a, object b)
    {
        if (a is not ImageResource x || b is not ImageResource y)
        {
            return OpaqueContent(a, b);
        }

        Enter();
        if (!(Blob(x.Source, y.Source, "source")
            && Name(x.Format, y.Format, "format")
            && PixelSize(x.PixelSize, y.PixelSize, "pixelSize")
            && Num(x.DpiX, y.DpiX, "dpiX")
            && Num(x.DpiY, y.DpiY, "dpiY")
            && Name(x.ColorSpace, y.ColorSpace, "colorSpace")
            && OptionalBlob(x.IccProfile, y.IccProfile, "iccProfile")
            && Rect(x.Crop, y.Crop, "crop")
            && ImageEffects(x.Effects, y.Effects, "effects")
            && OptionalSubListRef(x.VectorContent, y.VectorContent, "vectorContent")
            && OptionalSize(x.VectorSize, y.VectorSize, "vectorSize")))
        {
            return false;
        }

        Leave();
        return true;
    }

    private bool ImageEffects(ImageEffectChain a, ImageEffectChain b, string name)
    {
        ReadOnlySpan<ImageEffect> effectsA = a.AsSpan();
        ReadOnlySpan<ImageEffect> effectsB = b.AsSpan();
        if (!Count(effectsA.Length, effectsB.Length, name))
        {
            return false;
        }

        for (int i = 0; i < effectsA.Length; i++)
        {
            Push(name, i);
            if (!ImageEffectFields(effectsA[i], effectsB[i]))
            {
                return false;
            }

            Pop();
        }

        return true;
    }

    private bool ImageEffectFields(ImageEffect a, ImageEffect b)
    {
        if (a.GetType() != b.GetType())
        {
            return Fail("kind", a.GetType().Name, b.GetType().Name);
        }

        switch (a)
        {
            case AlphaBiLevelEffect x:
                return Num(x.Threshold, ((AlphaBiLevelEffect)b).Threshold, "threshold");
            case AlphaInverseEffect x:
                return OptionalColor(x.Color, ((AlphaInverseEffect)b).Color, "color");
            case AlphaModulateEffect x:
                return ImageEffects(x.Content, ((AlphaModulateEffect)b).Content, "content");
            case AlphaModulateFixedEffect x:
                return Num(x.Amount, ((AlphaModulateFixedEffect)b).Amount, "amount");
            case AlphaReplaceEffect x:
                return Num(x.Alpha, ((AlphaReplaceEffect)b).Alpha, "alpha");
            case BiLevelEffect x:
                return Num(x.Threshold, ((BiLevelEffect)b).Threshold, "threshold");
            case BlurImageEffect x:
                {
                    var y = (BlurImageEffect)b;
                    return Num(x.Radius, y.Radius, "radius") && Flag(x.Grow, y.Grow, "grow");
                }

            case ColorChangeEffect x:
                {
                    var y = (ColorChangeEffect)b;
                    return Color(x.From, y.From, "from") && Color(x.To, y.To, "to") && Flag(x.UseAlpha, y.UseAlpha, "useAlpha");
                }

            case ColorReplaceEffect x:
                return Color(x.Color, ((ColorReplaceEffect)b).Color, "color");
            case DuotoneEffect x:
                {
                    var y = (DuotoneEffect)b;
                    return Color(x.Color1, y.Color1, "color1") && Color(x.Color2, y.Color2, "color2");
                }

            case FillOverlayImageEffect x:
                {
                    var y = (FillOverlayImageEffect)b;
                    return PaintRef(x.Paint, y.Paint, "paint") && Name(x.Blend, y.Blend, "blend");
                }

            case HslEffect x:
                {
                    var y = (HslEffect)b;
                    return Int(x.Hue.Units, y.Hue.Units, "hue")
                        && Num(x.Saturation, y.Saturation, "saturation")
                        && Num(x.Luminance, y.Luminance, "luminance");
                }

            case LuminanceEffect x:
                {
                    var y = (LuminanceEffect)b;
                    return Num(x.Brightness, y.Brightness, "brightness") && Num(x.Contrast, y.Contrast, "contrast");
                }

            case TintEffect x:
                {
                    var y = (TintEffect)b;
                    return Int(x.Hue.Units, y.Hue.Units, "hue") && Num(x.Amount, y.Amount, "amount");
                }

            default:
                // The effects without parameters (AlphaCeiling, AlphaFloor, Grayscale) are equal when their types are.
                return a.Equals(b) || Fail(string.Empty, a.ToString(), b.ToString());
        }
    }

    // ------------------------------------------------------------------ layer effects

    // An absent stack and an empty one are the same (the text writes neither).
    private bool LayerEffects(EffectStack? a, EffectStack? b)
    {
        ReadOnlySpan<Effect> effectsA = a is null ? default : a.AsSpan();
        ReadOnlySpan<Effect> effectsB = b is null ? default : b.AsSpan();
        if (!Count(effectsA.Length, effectsB.Length, "effects"))
        {
            return false;
        }

        for (int i = 0; i < effectsA.Length; i++)
        {
            Push("effects", i);
            if (!LayerEffectFields(effectsA[i], effectsB[i]))
            {
                return false;
            }

            Pop();
        }

        return true;
    }

    private bool LayerEffectFields(Effect a, Effect b)
    {
        if (a.GetType() != b.GetType())
        {
            return Fail("kind", a.Kind.ToString(), b.Kind.ToString());
        }

        switch (a)
        {
            case OuterShadowEffect x:
                {
                    var y = (OuterShadowEffect)b;
                    return Color(x.Color, y.Color, "color")
                        && Num(x.BlurRadius, y.BlurRadius, "blurRadius")
                        && Num(x.Distance, y.Distance, "distance")
                        && Num(x.Direction, y.Direction, "direction")
                        && Num(x.ScaleX, y.ScaleX, "scaleX")
                        && Num(x.ScaleY, y.ScaleY, "scaleY")
                        && Num(x.SkewX, y.SkewX, "skewX")
                        && Num(x.SkewY, y.SkewY, "skewY")
                        && Name(x.Alignment, y.Alignment, "alignment")
                        && Flag(x.RotateWithShape, y.RotateWithShape, "rotateWithShape");
                }

            case InnerShadowEffect x:
                {
                    var y = (InnerShadowEffect)b;
                    return Color(x.Color, y.Color, "color")
                        && Num(x.BlurRadius, y.BlurRadius, "blurRadius")
                        && Num(x.Distance, y.Distance, "distance")
                        && Num(x.Direction, y.Direction, "direction");
                }

            case GlowEffect x:
                {
                    var y = (GlowEffect)b;
                    return Color(x.Color, y.Color, "color") && Num(x.Radius, y.Radius, "radius");
                }

            case SoftEdgeEffect x:
                return Num(x.Radius, ((SoftEdgeEffect)b).Radius, "radius");

            case ReflectionEffect x:
                {
                    var y = (ReflectionEffect)b;
                    return Num(x.BlurRadius, y.BlurRadius, "blurRadius")
                        && Num(x.StartOpacity, y.StartOpacity, "startOpacity")
                        && Num(x.EndOpacity, y.EndOpacity, "endOpacity")
                        && Num(x.StartPosition, y.StartPosition, "startPosition")
                        && Num(x.EndPosition, y.EndPosition, "endPosition")
                        && Num(x.Distance, y.Distance, "distance")
                        && Num(x.Direction, y.Direction, "direction")
                        && Num(x.FadeDirection, y.FadeDirection, "fadeDirection")
                        && Num(x.ScaleX, y.ScaleX, "scaleX")
                        && Num(x.ScaleY, y.ScaleY, "scaleY")
                        && Num(x.SkewX, y.SkewX, "skewX")
                        && Num(x.SkewY, y.SkewY, "skewY")
                        && Name(x.Alignment, y.Alignment, "alignment")
                        && Flag(x.RotateWithShape, y.RotateWithShape, "rotateWithShape");
                }

            case BlurEffect x:
                {
                    var y = (BlurEffect)b;
                    return Num(x.Radius, y.Radius, "radius") && Flag(x.GrowBounds, y.GrowBounds, "growBounds");
                }

            case FillOverlayEffect x:
                {
                    var y = (FillOverlayEffect)b;
                    return PaintRef(x.Paint, y.Paint, "paint") && Name(x.Blend, y.Blend, "blend");
                }

            default:
                return a.Equals(b) || Fail(string.Empty, a.ToString(), b.ToString());
        }
    }

    // ------------------------------------------------------------------ glyph runs

    private bool RunContent(object a, object b)
    {
        if (a is not GlyphRun x || b is not GlyphRun y)
        {
            return OpaqueContent(a, b);
        }

        if (!(FaceIdentity(x.Face.Identity, y.Face.Identity)
            && Num(x.EmSize, y.EmSize, "emSize")
            && Pt(x.Origin, y.Origin, "origin")
            && Name(x.Orientation, y.Orientation, "orientation")
            && Int(x.BidiLevel, y.BidiLevel, "bidiLevel")
            && Str(x.Language, y.Language, "language")
            && Num(x.SyntheticStyle.BoldWidth, y.SyntheticStyle.BoldWidth, "boldWidth")
            && Num(x.SyntheticStyle.ObliqueAngle, y.SyntheticStyle.ObliqueAngle, "obliqueAngle")
            && Str(x.SourceText, y.SourceText, "sourceText")
            && Count(x.GlyphCount, y.GlyphCount, "glyphs")))
        {
            return false;
        }

        ReadOnlySpan<uint> ids = x.GlyphIds;
        ReadOnlySpan<uint> otherIds = y.GlyphIds;
        ReadOnlySpan<float> advances = x.Positions.Advances;
        ReadOnlySpan<float> otherAdvances = y.Positions.Advances;
        ReadOnlySpan<PointF> offsets = x.Positions.Offsets;
        ReadOnlySpan<PointF> otherOffsets = y.Positions.Offsets;
        ReadOnlySpan<GlyphCluster> clusters = x.Clusters;
        ReadOnlySpan<GlyphCluster> otherClusters = y.Clusters;
        ReadOnlySpan<VerticalGlyphForm> forms = x.GlyphForms;
        ReadOnlySpan<VerticalGlyphForm> otherForms = y.GlyphForms;
        for (int i = 0; i < ids.Length; i++)
        {
            Push("glyphs", i);
            if (!(Int(ids[i], otherIds[i], "id")
                && Num(advances[i], otherAdvances[i], "advance")
                && Pt(offsets[i], otherOffsets[i], "offset")
                && Int(clusters[i].Start, otherClusters[i].Start, "clusterStart")
                && Int(clusters[i].Length, otherClusters[i].Length, "clusterLength")
                && Name(forms[i], otherForms[i], "form")))
            {
                return false;
            }

            Pop();
        }

        return true;
    }

    // Faces are told apart by identity alone and are not paired: the text names a face by its identity.
    private bool FaceIdentity(FontFaceIdentity a, FontFaceIdentity b)
    {
        if (ReferenceEquals(a, b))
        {
            return true;
        }

        Push("face");
        if (!(Str(a.Family, b.Family, "family")
            && Int(a.Weight, b.Weight, "weight")
            && Name(a.Stretch, b.Stretch, "stretch")
            && Name(a.Style, b.Style, "style")
            && Int(a.FaceIndex, b.FaceIndex, "faceIndex")
            && Bytes(a.ContentHash, b.ContentHash, "contentHash")))
        {
            return false;
        }

        Pop();
        return true;
    }

    // ------------------------------------------------------------------ the pairing of resource IDs

    private enum PairResult
    {
        New,
        Existing,
        Conflict,
    }

    // The pairing of the IDs of one kind of resource in the two lists: the ID of the first list that a command uses together with the ID
    // of the second list that the command at the same place uses. Names count the pairs in the order they were completed, which is the order
    // of the definitions of the text.
    private sealed class ResourceMap
    {
        private const int Unpaired = -1;

        private readonly string _noun;
        private readonly int[] _leftToRight;
        private readonly int[] _rightToLeft;
        private readonly int[] _leftNumber;
        private readonly int[] _rightNumber;
        private int _completed;

        internal ResourceMap(string noun, int leftCount, int rightCount)
        {
            _noun = noun;
            _leftToRight = new int[leftCount];
            _rightToLeft = new int[rightCount];
            _leftNumber = new int[leftCount];
            _rightNumber = new int[rightCount];
            Array.Fill(_leftToRight, Unpaired);
            Array.Fill(_rightToLeft, Unpaired);
        }

        internal PairResult TryPair(int left, int right)
        {
            int pairedRight = _leftToRight[left];
            int pairedLeft = _rightToLeft[right];
            if (pairedRight == right && pairedLeft == left)
            {
                return PairResult.Existing;
            }

            if (pairedRight != Unpaired || pairedLeft != Unpaired)
            {
                return PairResult.Conflict;
            }

            _leftToRight[left] = right;
            _rightToLeft[right] = left;
            return PairResult.New;
        }

        // Numbers a pair whose content was compared; a pair that is met again keeps its number.
        internal void Complete(int left, int right)
        {
            if (_leftNumber[left] == 0)
            {
                _leftNumber[left] = ++_completed;
                _rightNumber[right] = _leftNumber[left];
            }
        }

        internal string LeftName(int left)
        {
            return NameOf(_leftToRight[left] != Unpaired, _leftNumber[left]);
        }

        internal string RightName(int right)
        {
            return NameOf(_rightToLeft[right] != Unpaired, _rightNumber[right]);
        }

        private string NameOf(bool paired, int number)
        {
            if (!paired)
            {
                return "a new " + _noun;
            }

            return number == 0 ? "the " + _noun + " being compared" : _noun + number.ToString(CultureInfo.InvariantCulture);
        }
    }
}
