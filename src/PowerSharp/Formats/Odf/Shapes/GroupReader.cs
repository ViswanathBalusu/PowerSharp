// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf.Shapes;

/// <summary>Reads <c>draw:g</c> (FR-ODP-123).</summary>
internal static class GroupReader
{
    /// <summary>Reads the group.</summary>
    /// <param name="reader">The reader, on the start tag. It ends on the node after the element.</param>
    /// <param name="page">The page.</param>
    /// <param name="drawing">The reader of drawing elements.</param>
    /// <param name="items">Receives the group. One that nests too deep is preserved with the page (PS0911).</param>
    public static void Read(XmlReader reader, OdfPageContext page, OdfDrawingReader drawing, List<OdfDrawingItem> items)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(drawing);
        ArgumentNullException.ThrowIfNull(items);
        OdfPartContext part = page.Part;
        if (page.GroupDepth >= part.Scope.Limits.MaxGroupDepth)
        {
            part.Scope.Diagnostics.Report(DiagnosticDescriptors.GroupNestingDeeperThanMaxGroupDepth, part.Locate(reader), deduplicationKey: "odf.group.depth");
            part.Capture.CaptureElement(reader, page.Extras, PreservedAnchor.PartLevel);
            return;
        }

        OdfShapeAttributes attributes = ShapeCommonReader.Read(reader, page);
        var group = new GroupShape();
        ShapeCommonReader.Apply(reader, group, attributes, page, position: false);
        var children = new List<OdfDrawingItem>();
        page.GroupDepth++;
        drawing.ReadChildren(reader, group, attributes, page, child => drawing.TryRead(child, page, children));
        page.GroupDepth--;
        OdfDrawingItem.SortByZIndex(children);
        foreach (OdfDrawingItem child in children)
        {
            group.Shapes.AttachLast(child.Shape);
        }

        if (children.Count > 0)
        {
            // The children are where the page has them, so the space of the group is that of the page.
            Rect2D union = ShapeTree.GetUnion(group.Shapes);
            if (union.X.IsCoordinate && union.Y.IsCoordinate && union.Width.IsCoordinate && union.Height.IsCoordinate)
            {
                group.DeclaredGroupTransform = new DeclaredGroupTransform(union.Location, union.Size, union.Location, union.Size, null, null, null);
            }
            else
            {
                OdfValueSupport.ReportInvalid(part.Scope, "svg:x", attributes.Location);
            }
        }

        items.Add(OdfDrawingReader.CreateItem(group, attributes));
    }
}
