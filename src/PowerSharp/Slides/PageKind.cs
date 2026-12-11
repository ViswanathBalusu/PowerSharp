// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// The kind of a page of a presentation (spec 07 section 3.1, IR-DOM-001). Each kind is one sealed subclass of
/// <see cref="SlideBase"/>, and <see cref="SlideBase.Kind"/> reports it.
/// </summary>
/// <remarks>
/// The names and values are stable: they appear in diagnostics, in the JSON of agent views and in test expectations.
/// This is the document-model page kind; the page kinds of a display list are a different enumeration in the graphics
/// layer.
/// </remarks>
public enum PageKind
{
    /// <summary>A slide, <see cref="PowerSharp.Slide"/> (<c>p:sld</c>).</summary>
    Slide = 0,

    /// <summary>A slide layout, <see cref="SlideLayout"/> (<c>p:sldLayout</c>).</summary>
    Layout = 1,

    /// <summary>A slide master, <see cref="SlideMaster"/> (<c>p:sldMaster</c>).</summary>
    Master = 2,

    /// <summary>The notes page of a slide, <see cref="PowerSharp.NotesSlide"/> (<c>p:notes</c>).</summary>
    NotesSlide = 3,

    /// <summary>The notes master, <see cref="PowerSharp.NotesMaster"/> (<c>p:notesMaster</c>).</summary>
    NotesMaster = 4,

    /// <summary>The handout master, <see cref="PowerSharp.HandoutMaster"/> (<c>p:handoutMaster</c>).</summary>
    HandoutMaster = 5,
}
