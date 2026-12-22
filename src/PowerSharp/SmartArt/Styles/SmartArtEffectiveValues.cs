// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.RichText;

namespace PowerSharp.SmartArt;

/// <summary>The effective formatting of the text of a node in one of its shapes, with the source level of each value (FR-SMA-066, FR-SMA-115).</summary>
/// <param name="Latin">The font of Latin text.</param>
/// <param name="EastAsian">The font of East Asian text.</param>
/// <param name="ComplexScript">The font of complex-script text.</param>
/// <param name="Size">The size. A size that the layout engine fitted is at <see cref="SourceLevel.BuiltInDefault"/>.</param>
/// <param name="Bold">Whether the text is bold.</param>
/// <param name="Italic">Whether the text is italic.</param>
/// <param name="Fill">The color of the text.</param>
/// <param name="Outline">The line around the characters, or <see langword="null"/>.</param>
/// <param name="Effects">The effects of the text, or <see langword="null"/>.</param>
/// <param name="ThreeD">The text 3D of the quick style, or <see langword="null"/>.</param>
public sealed record SmartArtEffectiveText(
    EffectiveValue<ResolvedTextFont> Latin,
    EffectiveValue<ResolvedTextFont> EastAsian,
    EffectiveValue<ResolvedTextFont> ComplexScript,
    EffectiveValue<Length> Size,
    EffectiveValue<bool> Bold,
    EffectiveValue<bool> Italic,
    EffectiveValue<Fill> Fill,
    EffectiveValue<LineProperties?> Outline,
    EffectiveValue<EffectProperties?> Effects,
    EffectiveValue<Text3DSpec?> ThreeD);

/// <summary>The effective formatting of a shape of a node (FR-SMA-066).</summary>
/// <param name="Shape">Fill, line, effects and 3D.</param>
/// <param name="Text">The formatting of the node's text in the shape.</param>
public sealed record SmartArtEffectiveFormat(EffectiveShapeFormat Shape, SmartArtEffectiveText Text);

/// <summary>Resolves the effective formatting of the shapes of a diagram and keeps it until the presentation changes (FR-SMA-118).</summary>
internal static class SmartArtEffectiveValues
{
    // By the presentation point. Whether the shape is the primary one follows from the model, which the version covers.
    private static readonly EffectiveGroup<SmartArtPoint, SmartArtEffectiveFormat> s_shape = new("SmartArtEffectiveFormat", Compute);

    internal static SmartArtEffectiveFormat Get(SmartArtPoint presentationPoint)
    {
        return s_shape.Get(presentationPoint);
    }

    // The background and the outline of the whole diagram declare their formatting or have none (FR-SMA-005).
    internal static EffectiveShapeFormat Get(SmartArtBackground background)
    {
        EffectiveShapeFormat area = FormatResolver.Resolve(FormatQuery.Of(background.Area));
        return area with { Line = FormatResolver.Resolve(FormatQuery.Of(background.Whole)).Line };
    }

    private static SmartArtEffectiveFormat Compute(SmartArtPoint point)
    {
        SmartArtDiagram diagram = point.FindAncestor<SmartArtDiagram>()
            ?? throw new System.InvalidOperationException("The shape of the point " + point.ModelId + " was removed from its diagram.");
        SmartArtPoint data = SmartArtShapePoints.NodeOf(diagram.Data, point) ?? point;
        bool primary = ReferenceEquals(SmartArtShapePoints.Primary(diagram, data, SmartArtShapePoints.OfNode(diagram.Data, data)), point);
        var sources = SmartArtStyleSources.Of(diagram);
        return new SmartArtEffectiveFormat(
            SmartArtShapeStyleResolver.Resolve(sources, point, primary ? data : null),
            SmartArtTextStyleResolver.Resolve(diagram, sources, data, point, FittedSize(diagram, point)));
    }

    // The size that PowerPoint or the layout engine wrote into a drawing that is current.
    internal static Length? FittedSize(SmartArtDiagram diagram, SmartArtPoint point)
    {
        if (diagram.DrawingState == SmartArtDrawingState.Fresh && diagram.Drawing is { } drawing)
        {
            foreach (SmartArtDrawingShape shape in drawing.FindShapes([point.ModelId]))
            {
                if (shape.Text is { Paragraphs.Count: > 0 } text && text.Paragraphs[0].Items is [Run run, ..] && run.Properties.Size is { } size)
                {
                    return size;
                }
            }
        }

        return null;
    }
}
