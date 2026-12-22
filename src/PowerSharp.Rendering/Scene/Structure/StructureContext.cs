// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>What the structure of a page is decided from (spec 24 section 6.17).</summary>
internal static class StructureContext
{
    /// <summary>Gets the title of the structure element of a page: the slide title on one line, else "Slide N" (FR-SCN-403); that of a handout page is "Handout N".</summary>
    internal static string PageTitle(PageBuildRequest request)
    {
        if (request.Page.Kind == ScenePageKind.HandoutPage)
        {
            return FormattableString.Invariant($"Handout {request.Page.Index + 1}");
        }

        SlideBase source = request.Slide ?? request.Source;
        if (GetTitle(source) is { } title)
        {
            return title;
        }

        int number = source is Slide slide ? slide.Number : request.Page.Index + 1;
        return FormattableString.Invariant($"Slide {number}");
    }

    /// <summary>Gets the title of a slide on one line, or <see langword="null"/>.</summary>
    internal static string? GetTitle(SlideBase source)
    {
        return source.GetTitle() is { } title && !string.IsNullOrWhiteSpace(title) ? title.ReplaceLineEndings(" ").Replace('\v', ' ') : null;
    }

    /// <summary>
    /// Tells whether a shape is a part of no structure element of its own: it belongs to the layout or master of the page, which is drawn inside an artifact
    /// (FR-SCN-405), it is an artifact or a part of one, or a group around it is one figure (FR-SCN-407).
    /// </summary>
    internal static bool IsInherited(Shape shape, PageBuildState page)
    {
        return IsInArtifact(shape, page) || IsInFigure(shape) || FigureTagger.GetArtifact(shape) is not null;
    }

    /// <summary>Tells whether an artifact is open around a shape: that of the layout or master, or that of a decorative group.</summary>
    internal static bool IsInArtifact(Shape shape, PageBuildState page)
    {
        if (shape.FindAncestor<SlideBase>() is { } owner && !ReferenceEquals(owner, page.Request.Source))
        {
            return true;
        }

        // A generated notes page is drawn from the notes master itself; its graphics are repeated content all the same.
        if (page.Request is { Page.Kind: ScenePageKind.NotesPage, Source: NotesMaster } && shape.Placeholder is null)
        {
            return true;
        }

        for (GroupShape? group = shape.FindAncestor<GroupShape>(); group is not null; group = group.FindAncestor<GroupShape>())
        {
            if (group.IsDecorative && !IsInFigure(group))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Tells whether a group around a shape is a figure.</summary>
    internal static bool IsInFigure(Shape shape)
    {
        for (GroupShape? group = shape.FindAncestor<GroupShape>(); group is not null; group = group.FindAncestor<GroupShape>())
        {
            if (!group.IsDecorative && FigureTagger.HasDescription(group))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>What the parts of an element do for the structure of the page.</summary>
internal enum ElementStructure
{
    /// <summary>Nothing: the page has no structure, or the element is an artifact.</summary>
    None,

    /// <summary>One structure element holds everything that is drawn.</summary>
    Whole,

    /// <summary>The paragraphs or the cells open elements of their own; everything else is an artifact.</summary>
    Blocks,
}
