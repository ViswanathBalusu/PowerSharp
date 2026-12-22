// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Debug;

// The commands (docs/formats/psdl-text.md section 5.9), layers, soft masks and layer effects (section 5.8) and the glyph-run clause "bold".
internal sealed partial class PsdlTextInterpreter
{
    private readonly List<Effect> _layerEffects = [];

    private void ReadCommand(PsdlToken keyword)
    {
        _anchor = keyword;
        string name = Text(keyword);
        switch (name)
        {
            case "PushTransform":
                {
                    Matrix3x2 transform = ReadMatrix();
                    ExpectEndOfLine();
                    Builder.PushTransform(transform);
                    Open(keyword);
                    break;
                }

            case "PopTransform":
                ExpectEndOfLine();
                Builder.PopTransform();
                Close();
                break;
            case "PushClip":
                {
                    PathId path = ReadPathName();
                    FillRule rule = ReadEnum(s_fillRules, PsdlNames.Of, "fill rule");
                    PsdlToken mode = Next();
                    bool antialias;
                    if (IsWord(mode, "antialias"))
                    {
                        antialias = true;
                    }
                    else if (IsWord(mode, "aliased"))
                    {
                        antialias = false;
                    }
                    else
                    {
                        throw Fail(mode, "expected 'antialias' or 'aliased', found " + Describe(mode));
                    }

                    ExpectEndOfLine();
                    Builder.PushClip(path, rule, antialias);
                    Open(keyword);
                    break;
                }

            case "PushClipGlyphs":
                {
                    GlyphRunId run = ReadRunName();
                    ExpectEndOfLine();
                    Builder.PushClipGlyphs(run);
                    Open(keyword);
                    break;
                }

            case "PopClip":
                ExpectEndOfLine();
                Builder.PopClip();
                Close();
                break;
            case "PushLayer":
                {
                    LayerParams layer = ReadLayerParams(keyword);
                    ExpectEndOfLine();
                    _anchor = keyword;
                    Builder.PushLayer(layer);
                    Open(keyword);
                    break;
                }

            case "PopLayer":
                ExpectEndOfLine();
                Builder.PopLayer();
                Close();
                break;
            case "FillPath":
                {
                    PathId path = ReadPathName();
                    PaintId paint = ReadPaintName();
                    FillRule rule = ReadEnum(s_fillRules, PsdlNames.Of, "fill rule");
                    ExpectEndOfLine();
                    Builder.FillPath(path, paint, rule);
                    break;
                }

            case "StrokePath":
                {
                    PathId path = ReadPathName();
                    StrokeId stroke = ReadStrokeName();
                    PaintId paint = ReadPaintName();
                    ExpectEndOfLine();
                    Builder.StrokePath(path, stroke, paint);
                    break;
                }

            case "DrawImage":
                ReadDrawImage();
                break;
            case "DrawGlyphRun":
                ReadDrawGlyphRun();
                break;
            case "DrawList":
                {
                    SubListId subList = ReadSubListName();
                    Matrix3x2 transform = ReadMatrix();
                    ExpectEndOfLine();
                    Builder.DrawList(subList, transform);
                    break;
                }

            case "BeginTag":
                {
                    TagId tag = ReadTagName();
                    ExpectEndOfLine();
                    Builder.BeginTag(tag);
                    Open(keyword);
                    break;
                }

            case "EndTag":
                ExpectEndOfLine();
                Builder.EndTag();
                Close();
                break;
            case "Link":
                {
                    PathId region = ReadPathName();
                    LinkId link = ReadNamed(_links, NameKind.Link, "a link name", "link1");
                    ExpectEndOfLine();
                    Builder.Link(region, link);
                    break;
                }

            case "BeginArtifact":
                {
                    Commands.ArtifactKind kind = ReadEnum(s_artifactKinds, PsdlNames.Of, "artifact kind");
                    ExpectEndOfLine();
                    Builder.BeginArtifact(kind);
                    Open(keyword);
                    break;
                }

            case "EndArtifact":
                ExpectEndOfLine();
                Builder.EndArtifact();
                Close();
                break;
            case "BeginElement":
                {
                    string elementRef = ReadString();
                    ExpectEndOfLine();
                    Builder.BeginElement(elementRef);
                    Open(keyword);
                    break;
                }

            case "EndElement":
                ExpectEndOfLine();
                Builder.EndElement();
                Close();
                break;
            default:
                throw Fail(keyword, "unknown keyword '" + name + "'");
        }
    }

    private void Open(PsdlToken keyword)
    {
        _frames[^1].Openers.Add(keyword);
    }

    private void Close()
    {
        List<PsdlToken> openers = _frames[^1].Openers;
        openers.RemoveAt(openers.Count - 1);
    }

    private void ReadDrawImage()
    {
        PsdlToken keyword = _anchor;
        ImageId image = ReadImageName();
        Matrix3x2 transform = ReadMatrix();
        RectangleF source = new(0f, 0f, 1f, 1f);
        ImageInterpolation interpolation = ImageInterpolation.Bilinear;
        float opacity = 1f;
        int seen = 0;
        while (NextClause(out PsdlToken clause))
        {
            switch (_lex.Span(clause))
            {
                case "src":
                    RequireOnce((seen & 1) == 0, clause);
                    seen |= 1;
                    source = ReadRect();
                    break;
                case "interpolation":
                    RequireOnce((seen & 2) == 0, clause);
                    seen |= 2;
                    interpolation = ReadEnum(s_imageInterpolations, PsdlNames.Of, "image interpolation");
                    break;
                case "opacity":
                    RequireOnce((seen & 4) == 0, clause);
                    seen |= 4;
                    opacity = ReadNumber();
                    break;
                default:
                    throw UnknownClause(clause, keyword);
            }
        }

        ExpectEndOfLine();
        _anchor = keyword;
        Builder.DrawImage(image, transform, source, interpolation, opacity);
    }

    private void ReadDrawGlyphRun()
    {
        PsdlToken keyword = _anchor;
        GlyphRunId run = ReadRunName();
        PaintId? fill = null;
        StrokeId? stroke = null;
        PaintId? strokePaint = null;
        while (NextClause(out PsdlToken clause))
        {
            if (IsWord(clause, "fill"))
            {
                RequireOnce(fill is null, clause);
                fill = ReadPaintName();
            }
            else if (IsWord(clause, "stroke"))
            {
                RequireOnce(stroke is null, clause);
                stroke = ReadStrokeName();
                strokePaint = ReadPaintName();
            }
            else
            {
                throw UnknownClause(clause, keyword);
            }
        }

        ExpectEndOfLine();
        _anchor = keyword;
        Builder.DrawGlyphRun(run, fill, stroke, strokePaint);
    }

    // ------------------------------------------------------------------ layers (section 5.8)

    private LayerParams ReadLayerParams(PsdlToken keyword)
    {
        PsdlToken opacityKeyword = Next();
        if (!IsWord(opacityKeyword, "opacity"))
        {
            throw Fail(opacityKeyword, "PushLayer starts with 'opacity', found " + Describe(opacityKeyword));
        }

        float opacity = ReadNumber();
        BlendMode blend = BlendMode.Normal;
        CompositeOperator composite = CompositeOperator.SourceOver;
        bool isolated = false;
        PathId? clip = null;
        SoftMask? mask = null;
        RectangleF? bounds = null;
        int seen = 0;
        _layerEffects.Clear();
        while (NextClause(out PsdlToken clause))
        {
            switch (_lex.Span(clause))
            {
                case "blend":
                    RequireOnce((seen & 1) == 0, clause);
                    seen |= 1;
                    blend = ReadEnum(s_blendModes, PsdlNames.Of, "blend mode");
                    break;
                case "composite":
                    RequireOnce((seen & 2) == 0, clause);
                    seen |= 2;
                    composite = ReadEnum(s_compositeOperators, PsdlNames.Of, "composite operator");
                    break;
                case "isolated":
                    RequireOnce((seen & 4) == 0, clause);
                    seen |= 4;
                    isolated = true;
                    break;
                case "clip":
                    RequireOnce((seen & 8) == 0, clause);
                    seen |= 8;
                    clip = ReadPathName();
                    break;
                case "mask":
                    RequireOnce((seen & 16) == 0, clause);
                    seen |= 16;
                    mask = ReadSoftMask();
                    break;
                case "bounds":
                    RequireOnce((seen & 32) == 0, clause);
                    seen |= 32;
                    bounds = ReadRect();
                    break;
                case "effect":
                    _layerEffects.Add(ReadLayerEffect());
                    break;

                default:
                    throw UnknownClause(clause, keyword);
            }
        }

        _anchor = keyword;
        EffectStack? effects = _layerEffects.Count == 0 ? null : EffectStack.Create(CollectionsMarshal.AsSpan(_layerEffects));
        _layerEffects.Clear();
        return new LayerParams(opacity, blend, isolated, clip, mask, effects, bounds, composite);
    }

    private SoftMask ReadSoftMask()
    {
        PsdlToken kind = Next();
        bool alpha;
        if (IsWord(kind, "Alpha"))
        {
            alpha = true;
        }
        else if (IsWord(kind, "Luminosity"))
        {
            alpha = false;
        }
        else
        {
            throw Fail(kind, "expected 'Alpha' or 'Luminosity' after 'mask', found " + Describe(kind));
        }

        SubListId subList = ReadSubListName();
        byte[] table = [];
        ColorF backdrop = new(0f, 0f, 0f, 1f);
        int seen = 0;
        while (NextParam(ref seen, out int which, "table", "backdrop"))
        {
            if (which == 0)
            {
                PsdlToken at = Peek();
                table = ReadBytes();
                if (table.Length != 0 && table.Length != 256)
                {
                    throw Fail(at, "a transfer table has 256 bytes (512 hexadecimal digits) or none");
                }
            }
            else
            {
                if (alpha)
                {
                    throw Fail(kind, "an Alpha mask has no backdrop; use Luminosity");
                }

                backdrop = ReadColor();
            }
        }

        _anchor = kind;
        return alpha ? SoftMask.CreateAlpha(subList, table) : SoftMask.CreateLuminosity(subList, backdrop, table);
    }

    // The effect of a layer. Every parameter is read by its keyword, in any order; a parameter that the constructor has no default for
    // must be there. A fill-overlay effect takes the 'blend' that follows its paint; a second 'blend' on the line is the layer's own.
    private Effect ReadLayerEffect()
    {
        PsdlToken name = Next();
        if (name.Kind != PsdlTokenKind.Word)
        {
            throw Fail(name, "expected the name of a layer effect, found " + Describe(name));
        }

        _anchor = name;
        int seen = 0;
        switch (_lex.Span(name))
        {
            case "OuterShadow":
                {
                    ColorF color = default;
                    float blur = 0f;
                    float distance = 0f;
                    float direction = 0f;
                    float scaleX = 1f;
                    float scaleY = 1f;
                    float skewX = 0f;
                    float skewY = 0f;
                    EffectAlignment align = EffectAlignment.Bottom;
                    bool rotate = true;
                    while (NextParam(ref seen, out int which, "color", "blur", "distance", "direction", "scale", "skew", "align", "rotateWithShape"))
                    {
                        switch (which)
                        {
                            case 0:
                                color = ReadColor();
                                break;
                            case 1:
                                blur = ReadNumber();
                                break;
                            case 2:
                                distance = ReadNumber();
                                break;
                            case 3:
                                direction = ReadNumber();
                                break;
                            case 4:
                                scaleX = ReadNumber();
                                scaleY = ReadNumber();
                                break;
                            case 5:
                                skewX = ReadNumber();
                                skewY = ReadNumber();
                                break;
                            case 6:
                                align = ReadEnum(s_effectAlignments, PsdlNames.Of, "alignment");
                                break;
                            default:
                                rotate = ReadBool();
                                break;
                        }
                    }

                    RequireParam(seen, 0, name, "color");
                    RequireParam(seen, 1, name, "blur");
                    RequireParam(seen, 2, name, "distance");
                    RequireParam(seen, 3, name, "direction");
                    _anchor = name;
                    return new OuterShadowEffect(color, blur, distance, direction, scaleX, scaleY, skewX, skewY, align, rotate);
                }

            case "InnerShadow":
                {
                    ColorF color = default;
                    float blur = 0f;
                    float distance = 0f;
                    float direction = 0f;
                    while (NextParam(ref seen, out int which, "color", "blur", "distance", "direction"))
                    {
                        switch (which)
                        {
                            case 0:
                                color = ReadColor();
                                break;
                            case 1:
                                blur = ReadNumber();
                                break;
                            case 2:
                                distance = ReadNumber();
                                break;
                            default:
                                direction = ReadNumber();
                                break;
                        }
                    }

                    RequireParam(seen, 0, name, "color");
                    RequireParam(seen, 1, name, "blur");
                    RequireParam(seen, 2, name, "distance");
                    RequireParam(seen, 3, name, "direction");
                    _anchor = name;
                    return new InnerShadowEffect(color, blur, distance, direction);
                }

            case "Glow":
                {
                    ColorF color = default;
                    float radius = 0f;
                    while (NextParam(ref seen, out int which, "color", "radius"))
                    {
                        if (which == 0)
                        {
                            color = ReadColor();
                        }
                        else
                        {
                            radius = ReadNumber();
                        }
                    }

                    RequireParam(seen, 0, name, "color");
                    RequireParam(seen, 1, name, "radius");
                    _anchor = name;
                    return new GlowEffect(color, radius);
                }

            case "SoftEdge":
                {
                    float radius = 0f;
                    while (NextParam(ref seen, out _, "radius"))
                    {
                        radius = ReadNumber();
                    }

                    RequireParam(seen, 0, name, "radius");
                    _anchor = name;
                    return new SoftEdgeEffect(radius);
                }

            case "Reflection":
                return ReadReflection(name);
            case "Blur":
                {
                    float radius = 0f;
                    bool grow = false;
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
                    RequireParam(seen, 1, name, "grow");
                    _anchor = name;
                    return new BlurEffect(radius, grow);
                }

            case "FillOverlay":
                {
                    PaintId paint = ReadOverlayPaintName();
                    BlendMode blend = BlendMode.Normal;
                    if (IsWord(Peek(), "blend"))
                    {
                        Next();
                        blend = ReadEnum(s_blendModes, PsdlNames.Of, "blend mode");
                    }

                    _anchor = name;
                    return new FillOverlayEffect(paint, blend);
                }

            default:
                throw Fail(name, "unknown layer effect " + Describe(name));
        }
    }

    private ReflectionEffect ReadReflection(PsdlToken name)
    {
        float blur = 0f;
        float startOpacity = 0f;
        float endOpacity = 0f;
        float startPosition = 0f;
        float endPosition = 0f;
        float distance = 0f;
        float direction = 0f;
        float fadeDirection = 0f;
        float scaleX = 1f;
        float scaleY = 1f;
        float skewX = 0f;
        float skewY = 0f;
        EffectAlignment align = EffectAlignment.Bottom;
        bool rotate = true;
        int seen = 0;
        while (NextParam(
            ref seen,
            out int which,
            "blur",
            "startOpacity",
            "endOpacity",
            "startPosition",
            "endPosition",
            "distance",
            "direction",
            "fadeDirection",
            "scale",
            "skew",
            "align",
            "rotateWithShape"))
        {
            switch (which)
            {
                case 0:
                    blur = ReadNumber();
                    break;
                case 1:
                    startOpacity = ReadNumber();
                    break;
                case 2:
                    endOpacity = ReadNumber();
                    break;
                case 3:
                    startPosition = ReadNumber();
                    break;
                case 4:
                    endPosition = ReadNumber();
                    break;
                case 5:
                    distance = ReadNumber();
                    break;
                case 6:
                    direction = ReadNumber();
                    break;
                case 7:
                    fadeDirection = ReadNumber();
                    break;
                case 8:
                    scaleX = ReadNumber();
                    scaleY = ReadNumber();
                    break;
                case 9:
                    skewX = ReadNumber();
                    skewY = ReadNumber();
                    break;
                case 10:
                    align = ReadEnum(s_effectAlignments, PsdlNames.Of, "alignment");
                    break;
                default:
                    rotate = ReadBool();
                    break;
            }
        }

        string[] required = ["blur", "startOpacity", "endOpacity", "startPosition", "endPosition", "distance", "direction", "fadeDirection"];
        for (int i = 0; i < required.Length; i++)
        {
            RequireParam(seen, i, name, required[i]);
        }

        _anchor = name;
        return new ReflectionEffect(
            blur,
            startOpacity,
            endOpacity,
            startPosition,
            endPosition,
            distance,
            direction,
            fadeDirection,
            scaleX,
            scaleY,
            skewX,
            skewY,
            align,
            rotate);
    }
}
