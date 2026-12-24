// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.Rendering.Scene.Warp;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Text.Layout;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The 3D formatting of the text of a shape, <c>a:scene3d</c> and <c>a:sp3d</c> of <c>a:bodyPr</c> (FR-SCN-146, spec 24 section 6.8): the camera, and the light, bevel, contour and extrusion of the
/// outlines of the glyphs, as those of a shape.
/// </summary>
/// <remarks>
/// The camera turns the text around the middle of the shape, whatever the place of the text in it, and is applied before the camera of the shape itself. As for shapes there is no depth and no light without a
/// scene. All sides of the extrusion are behind all fronts, so they are drawn first; effects are around the sides too when all of the text is one layer of effects. Text in 3D is drawn as
/// outlines; the caller draws the glyph runs invisibly above them (FR-SCN-145). Flat text (<c>a:flatTx</c>) stays out of the scene.
/// </remarks>
internal sealed class Text3DApproximator
{
    /// <summary>The largest number of sides of a text that get a bevel or an extrusion.</summary>
    private const int MaxSides = 32_768;

    private readonly ElementContext _element;
    private readonly Shape3D _format;
    private readonly LightRig3D _rig;
    private readonly Vector2? _depth;
    private readonly Matrix3x2 _toPage;
    private readonly float _reach;
    private readonly double _turn;

    private Text3DApproximator(ElementContext element, Scene3D scene, Shape3D format, DiagramScene? diagram)
    {
        _element = element;
        _format = format;
        _rig = scene.LightRig;
        _toPage = AffineCameraProjector.GetMirror(element.Shape, element.Size) * element.Transform;
        if (diagram is null)
        {
            _depth = AffineCameraProjector.GetDepth(scene, format, element.Size);
        }
        else
        {
            _depth = diagram.GetDepth(format, element.Transform, element.Size) is { } depth && Matrix3x2.Invert(_toPage, out Matrix3x2 toBox) ? Vector2.TransformNormal(depth, toBox) : null;
            _turn = diagram.GetTurn(_toPage);
        }

        _reach = ContourBuilder.GetReach(format);
    }

    /// <summary>Gets how far the outlines reach beyond the glyphs in points.</summary>
    internal float Overhang => _reach + (_depth?.Length() ?? 0);

    /// <summary>Gets the 3D formatting of a text.</summary>
    /// <param name="element">The shape.</param>
    /// <param name="body">Its text.</param>
    /// <param name="projection">What the camera makes of the place of the text, a matrix from the page to the page, or <see langword="null"/> when it changes nothing.</param>
    /// <returns><see langword="null"/> when the glyphs are drawn as those of flat text.</returns>
    internal static Text3DApproximator? Of(ElementContext element, TextBody body, out Matrix3x2? projection)
    {
        projection = null;
        if (element.Page.Options.DisableText3D)
        {
            return null;
        }

        (Scene3D? scene, Text3DSpec? text) = BodyPropertiesResolver.ResolveThreeD(body);

        // The text of a diagram stands in the scene of the diagram, whose camera is around it already.
        DiagramScene? diagram = scene is null && text is Text3DSpec.Extruded ? element.Diagram : null;
        scene ??= diagram?.Scene;
        if (scene is null || text is Text3DSpec.Flat || element.Shape is not AutoShape)
        {
            return null;
        }

        Shape3D? format = (text as Text3DSpec.Extruded)?.Shape;
        projection = diagram is not null ? null : AffineCameraProjector.GetProjection(element.Shape, scene, format?.Z, element.Transform, element.Size);
        bool isLit = format is not null && ColorModeFilter.Of(element.Builder) is null or { DrawsEffects: true };
        if (projection is null && !isLit)
        {
            return null;
        }

        element.Page.ReportOnce(DiagnosticDescriptors.ThreeDApproximated, "extrusion", element.Ref);
        if (isLit && (scene.Backdrop is not null || !AffineCameraProjector.IsPlain(scene.Camera)))
        {
            ThreeDEmitter.Report(element);
        }

        return isLit ? new Text3DApproximator(element, scene, format!, diagram) : null;
    }

    /// <summary>Gets the bounds of the text with its depth and contour, without the camera.</summary>
    /// <param name="bounds">The bounds of the glyphs on the page.</param>
    internal RectangleF Extend(RectangleF bounds)
    {
        RectangleF front = bounds.Inflate(_reach, _reach);
        var depth = Vector2.TransformNormal(_depth ?? default, _toPage);
        return VisualBounds.Unite(front, front.Offset(depth.X, depth.Y));
    }

    /// <summary>Gets the outline of glyphs in the frame of the layout.</summary>
    internal static Path GetOutline(PositionedGlyphRun run)
    {
        return run.IsUpright
            ? PathTransform.Transform(GlyphRunGeometry.GetOutline(VerticalTextEmitter.Create(run)), VerticalTextEmitter.UprightToFrame)
            : GlyphRunGeometry.GetOutline(run.Run);
    }

    /// <summary>Draws a part of a line. The frame of the layout is the current space.</summary>
    internal void Draw(IReadOnlyList<PositionedGlyphRun> runs, IReadOnlyList<TextDecoration> decorations, in TextLineFrame line)
    {
        IReadOnlyList<TextPaintSource> paints = _element.Page.TextInputs.Paints;
        TextLineFrame frame = line;
        Piece[] pieces =
        [
            .. decorations.Where(static decoration => decoration.Kind == TextDecorationKind.Highlight).Select(ToPiece),
            .. runs.Select(run => new Piece(run.LineIndex, GetOutline(run), paints[run.Style.StyleKey]) { Run = run }),
            .. decorations.Where(static decoration => decoration.Kind != TextDecorationKind.Highlight).Select(ToPiece),
        ];
        Draw(pieces, _ => frame);

        Piece ToPiece(TextDecoration decoration)
        {
            return new Piece(decoration.LineIndex, decoration.Outline, paints[decoration.StyleKey]) { Decoration = decoration };
        }
    }

    /// <summary>Draws the parts of a text. The frame of the layout is the current space.</summary>
    /// <param name="pieces">The glyph runs and decorations in drawing order.</param>
    /// <param name="frameOf">Gets the line that a piece stands in, for its paints and effects.</param>
    /// <param name="markers">The markers of the paragraphs, each of which is then drawn on its own, or <see langword="null"/>.</param>
    internal void Draw(IReadOnlyList<Piece> pieces, Func<Piece, TextLineFrame> frameOf, TextElementMarkers? markers)
    {
        if (markers is null)
        {
            Draw(pieces, frameOf);
            return;
        }

        foreach (IGrouping<int, Piece> paragraph in pieces.GroupBy(static piece => piece.Paragraph))
        {
            using BuilderScope marker = _element.Builder.Element(markers.GetParagraph(paragraph.Key));
            Draw([.. paragraph], frameOf);
        }
    }

    private void Draw(IReadOnlyList<Piece> pieces, Func<Piece, TextLineFrame> frameOf)
    {
        List<Front> fronts = GetFronts(pieces, frameOf);
        List<(int Start, int End, EffectProperties? Effects)> groups = GetGroups(fronts);
        if (groups.Count != 1)
        {
            DrawSides(fronts);
        }

        foreach ((int start, int end, EffectProperties? effects) in groups)
        {
            LineProperties? widest = null;
            for (int i = start; i < end; i++)
            {
                widest = RunEffectGrouper.GetWider(widest, fronts[i].Line);
            }

            using EmissionScope layer = TextEffectEmitter.Open(effects, widest, fronts[start].Frame);
            if (groups.Count == 1)
            {
                DrawSides(fronts);
            }

            for (int i = start; i < end; i++)
            {
                Draw(fronts[i]);
            }
        }
    }

    private List<Front> GetFronts(IReadOnlyList<Piece> pieces, Func<Piece, TextLineFrame> frameOf)
    {
        PageBuildState page = _element.Page;
        var fronts = new List<Front>(pieces.Count);
        int sides = 0;
        foreach (Piece piece in pieces.Where(static piece => piece.Blank is null && !piece.Outline.IsEmpty))
        {
            page.CancellationToken.ThrowIfCancellationRequested();
            TextLineFrame frame = frameOf(piece) with { IsInvisible = false, ThreeD = null, Overhang = Overhang };
            if (piece.Decoration is { Kind: TextDecorationKind.Highlight } or { IsHairline: true } || !Matrix3x2.Invert(_toPage, out Matrix3x2 toBox) || !Matrix3x2.Invert(frame.ToPage, out Matrix3x2 toFrame))
            {
                fronts.Add(new Front(piece, frame));
                continue;
            }

            (Fill fill, LineProperties? line) = piece.Decoration is { } decoration
                ? DecorationEmitter.GetFormat(decoration.Kind, piece.Source.Run)
                : (RunPaintMapper.GetFill(piece.Source), piece.Source.Run.Outline);
            line = line is { Fill: not (null or NoFill) } ? RunPaintMapper.Complete(line) : null;
            bool isFilled = fill is not NoFill;
            if (!isFilled && line is null)
            {
                continue;
            }

            // Glyphs of variable fonts and joined scripts overlap, which would give edges within the letters.
            Path outline = PathGeometry.Union([PathTransform.Transform(piece.Outline, frame.ToPage * toBox)], Silhouette.Tolerance, page.CancellationToken);
            float width = line is null ? 0 : StrokeStyleMapper.Map(line).Width;
            Silhouette silhouette = isFilled ? Silhouette.Of(outline, width / 2)
                : width > 0 ? Silhouette.OfLine([outline], StrokeStyleMapper.Map(line!), page.CancellationToken)
                : Silhouette.Of(outline, 0);
            if (silhouette.IsEmpty)
            {
                continue;
            }

            (ColorF Face, ColorF? Line)? plain = ThreeDEmitter.GetPlainColors(page, isFilled ? fill : null, line);
            sides += silhouette.SideCount;
            fronts.Add(new Front(piece, frame)
            {
                Fill = fill,
                Line = line,
                LineWidth = isFilled ? width : 0,
                Silhouette = silhouette,
                Outline = outline,
                Plain = plain,
                Shading = new MaterialShading(_format.Material ?? PresetMaterial.WarmMatte, _rig, plain?.Face.A ?? 1, _turn),
                ToFrame = _toPage * toFrame,
            });
        }

        if (sides > MaxSides)
        {
            ThreeDEmitter.Report(_element);
            fronts.ForEach(static front => front.IsSimple = true);
        }

        return fronts;
    }

    /// <summary>Gets the neighbors that share a layer of effects. Text on one line has the effects of the line; bent text of several lines is one body.</summary>
    private static List<(int Start, int End, EffectProperties? Effects)> GetGroups(List<Front> fronts)
    {
        var groups = new List<(int Start, int End, EffectProperties? Effects)>();
        for (int i = 0; i < fronts.Count; i++)
        {
            EffectProperties? effects = fronts[i].Piece.Decoration?.Kind == TextDecorationKind.Highlight ? null : TextEffectEmitter.Get(fronts[i].Piece.Source.Run);
            if (i > 0 && Equals(groups[^1].Effects, effects) && (effects is null || fronts[i].Frame == fronts[i - 1].Frame))
            {
                groups[^1] = groups[^1] with { End = i + 1 };
            }
            else
            {
                groups.Add((i, i + 1, effects));
            }
        }

        return groups;
    }

    private void DrawSides(List<Front> fronts)
    {
        if (_depth is not { } depth)
        {
            return;
        }

        // Neighbors mostly have one color; sides of different opacity are drawn apart.
        PageBuildState page = _element.Page;
        DisplayListBuilder builder = _element.Builder;
        for (int start = 0; start < fronts.Count;)
        {
            if (fronts[start].Silhouette is null || fronts[start].IsSimple || !(fronts[start].Shading!.Facing.Opacity > 0))
            {
                start++;
                continue;
            }

            var sides = new List<ExtrusionApproximator.Side>();
            var colors = new Dictionary<ExtrusionApproximator.Side, ColorF>();
            int end = start;
            for (; end < fronts.Count && (fronts[end].Silhouette is null || fronts[end].Shading!.Facing.Opacity == fronts[start].Shading!.Facing.Opacity); end++)
            {
                if (fronts[end] is not { Silhouette: { } silhouette } front)
                {
                    continue;
                }

                ColorF color = _format.ExtrusionColor is { } declared ? page.Colors.Resolve(declared)
                    : front.Plain?.Face ?? ExtrusionApproximator.GetColor(page, front.Fill is NoFill ? front.Line?.Fill : front.Fill);
                foreach (ExtrusionApproximator.Side side in ExtrusionApproximator.GetSides(silhouette, depth))
                {
                    if (colors.TryAdd(side, color))
                    {
                        sides.Add(side);
                    }
                }
            }

            if (sides.Count > 0)
            {
                using BuilderScope box = builder.Transform(fronts[start].ToFrame);
                ExtrusionApproximator.Draw(builder, ExtrusionApproximator.Sort(sides), depth, fronts[start].Shading!, side => colors[side], Vector2.One);
            }

            start = end;
        }
    }

    private void Draw(Front front)
    {
        DisplayListBuilder builder = _element.Builder;
        if (front.Silhouette is not { } silhouette)
        {
            DecorationEmitter.Emit(front.Piece.Decoration!, front.Piece.Outline, front.Frame);
            return;
        }

        MaterialShading shading = front.Shading!;
        List<BevelShader> shaders = [];
        Bevel3D? bevel = front.IsSimple ? null : _format.Top;
        foreach (Silhouette island in bevel is null ? [silhouette] : silhouette.Split())
        {
            shaders.Add(new BevelShader(island, shading, bevel, Vector2.One, front.LineWidth, _element.Page.CancellationToken));
        }

        bool hasBevel = shaders.Exists(static shader => shader.Width > 0);
        if (hasBevel)
        {
            DrawContour(front);
        }

        using (var layer = EmissionScope.Open(builder))
        {
            if (LightPasses.IsTranslucent(shading))
            {
                builder.PushLayer(LightPasses.GetLayer(builder, shading, shaders, front.ToFrame));
            }

            if (front.Plain is not { } plain)
            {
                DrawLit(front, shaders);
            }
            else if (hasBevel)
            {
                using BuilderScope box = builder.Transform(front.ToFrame);
                using BuilderScope clip = builder.Layer(new LayerParams(1, isolated: true, clipPathId: builder.AddPath(silhouette.ToPath())));
                foreach (BevelShader shader in shaders)
                {
                    shader.Draw(builder, light => light.Apply(plain.Face), plain.Line is { } line ? light => light.Apply(line) : null);
                }
            }
            else
            {
                using BuilderScope box = builder.Transform(front.ToFrame);
                DrawFlat(front, plain.Face, plain.Line);
            }
        }

        if (!hasBevel)
        {
            DrawContour(front);
        }
    }

    private void DrawFlat(Front front, ColorF face, ColorF? line)
    {
        DisplayListBuilder builder = _element.Builder;
        SurfaceLight light = front.Shading!.Facing;
        bool isFilled = front.Fill is not NoFill;
        builder.FillPath(builder.AddPath(isFilled ? front.Outline! : front.Silhouette!.ToPath()), builder.AddPaint(new SolidPaint(light.Apply(face))));
        if (isFilled && line is { } color)
        {
            builder.StrokePath(builder.AddPath(front.Outline!), builder.AddStroke(StrokeStyleMapper.Map(front.Line!)), builder.AddPaint(new SolidPaint(light.Apply(color))));
        }
    }

    /// <summary>Draws a front whose fill has several colors as that of flat text, and the light above it.</summary>
    private void DrawLit(Front front, List<BevelShader> shaders)
    {
        DisplayListBuilder builder = _element.Builder;
        using BuilderScope layer = builder.Layer(new LayerParams(1, isolated: true));
        if (front.Piece.Run is { IsUpright: true } && Matrix3x2.Invert(VerticalTextEmitter.UprightToFrame, out Matrix3x2 toUpright))
        {
            using BuilderScope upright = builder.Transform(VerticalTextEmitter.UprightToFrame);
            DecorationEmitter.Draw(PathTransform.Transform(front.Piece.Outline, toUpright), isHairline: false, front.Fill!, front.Line, front.Frame.ToUpright());
        }
        else
        {
            DecorationEmitter.Draw(front.Piece.Outline, isHairline: false, front.Fill!, front.Line, front.Frame);
        }

        using BuilderScope box = builder.Transform(front.ToFrame);
        shaders.ForEach(shader => LightPasses.Draw(builder, shader));
    }

    private void DrawContour(Front front)
    {
        if (_reach > 0)
        {
            using BuilderScope box = _element.Builder.Transform(front.ToFrame);
            ContourBuilder.Draw(_element.Builder, front.Silhouette!.ToPath(), _reach, _element.Page.Colors.Resolve(_format.ContourColor!));
        }
    }

    /// <summary>A part of the text that is drawn in one go. One without a silhouette is flat: a highlight, or a line as thin as a pixel.</summary>
    private sealed record Front(Piece Piece, TextLineFrame Frame)
    {
        internal Fill? Fill { get; init; }

        internal LineProperties? Line { get; init; }

        /// <summary>Gets the width of the line around a filled outline, or 0.</summary>
        internal float LineWidth { get; init; }

        /// <summary>Gets the edges with the line, in the box of the shape.</summary>
        internal Silhouette? Silhouette { get; init; }

        /// <summary>Gets the outline without the line, in the box of the shape.</summary>
        internal Path? Outline { get; init; }

        internal (ColorF Face, ColorF? Line)? Plain { get; init; }

        internal MaterialShading? Shading { get; init; }

        /// <summary>Gets the matrix from the box of the shape, which is not flipped, to the frame of the layout.</summary>
        internal Matrix3x2 ToFrame { get; init; }

        /// <summary>Gets or sets a value indicating whether the text has too many sides for bevels and an extrusion.</summary>
        internal bool IsSimple { get; set; }
    }
}
