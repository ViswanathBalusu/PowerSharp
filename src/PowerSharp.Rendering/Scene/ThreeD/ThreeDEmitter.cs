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
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using CoreDiagnostics = PowerSharp.Diagnostics.DiagnosticDescriptors;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The 3D formatting of a shape seen from the front (level A of spec 10 section 6.15): the light on its face, its top bevel and its contour, of
/// which a turned camera shows the flat picture (<see cref="AffineCameraProjector"/>), and the sides of its extrusion (<see cref="ExtrusionApproximator"/>). PS2403 reports the
/// extrusion once for the page (FR-SCN-186), and PS1005 what is not drawn, as the backdrop, once for the presentation (FR-FMT-187).
/// </summary>
/// <remarks>
/// A shape of plain colors is painted with the lit colors. Any other is drawn as usual into a layer, on which three layers with blend modes then have the same effect
/// (<see cref="SurfaceLight"/>). Text is above all of it and is not lit, as in PowerPoint.
/// </remarks>
internal sealed class ThreeDEmitter
{
    private const string ReportKey = "Scene.ThreeD";

    private readonly ElementContext _element;
    private readonly Silhouette _silhouette;
    private readonly MaterialShading _shading;
    private readonly BevelShader _shader;
    private readonly ColorF? _contour;
    private readonly float _reach;
    private readonly (ColorF Face, ColorF? Line)? _plain;
    private readonly bool _isHidden;

    private ThreeDEmitter(ElementContext element, Silhouette silhouette, MaterialShading shading, BevelShader shader, (ColorF Face, ColorF? Line)? plain)
    {
        _element = element;
        _silhouette = silhouette;
        _shading = shading;
        _shader = shader;
        Shape3D shape = element.Format.Shape3D.Value!;
        _reach = ContourBuilder.GetReach(shape);
        _contour = _reach > 0 ? element.Page.Colors.Resolve(shape.ContourColor!) : null;
        _plain = plain;
        _isHidden = shading.Facing.Opacity <= 0 && !shading.HasOpacityOfSides;
    }

    /// <summary>Gets how far the contour of an element reaches beyond its line in points.</summary>
    internal static float GetContourReach(ElementContext element)
    {
        return IsLit(element) ? GetContourReach(element.Shape, element.Format) : 0;
    }

    /// <summary>Gets how far the contour of a shape reaches beyond its line in points.</summary>
    internal static float GetContourReach(Shape shape, EffectiveShapeFormat format)
    {
        return HasThreeD(shape, format) ? ContourBuilder.GetReach(format.Shape3D.Value) : 0;
    }

    /// <summary>Gets minus 1 for each axis on which an element is flipped, else 1.</summary>
    internal static Vector2 GetFlip(ElementContext element)
    {
        ShapeFrame? frame = element.Shape.GetEffectiveFrame().Value;
        return new Vector2(frame?.FlipHorizontal == true ? -1 : 1, frame?.FlipVertical == true ? -1 : 1);
    }

    /// <summary>Gets the way from the front of an element to the back of its extrusion in the space of the shape, or <see langword="null"/> when no sides are seen.</summary>
    internal static Vector2? GetDepth(ElementContext element)
    {
        return IsLit(element) ? ExtrusionApproximator.GetDepth(element) : null;
    }

    /// <summary>Tells whether an element has a bevel, along whose edges its line has pointed corners; that of a picture then lies on its edge and not outside.</summary>
    internal static bool HasBevel(ElementContext element)
    {
        return IsLit(element) && element.Format.Shape3D.Value is { Top: { } top } && top.Width is not { Emu: <= 0 } && top.Height is not { Emu: <= 0 } && !IsMultiPart(element);
    }

    /// <summary>Prepares an element with 3D formatting before its fill is drawn; the scopes that it opens are closed by the caller.</summary>
    /// <returns>What <see cref="Finish"/> is called on after the line, or <see langword="null"/> when the element is flat.</returns>
    internal static ThreeDEmitter? Open(ElementContext element)
    {
        if (!IsLit(element))
        {
            // A flat shape has its camera all the same; only a perspective one is not drawn as it is (FR-SCN-187).
            if (element.Projection is not null && AffineCameraProjector.IsFitted(element.Format.Scene3D.Value!.Camera))
            {
                Report(element);
            }

            return null;
        }

        Scene3D scene = element.Format.Scene3D.Value!;
        Shape3D shape = element.Format.Shape3D.Value!;
        bool isMultiPart = IsMultiPart(element);
        Bevel3D? bevel = isMultiPart ? null : shape.Top;
        if (scene.Backdrop is not null || !AffineCameraProjector.IsPlain(scene.Camera) || (isMultiPart && shape.Top is not null))
        {
            Report(element);
        }

        bool isFilled = IsFilled(element);
        bool isLined = element.Format.Line.IsVisible;
        StrokeStyle line = StrokeStyleMapper.Map(element.Line);
        float outset = isLined ? VisualBounds.GetLineReach(element).Side : 0;
        Silhouette silhouette = isFilled || !isLined
            ? Silhouette.Of(element.Outline.Boundary, outset)
            : line.IsHairline ? Silhouette.Of(new PathBuilder().ToPath(), 0)
            : Silhouette.OfLine([.. element.Outline.Paths.Where(static path => path.IsStroked && !path.Path.IsEmpty).Select(static path => path.Path)], line, element.Page.CancellationToken);
        if (silhouette.IsEmpty)
        {
            return null;
        }

        (ColorF Face, ColorF? Line)? plain = isMultiPart ? null : GetPlainColors(element);
        var shading = new MaterialShading(shape.Material ?? PresetMaterial.WarmMatte, scene.LightRig, plain?.Face.A ?? 1, element.Diagram?.GetTurn(AffineCameraProjector.GetMirror(element.Shape, element.Size) * element.Transform) ?? 0);
        bool hasFront = isFilled || isLined;
        var shader = new BevelShader(silhouette, shading, hasFront ? bevel : null, GetFlip(element), isFilled && isLined ? line.Width : 0, element.Page.CancellationToken);
        var emitter = new ThreeDEmitter(element, silhouette, shading, shader, plain);
        if (shape.ExtrusionHeight is { Emu: > 0 })
        {
            if (hasFront && ExtrusionApproximator.Draw(element, silhouette, shading, plain?.Face))
            {
                element.Page.ReportOnce(DiagnosticDescriptors.ThreeDApproximated, "extrusion", element.Ref);
            }
            else
            {
                Report(element);
            }
        }

        if (shader.Width > 0)
        {
            emitter.DrawContour();
        }

        if (hasFront && (plain is null || LightPasses.IsTranslucent(shading)))
        {
            element.Builder.PushLayer(LightPasses.GetLayer(element.Builder, shading, [shader], element.Transform));
        }

        return emitter;
    }

    /// <summary>Draws the light, or the lit shape, above the fill and the line of the element.</summary>
    /// <param name="scope">The scope around what <see cref="Open"/> opened; it is closed before the contour is drawn.</param>
    internal void Finish(EmissionScope scope)
    {
        DisplayListBuilder builder = _element.Builder;
        if (IsFilled(_element) || _element.Format.Line.IsVisible)
        {
            using BuilderScope transform = builder.Transform(_element.Transform);
            if (_plain is { } plain)
            {
                using BuilderScope clip = builder.Layer(new LayerParams(1, isolated: true, clipPathId: builder.AddPath(_silhouette.ToPath())));
                _shader.Draw(builder, light => light.Apply(plain.Face), plain.Line is { } line ? light => light.Apply(line) : null);
            }
            else
            {
                LightPasses.Draw(builder, _shader);
            }
        }

        scope.Dispose();
        if (_isHidden)
        {
            DrawWireframe();
        }

        if (!(_shader.Width > 0))
        {
            DrawContour();
        }
    }

    private void DrawContour()
    {
        if (_contour is { } color)
        {
            using BuilderScope transform = _element.Builder.Transform(_element.Transform);
            ContourBuilder.Draw(_element.Builder, _silhouette.ToPath(), _reach, color);
        }
    }

    /// <summary>Measured: a shape of the material <c>legacyWireframe</c> shows only its edges, as black lines of one or two pixels.</summary>
    private void DrawWireframe()
    {
        DisplayListBuilder builder = _element.Builder;
        using BuilderScope transform = builder.Transform(_element.Transform);
        builder.StrokePath(builder.AddPath(_silhouette.ToPath()), builder.AddStroke(new StrokeStyle(0.75f)), builder.AddPaint(new SolidPaint(new ColorF(0, 0, 0, 1))));
    }

    /// <summary>Tells whether light falls on a shape: PowerPoint wants both a scene and a 3D format.</summary>
    private static bool HasThreeD(Shape shape, EffectiveShapeFormat format)
    {
        return shape is AutoShape or Connector or PictureFrame && format.Scene3D.Value is not null && format.Shape3D.Value is not null;
    }

    private static bool IsLit(ElementContext element)
    {
        return HasThreeD(element.Shape, element.Format)
            && ColorModeFilter.Of(element.Builder) is null or { DrawsEffects: true };
    }

    /// <summary>Tells whether parts of the shape have a lighter or darker fill, as the top of a cylinder. Measured: such shapes have no bevel.</summary>
    private static bool IsMultiPart(ElementContext element)
    {
        return element.Outline.Paths.Any(static path => path.Fill is not (PathFillMode.None or PathFillMode.Normal));
    }

    private static bool IsFilled(ElementContext element)
    {
        return element.Shape is PictureFrame || (element.Shape is AutoShape && element.Format.Fill.Value is not NoFill && !element.Outline.Boundary.IsEmpty);
    }

    // Without a place, so that the report does not depend on which page is drawn first.
    internal static void Report(ElementContext element)
    {
        element.Page.Snapshot.Reporter.Report(CoreDiagnostics.ThreeDFormattingRenderedApproximately, deduplicationKey: ReportKey);
    }

    /// <summary>Gets the colors of a shape that has one color for its fill and one for its line, both equally opaque. Lines within the shape are left to the layers.</summary>
    private static (ColorF Face, ColorF? Line)? GetPlainColors(ElementContext element)
    {
        if (element.Shape is PictureFrame || EffectDagMapper.ToList(element.Format.Effects.Value) is { FillOverlay: not null } or { InnerShadow: not null })
        {
            return null;
        }

        bool isLined = element.Format.Line.IsVisible;
        if (isLined && (IsFilled(element) ? element.Outline.Paths.Any(static path => path.IsStroked && path.Fill == PathFillMode.None) : HasArrowhead(element.Line)))
        {
            return null;
        }

        return GetPlainColors(element.Page, IsFilled(element) ? element.Format.Fill.Value : null, isLined ? element.Line : null);
    }

    /// <summary>Gets the colors of a front that has one color for its fill and one for its line, both equally opaque.</summary>
    /// <param name="page">The page.</param>
    /// <param name="fill">The fill, or <see langword="null"/> for a front that is only a line.</param>
    /// <param name="outline">The line, or <see langword="null"/> when none is drawn.</param>
    internal static (ColorF Face, ColorF? Line)? GetPlainColors(PageBuildState page, Fill? fill, LineProperties? outline)
    {
        ColorF? line = null;
        if (outline is not null)
        {
            line = !StrokeStyleMapper.Map(outline).IsDashed && outline.Compound is null or CompoundLine.Single && outline.Alignment != PenAlignment.Inset ? GetPlainColor(page, outline.Fill) : null;
            if (line is null)
            {
                return null;
            }
        }

        if (fill is null)
        {
            return line is { } only ? (only, null) : null;
        }

        return GetPlainColor(page, fill) is { } face && (line is null || line.Value.A == face.A) ? (face, line) : null;
    }

    private static bool HasArrowhead(LineProperties line)
    {
        return (line.Head ?? LineDefaults.End).Type != LineEndType.None || (line.Tail ?? LineDefaults.End).Type != LineEndType.None;
    }

    private static ColorF? GetPlainColor(PageBuildState page, Fill? fill)
    {
        return fill is SolidFill solid && page.Colors.Resolve(solid.Color) is { A: > 0 } color ? color : null;
    }
}
