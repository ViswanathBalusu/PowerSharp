// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>What <see cref="SectionCollection.Remove"/> does with the slides of the section it removes (spec 07 section 3.4, FR-DOM-144, FR-DOM-145).</summary>
public enum SectionRemoval
{
    /// <summary>
    /// The slides stay in the presentation and join the previous section, or the next one when the removed section is the first.
    /// Removing the last remaining section leaves the presentation without sections.
    /// </summary>
    KeepSlides = 0,

    /// <summary>The slides are deleted with the slide-removal cascade (spec 07 section 6.6, FR-DOM-024).</summary>
    DeleteSlides = 1,
}
