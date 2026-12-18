// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.AgentInterface;

/// <summary>The kind of the scope that starts an element ref (spec 38 section 4.1, production <c>scope</c>).</summary>
/// <remarks>The values are stable: new kinds are only ever appended.</remarks>
public enum RefScopeKind
{
    /// <summary>The whole presentation: <c>deck</c>. The default value.</summary>
    Deck = 0,

    /// <summary>A slide by its <c>p:sldId@id</c>: <c>slide:257</c>.</summary>
    Slide = 1,

    /// <summary>A slide layout by its id: <c>layout:2147483649</c>.</summary>
    Layout = 2,

    /// <summary>A slide master by its id: <c>master:2147483648</c>.</summary>
    Master = 3,

    /// <summary>The notes slide of a slide, by the slide id: <c>notes:257</c>.</summary>
    Notes = 4,

    /// <summary>The notes master: <c>notesMaster</c>.</summary>
    NotesMaster = 5,

    /// <summary>The handout master: <c>handoutMaster</c>.</summary>
    HandoutMaster = 6,

    /// <summary>A section by its id: <c>section:3</c>.</summary>
    Section = 7,

    /// <summary>An image of the presentation by the lowercase hexadecimal prefix of its content hash: <c>image:1a2b3c4d</c>.</summary>
    Image = 8,

    /// <summary>A theme by its name: <c>theme:Office</c>.</summary>
    Theme = 9,
}
