// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;

namespace PowerSharp;

/// <summary>
/// What goes with a slide that leaves the presentation (spec 07 section 6.6, FR-DOM-024). Its notes and comments are part of it and leave with it, its section run is kept by the slide
/// collection, and the use of its images, media and embedded objects is counted from the slides that are left; this removes everything else that refers to it.
/// </summary>
internal static class SlideRemovalCascade
{
    /// <summary>Drops the references to a slide that was just detached. It runs on every way out of the collection.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="slide">The slide.</param>
    /// <returns>The links that jumped to the slide and now have no action, each with the ref of its container.</returns>
    internal static IReadOnlyList<HyperlinkUse> Run(Presentation presentation, Slide slide)
    {
        if (slide.CommentsOrNull is { Count: > 0 } comments)
        {
            foreach (Comment comment in comments.EnumerateDepthFirst().ToArray())
            {
                comment.Author.UnregisterComment(comment);
            }
        }

        return presentation.OnSlideRemoved(slide);
    }
}
