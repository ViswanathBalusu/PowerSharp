// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>The placeholders of the notes master that a generated notes page shows (FR-SCN-281, FR-SCN-282, SR-SCN-005, SR-SCN-008).</summary>
/// <remarks>
/// As measured in PowerPoint, the notes page of a slide with a notes slide shows the items of the notes slide and none of the master, whatever <c>p:hf</c> says.
/// Without a notes slide the page has the items that <c>p:hf</c> enables, an absent attribute enabling its item, and only the page number when
/// <c>p:hf</c> is absent.
/// </remarks>
internal static class NotesHeaderFooter
{
    /// <summary>Tells whether a placeholder of the notes master is on the page of a slide without notes. Its body is not: the notes are empty.</summary>
    internal static bool IsPlaceholderDrawn(PlaceholderType type, HeaderFooterFlags? flags)
    {
        return type switch
        {
            PlaceholderType.SlideImage => true,
            PlaceholderType.Header => flags is { Header: true },
            PlaceholderType.Footer => flags is { Footer: true },
            PlaceholderType.DateTime => flags is { DateTime: true },
            PlaceholderType.SlideNumber => flags?.SlideNumber != false,
            _ => false,
        };
    }
}
