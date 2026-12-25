// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

// The Figure tags of RR-MED-016. Media, OLE objects, 3D models, ink and zooms are shapes without text, so StructureTagger gives each a Figure with its
// alternative text; this is for what is drawn outside the shape tree, the ActiveX controls of a slide.
internal static class ObjectStructureTagger
{
    // Opens the tag; the emission scope of the caller closes it.
    internal static void Open(ElementContext element, string? description)
    {
        if (element.Page.Options.Structure == StructureMode.Tagged)
        {
            var tag = new StructureTag(StructureRole.Figure, alternateText: string.IsNullOrWhiteSpace(description) ? null : description);
            element.Builder.BeginTag(element.Builder.AddTag(tag));
        }
    }
}
