// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering;

/// <summary>The kinds of page that a <see cref="RenderSession"/> knows (spec 24 section 3.3).</summary>
public enum ScenePageKind
{
    /// <summary>A slide with the content of its layout and master.</summary>
    Slide = 0,

    /// <summary>The notes page of a slide.</summary>
    NotesPage = 1,

    /// <summary>A handout page that shows several slides.</summary>
    HandoutPage = 2,

    /// <summary>A slide layout on its own.</summary>
    Layout = 3,

    /// <summary>A slide master on its own.</summary>
    Master = 4,

    /// <summary>The notes master on its own.</summary>
    NotesMaster = 5,

    /// <summary>The handout master on its own.</summary>
    HandoutMaster = 6,

    /// <summary>A single shape or group, on a page of its size.</summary>
    ShapeImage = 7,
}
