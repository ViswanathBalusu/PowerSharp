// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.SmartArt;
using PowerSharp.Themes;

namespace PowerSharp;

// The layout a slide is based on and its notes slide (spec 07 sections 3.4 and 4.4, T07.11.01).
public sealed partial class Slide
{
    private SlideLayout? _layout;
    private NotesSlide? _notes;

    /// <summary>
    /// Gets the layout the slide is based on (FR-DOM-020), or <see langword="null"/> when it has none, which only a slide whose file names no usable layout has. The layout
    /// belongs to its master; the slide only refers to it.
    /// </summary>
    public SlideLayout? Layout
    {
        get => _layout;
        internal set
        {
            if (ReferenceEquals(_layout, value))
            {
                return;
            }

            SlideLayout? old = _layout;
            FontScheme? fonts = SmartArtThemeFonts.FontsOf(old);
            ModelProperty.WillSet(this, ref _layout);
            _layout = value;
            if (Positions is not null)
            {
                DependentsIndex.Add(this, value);
            }

            // A slide gets its first layout from the reader, when its shapes are there already: their drawings are those of that layout.
            if (old is not null && ThemeOverride?.Fonts is null)
            {
                SmartArtThemeFonts.OnReplaced(this, fonts, SmartArtThemeFonts.FontsOf(value));
            }

            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>Gets the notes slide of the slide (FR-DOM-060), or <see langword="null"/> when the slide has no notes.</summary>
    public NotesSlide? Notes
    {
        get => _notes;
        internal set => _ = SetChild(ref _notes, value);
    }

    /// <summary>
    /// Gets the notes slide, creating it from the notes master when the slide has none, and the default notes master first when the presentation has none (FR-DOM-061).
    /// The notes slide has a slide image, an empty body and the header, date, footer and slide-number items that the <c>p:hf</c> flags of the notes master ask for;
    /// without flags it has the slide number only, as in PowerPoint. The call is one change.
    /// </summary>
    /// <returns>The notes slide.</returns>
    /// <exception cref="InvalidOperationException">The slide has no notes and is not one of the slides of the presentation.</exception>
    public NotesSlide EnsureNotes()
    {
        if (_notes is { } existing)
        {
            return existing;
        }

        if (Index < 0)
        {
            throw new InvalidOperationException("Cannot add notes to " + DiagnosticName + ": it is not one of the slides of the presentation.");
        }

        PresentationVersion stamp = HomePresentation.VersionStamp;
        using var mutation = MutationScope.Begin(stamp);
        NotesSlide? created = null;
        stamp.BeginBatch();
        try
        {
            created = NotesFactory.Create(this);
        }
        finally
        {
            stamp.EndBatch(ChangeKind.Insert, this, created, -1, null);
        }

        return created;
    }

    /// <summary>Deletes the notes slide; the slide and the notes master stay as they are (FR-DOM-063). Nothing happens when the slide has no notes.</summary>
    public void RemoveNotes()
    {
        Notes = null;
    }
}
