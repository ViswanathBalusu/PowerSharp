// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Animation;
using PowerSharp.Rendering;

namespace PowerSharp.Export.Pdf.Layouts;

/// <summary>Gives a slide with animations a page for the state before the first click and one after each click (T27.19.06, FR-PDF-406).</summary>
/// <remarks>
/// The pages of a slide share its label, its outline entry and its named destination, which lead to the first of them. Only the last page has structure elements, links with a structure element, comments and
/// embedded files; in a tagged file the pages before it are artifacts, so that a reader hears a slide once.
/// </remarks>
internal static class BuildStepPages
{
    /// <summary>Puts the pages of the steps in the place of each slide.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="pages">The pages of an export of slides.</param>
    /// <returns>The pages; a slide without animations keeps its page.</returns>
    public static IReadOnlyList<PageRef> Expand(Presentation presentation, IReadOnlyList<PageRef> pages)
    {
        var timelines = new Dictionary<int, SlideTimeline>();
        var steps = new List<PageRef>(pages.Count);
        foreach (PageRef page in pages)
        {
            if (page.Kind != ScenePageKind.Slide)
            {
                steps.Add(page);
                continue;
            }

            if (!timelines.TryGetValue(page.Index, out SlideTimeline? timeline))
            {
                timeline = SlideTimeline.Compile(presentation.Slides[page.Index]);
                timelines.Add(page.Index, timeline);
            }

            if (!timeline.HasAnimations)
            {
                steps.Add(page);
                continue;
            }

            for (int step = 0; step <= timeline.ClickCount; step++)
            {
                steps.Add(page.AtStep(timeline, step));
            }
        }

        return steps;
    }
}
