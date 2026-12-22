// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx.Vml;
using PowerSharp.Objects;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Objects;

/// <summary>
/// The form of embedded objects for consumers of PowerPoint 2007 (spec 15 section 5.2, SR-MED-025): a choice that requires <c>v</c>, whose <c>p:oleObj@spid</c> names a shape in the VML drawing part of the slide.
/// The choice and the part stay as they were read, and the shape follows the frame of the object.
/// </summary>
internal sealed class OleVmlForm
{
    private readonly OpcPart _page;
    private readonly Func<PartName, OpcPart?> _getPart;

    /// <summary>Initializes the form for the objects of one page.</summary>
    /// <param name="page">The part of the page that was read.</param>
    /// <param name="getPart">Gives a part of the package that was read.</param>
    public OleVmlForm(OpcPart page, Func<PartName, OpcPart?> getPart)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(getPart);
        _page = page;
        _getPart = getPart;
    }

    /// <summary>Gets the VML shape that the choice of an object names.</summary>
    /// <param name="graphicData">The <c>a:graphicData</c> of the object.</param>
    /// <returns>The identifier, or <see langword="null"/> when it names none.</returns>
    public static string? GetShapeId(XElement graphicData)
    {
        ArgumentNullException.ThrowIfNull(graphicData);
        return graphicData.Descendants(XName.Get("oleObj", PptxNames.PresentationMl)).Select(static element => element.Attribute("spid")?.Value).FirstOrDefault(static id => id is { Length: > 0 });
    }

    /// <summary>Moves the VML shapes of objects that were moved.</summary>
    /// <param name="scope">The operation.</param>
    /// <param name="moved">The objects, with the identifiers of their shapes.</param>
    /// <param name="parts">The parts of the save.</param>
    public void MoveShapes(OperationScope scope, IReadOnlyList<(OleObjectFrame Frame, string ShapeId)> moved, ClonedParts parts)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(moved);
        ArgumentNullException.ThrowIfNull(parts);
        if (moved.Count == 0)
        {
            return;
        }

        foreach (Relationship relationship in _page.Relationships.Where(static item =>
            string.Equals(StrictNameTranslator.TranslateRelationshipType(item.Type), TransitionalOnlyContent.VmlDrawingRelationshipType, StringComparison.Ordinal)))
        {
            if (relationship.ResolvedTarget is not { } name || _getPart(name) is not { } part)
            {
                continue;
            }

            using Stream content = part.OpenRead();
            using var bytes = new MemoryStream();
            content.CopyTo(bytes);
            var drawing = new VmlDrawingPart(scope, name.Value, bytes.ToArray());
            foreach ((OleObjectFrame frame, string shapeId) in moved)
            {
                _ = drawing.TrySetFrame(shapeId, ShapeBounds.GetFrame(frame.GetLocalToSlideTransform()));
            }

            if (drawing.IsChanged)
            {
                _ = parts.SetContent(name, drawing.ToArray());
            }
        }
    }
}