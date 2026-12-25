// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// What a save writes as the drawing of a SmartArt diagram, the shapes that programs without a layout engine show (spec 18 section 6.9, FR-SMA-208). PowerPoint lays a diagram out itself when it opens the file. A diagram
/// without edits keeps the drawing of its file, except with <see cref="Omit"/>.
/// </summary>
public enum SmartArtSavePolicy
{
    /// <summary>A new drawing of <see cref="LayoutServices.SmartArt"/> where the old one is out of date or there is none. Without the service the drawing is left out, and PS1806 tells how many are.</summary>
    Regenerate,

    /// <summary>The old drawing, also when it is out of date. A diagram that has none is saved without one, which PS1806 counts.</summary>
    KeepStale,

    /// <summary>No drawing for any diagram, which PS1806 counts.</summary>
    Omit,
}
