// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Diffing;

/// <summary>The parts of a deck that a diff compares (spec 40 FR-ENH-010). Combine the members with <c>|</c>.</summary>
[Flags]
public enum DiffScopes
{
    /// <summary>No scope. It is not a valid selection for <see cref="DiffOptions.Scopes"/>.</summary>
    None = 0,

    /// <summary>
    /// The slides, their shapes, text, tables, charts and sections. Sections have no scope of their own; they follow the slide order.
    /// </summary>
    Slides = 1,

    /// <summary>The slide masters and slide layouts with their shapes.</summary>
    MastersAndLayouts = 2,

    /// <summary>The themes.</summary>
    Theme = 4,

    /// <summary>The document properties.</summary>
    Properties = 8,

    /// <summary>The speaker notes.</summary>
    Notes = 16,

    /// <summary>The comments.</summary>
    Comments = 32,

    /// <summary>The media: embedded images, audio and video, compared by content hash.</summary>
    Media = 64,

    /// <summary>Every scope.</summary>
    All = Slides | MastersAndLayouts | Theme | Properties | Notes | Comments | Media,
}
