// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp;

/// <summary>
/// What <see cref="Presentation.GetExternalResources"/> cannot see in one presentation (spec 05 FR-DIA-244): reasons why an empty list, or a short one, does not prove that
/// the deck has no external target. <see cref="Presentation.ExternalResourceGaps"/> reports them; <see cref="None"/> means that the list is complete for what the model knows.
/// </summary>
/// <remarks>
/// A gap is a fact about this presentation and the reader that made it, not about the library: a presentation that was built through the API has none of the content that
/// causes one.
/// </remarks>
[Flags]
public enum ExternalResourceGaps
{
    /// <summary>The list holds every external target that the model records.</summary>
    None = 0,

    /// <summary>
    /// A payload that the model keeps as it was read (an extension, an element it does not map) names a relationship by its identifier. The model records the place of the
    /// identifier in the payload but not where the relationship leads, so a link inside the payload (a hyperlink or a picture of an extension, the bullet picture of a paragraph)
    /// is not listed.
    /// </summary>
    PreservedPayloadRelationships = 1,

    /// <summary>
    /// The reader that made the presentation met an external relationship that it kept without recording the target in the model, such as the link of a linked SVG picture or an
    /// external relationship of a part that it copies as it is, and did not hand it to the preserved content of the presentation. The reader reports it with
    /// <c>Presentation.NoteExternalResourceGap</c>.
    /// </summary>
    UnrecordedExternalRelationships = 2,
}
