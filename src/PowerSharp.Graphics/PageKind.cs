// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics;

/// <summary>The kind of page a <see cref="DisplayList"/> draws (IR-DLS-005).</summary>
/// <remarks>The numeric values are stable; they are written by the debug and binary encodings of the display list.</remarks>
public enum PageKind
{
    /// <summary>A slide of the presentation.</summary>
    Slide = 0,

    /// <summary>The notes page of a slide.</summary>
    NotesPage = 1,

    /// <summary>A handout page that shows several slides.</summary>
    HandoutPage = 2,

    /// <summary>A thumbnail of a single shape or group, sized to the shape rather than to the slide.</summary>
    ShapeThumbnail = 3,

    /// <summary>Any other page, for example a contact sheet or content drawn outside a presentation.</summary>
    Other = 4,
}
