// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Themes;

namespace PowerSharp.SmartArt;

/// <summary>
/// The fill, line, effects and 3D of the shape of a presentation point (spec 18 section 6.5, FR-SMA-110, FR-SMA-113): the overrides of the point, those of the data
/// point for the primary shape of a node, the colors of its label, the references of its quick-style label through the theme, then nothing.
/// </summary>
internal static class SmartArtShapeStyleResolver
{
    /// <summary>Resolves a shape with the source level of every value.</summary>
    /// <param name="sources">The definitions and the theme.</param>
    /// <param name="point">The presentation point.</param>
    /// <param name="data">The data point whose declared formatting the shape takes, or <see langword="null"/> when it is not the primary shape of a node.</param>
    /// <returns>The effective formatting.</returns>
    internal static EffectiveShapeFormat Resolve(SmartArtStyleSources sources, SmartArtPoint point, SmartArtPoint? data)
    {
        PointPropertySet? properties = point.PropertySet;
        string? name = properties?.StyleLabel;
        QuickStyleLabel? quick = sources.GetQuickStyleLabel(name);
        ColorStyleLabel? colors = sources.GetColorLabel(name);
        int index = properties?.StyleIndex ?? -1;
        int count = properties?.StyleCount ?? -1;
        EffectiveTheme? theme = sources.Theme;
        ColorSpec? fillColor = Pick(colors?.Fill);
        ColorSpec? lineColor = Pick(colors?.Line);
        ColorSpec? effectColor = Pick(colors?.Effect);

        // The dgm:style of the point itself replaces that of the label.
        ShapeStyleReference? reference = properties?.Style ?? quick?.Style;
        SmartArtScene scene = SmartArtSceneResolver.Resolve(sources.QuickStyle, quick, point);
        Fill? fill = null;
        LineProperties? line = null;
        EffectStyle? effect = null;
        if (reference is not null && theme is not null)
        {
            fill = StyleReferenceResolution.Fill(theme, Recolor(reference.Fill, fillColor));
            line = StyleReferenceResolution.Line(theme, Recolor(reference.Line, lineColor));
            effect = StyleReferenceResolution.Effect(theme, Recolor(reference.Effect, effectColor));
        }
        else
        {
            // Without a quick style the colors are all there is.
            fill = fillColor is null ? null : new SolidFill(fillColor);
            line = lineColor is null ? null : new LineProperties(fill: new SolidFill(lineColor));
        }

        if (sources.HidesGeometry(point))
        {
            (fill, line, effect, fillColor, lineColor) = (null, null, null, null, null);
        }

        if (scene.Scene is not null || scene.Shape is not null)
        {
            effect = new EffectStyle(effect?.Effects, scene.Scene ?? effect?.Scene, scene.Shape ?? effect?.Shape3D);
        }

        SourceLevel style = properties?.Style is null ? SourceLevel.QuickStyle : SourceLevel.PresentationPoint;
        EffectiveShapeFormat resolved = FormatResolver.Resolve(FormatQuery.OfStyle(
            point.ShapeProperties?.Format, data?.ShapeProperties?.Format, reference, fill, line, effect));
        EffectiveLine edge = resolved.Line;
        return new EffectiveShapeFormat(
            Level(resolved.Fill, fillColor is null ? style : SourceLevel.ColorsDefinition),
            new EffectiveLine(
                edge.IsVisible,
                Level(edge.Width, style),
                Level(edge.Cap, style),
                Level(edge.Compound, style),
                Level(edge.Alignment, style),
                Level(edge.Fill, lineColor is null ? style : SourceLevel.ColorsDefinition),
                Level(edge.Dash, style),
                Level(edge.Join, style),
                Level(edge.Head, style),
                Level(edge.Tail, style),
                Level(edge.Sketch, style)),
            Level(resolved.Effects, style),
            Level(resolved.Scene3D, style),
            Level(resolved.Shape3D, style));

        ColorSpec? Pick(ColorList? list)
        {
            return list is null || theme is null ? null : ColorListApplier.Pick(list, index, count, theme);
        }

        static StyleMatrixReference Recolor(StyleMatrixReference matrix, ColorSpec? color)
        {
            return color is null ? matrix : new StyleMatrixReference(matrix.Index, color);
        }
    }

    // The shared resolver names its levels after shapes on slides: the point's own format is its declared one, the data point's is in the place of the layout's, and the
    // style of the definitions is in the place of the shape style.
    private static EffectiveValue<T> Level<T>(EffectiveValue<T> value, SourceLevel style)
    {
        SourceLevel level = value.Source switch
        {
            SourceLevel.Declared => SourceLevel.PresentationPoint,
            SourceLevel.Layout => SourceLevel.Declared,
            SourceLevel.ShapeStyle => style,
            _ => value.Source,
        };
        return new EffectiveValue<T>(value.Value, level, value.SourceNode);
    }
}
