// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Defaults;

namespace PowerSharp;

// The lifecycle of the notes master and the handout master (spec 07 sections 3.4 and 4.4, T07.11.03, FR-DOM-065, FR-DOM-066).
public sealed partial class Presentation
{
    /// <summary>
    /// Gets the notes master, creating the default one when the presentation has none: a slide image, the body and the header, date, footer and slide-number placeholders,
    /// with a theme of its own (spec 07 section 6.12, FR-DOM-065). Creating it is one change.
    /// </summary>
    /// <returns>The notes master of the presentation.</returns>
    public NotesMaster EnsureNotesMaster()
    {
        return DefaultTemplate.EnsureNotesMaster(this);
    }

    /// <summary>
    /// Gets the handout master, creating the default one when the presentation has none: the header, date, footer and slide-number placeholders, with a theme of its own
    /// (spec 07 section 6.12, FR-DOM-065). Creating it is one change.
    /// </summary>
    /// <returns>The handout master of the presentation.</returns>
    public HandoutMaster EnsureHandoutMaster()
    {
        return DefaultTemplate.EnsureHandoutMaster(this);
    }

    /// <summary>Removes the notes master; nothing happens when there is none (FR-DOM-066).</summary>
    /// <exception cref="InvalidOperationException">A slide has a notes slide, which needs the notes master (INV-DOM-4).</exception>
    public void RemoveNotesMaster()
    {
        if (NotesMaster is null)
        {
            return;
        }

        if (Slides.FirstOrDefault(static slide => slide.Notes is not null) is { } slide)
        {
            throw new InvalidOperationException("Cannot remove the notes master while " + slide.DiagnosticName + " has notes. Remove the notes slides first.");
        }

        _ = SetNotesMaster(null);
    }

    /// <summary>Removes the handout master; nothing happens when there is none (FR-DOM-066).</summary>
    public void RemoveHandoutMaster()
    {
        _ = SetHandoutMaster(null);
    }
}
