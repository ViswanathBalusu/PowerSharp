// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Diagnostics;
using PowerSharp.Objects.Vml;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Objects;

/// <content>Conversion (spec 15 section 6.9).</content>
public sealed partial class LegacyDiagramFrame
{
    /// <summary>
    /// Replaces the frame by a group of the shapes of the diagram, at the same place among the shapes and with the text kept (FR-MED-152). The group takes the name and the alternative text of the frame.
    /// VML outside the subset of spec 15 section 6.9 is left out, which is reported with PS1507.
    /// </summary>
    /// <returns>The group.</returns>
    /// <exception cref="InvalidOperationException">The frame is not on a page, or nothing of the diagram can be converted; nothing changes then.</exception>
    /// <remarks>Converts the VML shapes (ECMA-376 Part 4) to DrawingML shapes.</remarks>
    public GroupShape ConvertToGroup()
    {
        ShapeCollection shapes = ParentCollection ?? throw new InvalidOperationException("Only a diagram on a page can be converted.");
        Rect2D frame = Transform is { Offset: { } offset, Extent: { } extent } ? new Rect2D(offset, extent) : default;
        Presentation? presentation = Presentation;
        int index = shapes.IndexOf(this);
        var group = new GroupShape();
        shapes.Insert(index, group);
        var converter = VmlToDrawingMl.Convert(_diagram, _shapeTypes, group, frame);
        if (converter.IsIncomplete || group.Shapes.Count == 0)
        {
            presentation?.EditDiagnostics?.Report(DiagnosticDescriptors.LegacyDiagramCouldNotBeConverted, elementRef: HyperlinkQuery.FormatRef(this));
        }

        if (group.Shapes.Count == 0)
        {
            _ = shapes.Remove(group);
            throw new InvalidOperationException("Nothing of the diagram can be converted to shapes.");
        }

        string name = Name;
        string? altText = AltText;
        _ = shapes.Remove(this);
        group.Name = name;
        group.AltText = altText;
        return group;
    }

    // The group that rendering draws, attached where the frame is and not added to the page, so that the presentation does not change (FR-MED-154).
    internal (GroupShape? Group, bool IsIncomplete) BuildPreviewGroup()
    {
        Rect2D frame = Transform is { Offset: { } offset, Extent: { } extent } ? new Rect2D(offset, extent) : default;
        var group = new GroupShape();
        var converter = VmlToDrawingMl.Convert(_diagram, _shapeTypes, group, frame);
        if (group.Shapes.Count == 0 || Parent is not { } parent)
        {
            return (null, true);
        }

        group.AttachTo(parent);
        return (group, converter.IsIncomplete);
    }
}
