// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Export.Web.Visual;

namespace PowerSharp.Export.Web.Semantic;

// FR-WEB-029: each link of a slide has one tab stop. The semantic layer writes the links of the shapes that it describes, so the areas over the picture
// of the slide that repeat them are for the pointer only. Links that the layer does not have, such as those of the master, keep their tab stop.
internal static class FocusOrderPolicy
{
    private static readonly HashSet<string> s_none = [];

    public static IReadOnlySet<string> GetDescribedShapes(SemanticPage content, bool isDescribed)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (!isDescribed)
        {
            return s_none;
        }

        var shapes = content.Blocks.Select(static block => block.Shape).ToHashSet(StringComparer.Ordinal);
        if (content.Title is not null)
        {
            _ = shapes.Add(content.Title);
        }

        return shapes;
    }

    public static bool IsCopy(LinkOverlay overlay, IReadOnlySet<string> described)
    {
        ArgumentNullException.ThrowIfNull(described);
        return overlay.Shape is { } shape && described.Contains(shape);
    }
}
