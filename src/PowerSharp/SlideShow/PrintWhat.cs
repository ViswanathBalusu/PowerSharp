// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// What the editor prints (<c>p:prnPr@prnWhat</c>, <c>ST_PrintWhat</c> of ECMA-376 part 1 section 19.7, spec 07 FR-DOM-266,
/// SR-DOM-102). The members map one to one to the schema tokens; the default is <see cref="Slides"/>.
/// </summary>
public enum PrintWhat
{
    /// <summary>One slide per page (<c>slides</c>).</summary>
    Slides = 0,

    /// <summary>Handouts with one slide per page (<c>handouts1</c>).</summary>
    Handouts1 = 1,

    /// <summary>Handouts with two slides per page (<c>handouts2</c>).</summary>
    Handouts2 = 2,

    /// <summary>Handouts with three slides per page (<c>handouts3</c>).</summary>
    Handouts3 = 3,

    /// <summary>Handouts with four slides per page (<c>handouts4</c>).</summary>
    Handouts4 = 4,

    /// <summary>Handouts with six slides per page (<c>handouts6</c>).</summary>
    Handouts6 = 5,

    /// <summary>Handouts with nine slides per page (<c>handouts9</c>).</summary>
    Handouts9 = 6,

    /// <summary>Notes pages (<c>notes</c>).</summary>
    Notes = 7,

    /// <summary>The outline (<c>outline</c>).</summary>
    Outline = 8,
}
