// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Shapes;

namespace PowerSharp;

/// <summary>
/// Copies slides (spec 07 section 6.7, FR-DOM-280, FR-DOM-288, T07.14.01): <see cref="PageCloner"/> copies the pages, and this class adds what belongs to a slide as a whole, which are its identity, its
/// notes, its comments and its place.
/// </summary>
internal static class SlideCloner
{
    /// <summary>Creates the empty copy of a slide, with its own slide ID and creation ID.</summary>
    /// <param name="target">The presentation that receives the copy.</param>
    /// <param name="layout">The layout of the copy.</param>
    /// <returns>The copy, which is in no collection yet.</returns>
    public static Slide CreateEmpty(Presentation target, SlideLayout? layout)
    {
        var copy = new Slide(target);
        _ = target.PageIds.AssignNewId(copy);
        copy.CreationId = target.Ids.NewCreationId();
        copy.Layout = layout;
        return copy;
    }

    /// <summary>Copies the content and the notes of a slide into an empty one.</summary>
    /// <param name="source">The slide.</param>
    /// <param name="copy">The copy.</param>
    /// <param name="options">The options.</param>
    /// <param name="importer">The import into another presentation, or <see langword="null"/>.</param>
    public static void Fill(Slide source, Slide copy, CloneOptions options, ShapeImporter? importer)
    {
        PageCloner.Fill(source, copy, importer);
        if (options.IncludeNotes && source.Notes is { } notes)
        {
            _ = copy.HomePresentation.EnsureNotesMaster();
            copy.Notes = PageCloner.Clone(notes, importer);
        }
    }

    /// <summary>
    /// Binds the placeholders of a copy to a layout that is not that of the original. One without a counterpart declares the frame that it had, as PowerPoint does when it changes a layout.
    /// </summary>
    /// <param name="source">The slide.</param>
    /// <param name="copy">The copy, which has the same shapes.</param>
    public static void Bind(Slide source, Slide copy)
    {
        List<Shape> originals = [.. source.Shapes.Descendants()];
        List<Shape> clones = [.. copy.Shapes.Descendants()];
        foreach (Shape clone in copy.Shapes.Shapes)
        {
            ShapeImporter.BindPlaceholders(clone);
        }

        for (int i = 0; i < clones.Count; i++)
        {
            if (clones[i] is { Placeholder: not null, DeclaredTransform: null } shape && PlaceholderMatcher.Match(shape, copy.Layout).Parent is null)
            {
                ShapeFrame frame = originals[i].GetEffectiveFrame().Value;
                shape.DeclaredTransform = new DeclaredTransform(frame.Offset, frame.Extent, frame.Rotation, frame.FlipHorizontal, frame.FlipVertical);
            }
        }
    }

    /// <summary>Moves new slides into the section that the options name.</summary>
    /// <param name="slides">The slides, which follow each other in the presentation.</param>
    /// <param name="index">The position that was asked for.</param>
    /// <param name="options">The options.</param>
    public static void Place(IReadOnlyList<Slide> slides, int index, CloneOptions options)
    {
        if (options.TargetSection is not { } section || slides.Count == 0)
        {
            return;
        }

        // The position among the slides of the section, or its nearer end.
        int before = section.Slides.TakeWhile(slide => slide.Index < index).Count(slide => !slides.Contains(slide));
        slides[0].HomePresentation.Sections.MoveSlides(slides, section, before);
    }
}
