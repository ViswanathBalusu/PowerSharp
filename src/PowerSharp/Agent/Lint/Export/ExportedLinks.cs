// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;

namespace PowerSharp.AgentInterface.Lint.Export;

// The links of the slides that are exported, with their layouts and masters.
internal static class ExportedLinks
{
    public static IEnumerable<(HyperlinkUse Use, ElementRef Ref)> Read(LintContext context, ExportLintSettings settings)
    {
        Slide[] slides = [.. settings.ExportedSlides(context.Presentation)];
        SlideBase[] pages = [.. slides, .. slides.Select(static slide => slide.Layout).OfType<SlideLayout>().Distinct(), .. slides.Select(static slide => slide.Layout?.Master).OfType<SlideMaster>().Distinct()];
        foreach (HyperlinkUse use in HyperlinkQuery.ReadPages(context.Presentation, pages))
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (ElementRef.TryOf(use.Container, out ElementRef? reference))
            {
                yield return (use, reference);
            }
        }
    }

    public static SetHyperlinkOperation Remove(HyperlinkUse use, ElementRef reference)
    {
        return new SetHyperlinkOperation { Target = reference.ToString(), Event = use.Trigger == HyperlinkTrigger.Click ? HyperlinkEvent.Click : HyperlinkEvent.Hover, Link = null };
    }
}
