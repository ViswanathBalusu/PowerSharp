// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.SmartArt;

/// <summary>
/// Turns the output shapes of a diagram into its drawing (FR-SMA-200 to FR-SMA-203): place, geometry, the fill, line and effects that the definitions and the user give, the references of the quick style, and the text.
/// Colors stay scheme colors with their offsets, so a drawing follows the theme. The model does not change.
/// </summary>
internal sealed class DrawingGenerator
{
    private readonly SmartArtStyleSources _sources;

    // The first shape of each data point, which has the formatting of the point (FR-SMA-060).
    private readonly Dictionary<SmartArtPoint, LayoutItem> _primary = new(ReferenceEqualityComparer.Instance);

    private DrawingGenerator(SmartArtDiagram diagram, LayoutItem root)
    {
        _sources = SmartArtStyleSources.Of(diagram);
        var shown = new Dictionary<SmartArtPoint, List<LayoutItem>>(ReferenceEqualityComparer.Instance);
        var associated = new Dictionary<SmartArtPoint, LayoutItem>(ReferenceEqualityComparer.Instance);
        foreach (LayoutItem item in root.SelfAndDescendants())
        {
            foreach (SmartArtPoint point in item.Instance.PresentationOf)
            {
                if (!shown.TryGetValue(point, out List<LayoutItem>? items))
                {
                    shown.Add(point, items = []);
                }

                items.Add(item);
            }

            if (HasLabel(item))
            {
                _ = associated.TryAdd(item.Instance.Context, item);
            }
        }

        foreach ((SmartArtPoint point, List<LayoutItem> items) in shown)
        {
            _primary.Add(point, (items.Count > 1 ? items.Find(static item => item.Algorithm == AlgorithmType.Text) : null) ?? items.Find(HasLabel) ?? items[0]);
        }

        foreach ((SmartArtPoint point, LayoutItem item) in associated)
        {
            _ = _primary.TryAdd(point, item);
        }
    }

    /// <summary>Makes the drawing of a layout.</summary>
    /// <param name="diagram">The diagram that was laid out.</param>
    /// <param name="shapes">The output shapes in z-order.</param>
    /// <returns>The drawing, which belongs to no diagram yet.</returns>
    internal static SmartArtDrawing Create(SmartArtDiagram diagram, IReadOnlyList<OutputShape> shapes)
    {
        ArgumentNullException.ThrowIfNull(diagram);
        ArgumentNullException.ThrowIfNull(shapes);
        if (shapes.Count == 0)
        {
            return new SmartArtDrawing([]);
        }

        LayoutItem root = shapes[0].Item;
        while (root.Parent is { } parent)
        {
            root = parent;
        }

        var generator = new DrawingGenerator(diagram, root);
        return new SmartArtDrawing(shapes.Select(generator.Create));
    }

    private SmartArtDrawingShape Create(OutputShape shape)
    {
        PresentationInstance instance = shape.Item.Instance;
        SmartArtPoint? node = instance.PresentationOf.FirstOrDefault(static point => point.IsNode);
        SmartArtPoint data = node ?? instance.Context;
        SmartArtPoint styled = CreateStyledPoint(instance);
        EffectiveShapeFormat format = SmartArtShapeStyleResolver.Resolve(_sources, styled, _primary.GetValueOrDefault(data) == shape.Item ? data : null);
        var properties = new SmartArtShapeProperties
        {
            Transform = new DeclaredTransform(
                shape.Bounds.Location,
                shape.Bounds.Size,
                shape.Rotation == default ? null : shape.Rotation,
                shape.FlipHorizontal ? true : null,
                shape.FlipVertical ? true : null),
            Geometry = shape.Geometry,
        };
        if (shape.HidesGeometry)
        {
            properties.Format.Fill = Fill.None;
            properties.Format.Line = new LineProperties(fill: Fill.None);
        }
        else
        {
            properties.Format.Fill = format.Fill.Value;
            properties.Format.Line = GetLine(format.Line, shape.Arrowheads);
            properties.Format.Shape3D = format.Shape3D.Value;
        }

        // Written also when there are none, so that nothing comes from the effect reference of the style. PowerPoint writes the scene of a label, and leaves the one for the whole diagram out.
        properties.Format.Effects = shape.HidesGeometry ? EffectList.Empty : format.Effects.Value;
        QuickStyleLabel? label = _sources.GetQuickStyleLabel(instance.StyleLabel);
        properties.Format.Scene3D = styled.ShapeProperties?.Scene3D ?? (shape.HidesGeometry ? null : label?.Scene);

        ShapeFrameText? text = DrawingTextWriter.Create(shape, SmartArtSceneResolver.Resolve(_sources.QuickStyle, label, styled).Text);
        return new SmartArtDrawingShape(
            instance.Existing?.ModelId ?? FormattableString.Invariant($"{shape.Item.Index}"),
            string.Empty,
            properties,
            GetStyle(styled),
            text?.Body,
            text?.Place)
        {
            ShownPoint = node,
        };
    }

    // What the resolver reads of a presentation point: the label of this layout, and what the user gave the point that there is.
    private static SmartArtPoint CreateStyledPoint(PresentationInstance instance)
    {
        PointPropertySet? existing = instance.Existing?.PropertySet;
        return new SmartArtPoint(string.Empty, PointType.Presentation)
        {
            PropertySet = new PointPropertySet
            {
                PresentationName = instance.LayoutNode.Name,
                StyleLabel = instance.StyleLabel,
                StyleIndex = instance.StyleIndex,
                StyleCount = instance.StyleCount,
                Coherent3DOff = existing?.Coherent3DOff,
                Style = existing?.Style?.Copy(),
            },
            ShapeProperties = instance.Existing?.ShapeProperties?.Copy(),
        };
    }

    // The matrix references are those of the quick style; the color of the font reference is the text color of the colors definition, which other programs do not look up.
    private ShapeStyleReference? GetStyle(SmartArtPoint styled)
    {
        PointPropertySet properties = styled.PropertySet!;
        if ((properties.Style ?? _sources.GetQuickStyleLabel(properties.StyleLabel)?.Style)?.Copy() is not { } style)
        {
            return null;
        }

        if (_sources.GetTextColor(styled) is { } color)
        {
            style.Font = new FontReference(style.Font.Collection, color);
        }

        return style;
    }

    private static LineProperties GetLine(EffectiveLine line, (bool Begin, bool End) arrowheads)
    {
        if (!line.IsVisible)
        {
            return new LineProperties(fill: Fill.None);
        }

        return new LineProperties(
            line.Width.Value,
            line.Cap.Value,
            line.Compound.Value,
            line.Alignment.Value,
            line.Fill.Value,
            line.Dash.Value,
            line.Join.Value,
            GetEnd(line.Head.Value, arrowheads.Begin),
            GetEnd(line.Tail.Value, arrowheads.End),
            line.Sketch.Value);
    }

    private static LineEnd? GetEnd(LineEnd end, bool isArrow)
    {
        return end.Type != LineEndType.None ? end : isArrow ? new LineEnd(LineEndType.Arrow) : null;
    }

    private static bool HasLabel(LayoutItem item)
    {
        return item.Instance.StyleLabel is { Length: > 0 };
    }
}
