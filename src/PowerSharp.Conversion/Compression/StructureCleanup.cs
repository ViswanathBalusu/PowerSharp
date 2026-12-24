// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;

namespace PowerSharp.Conversion;

/// <summary>Removes masters, layouts, images and media that nothing uses (spec 34 section 4.4, FR-LOW-061, FR-LOW-067).</summary>
internal static class StructureCleanup
{
    /// <summary>Removes unused masters (FR-DOM-046).</summary>
    public static int RemoveMasters(Presentation presentation, bool ignorePreserve)
    {
        return presentation.Masters.RemoveUnused(ignorePreserve);
    }

    /// <summary>Removes the unused layouts of every master (FR-DOM-045).</summary>
    public static int RemoveLayouts(Presentation presentation)
    {
        return presentation.Masters.Sum(static master => master.Layouts.RemoveUnused());
    }

    /// <summary>
    /// Removes images and media that nothing uses. The data of an embedded object belongs to its frame and goes with it, so there is none without a use.
    /// </summary>
    public static int RemoveMedia(Presentation presentation)
    {
        return presentation.Images.RemoveUnused() + presentation.Media.RemoveUnused();
    }

    /// <summary>Gets the bytes of the images and media of a presentation.</summary>
    public static long MediaBytes(Presentation presentation)
    {
        return ImageBytes(presentation) + presentation.Media.Sum(static asset => asset.Length);
    }

    /// <summary>Gets the bytes of the images of a presentation.</summary>
    public static long ImageBytes(Presentation presentation)
    {
        return presentation.Images.Sum(static image => image.ByteLength);
    }
}
