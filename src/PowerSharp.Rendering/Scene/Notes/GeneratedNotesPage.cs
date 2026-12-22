// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Defaults;

namespace PowerSharp.Rendering.Scene;

/// <summary>The notes page of a slide without a notes slide, made from the notes master (FR-SCN-281).</summary>
internal static class GeneratedNotesPage
{
    /// <summary>
    /// Gets the page that a notes page is drawn from: the notes slide, else the notes master, else the default notes master, which is not added to the presentation
    /// because a session changes nothing.
    /// </summary>
    internal static SlideBase FindSource(Slide slide, Presentation presentation)
    {
        return slide.Notes is { } notes ? notes : presentation.NotesMaster ?? DefaultTemplate.CreateNotesMaster(presentation);
    }

    /// <summary>Draws the graphics of the master as repeated content and then its placeholders; the filter of the page keeps those that are shown.</summary>
    internal static void Compose(NotesMaster master, PageBuildState page, Action<SlideBase?, PageBuildState> emitInherited, ShapeTreeWalker walker)
    {
        emitInherited(master, page);
        walker.Walk(master.Shapes.Shapes.Where(static shape => shape.Placeholder is not null), page, skipPlaceholders: false);
    }
}
