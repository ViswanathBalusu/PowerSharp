// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.AgentInterface;
using PowerSharp.Transitions;

namespace PowerSharp.Diffing;

/// <summary>Compares what two matched pages declare themselves: the name, the background, and for slides the layout, whether they are hidden and the transition.</summary>
internal sealed class PageDetector : IChangeDetector<SlideBase>
{
    public void Detect(SlideBase before, SlideBase after, DiffOptions options, ICollection<DiffChange> changes)
    {
        DiffElementKind kind = after.Kind switch
        {
            PageKind.Master => DiffElementKind.Master,
            PageKind.Layout => DiffElementKind.Layout,
            _ => DiffElementKind.Slide,
        };
        var sink = new ChangeSink(changes, kind, ElementRef.Of(before), ElementRef.Of(after));
        sink.Content("name", before.Name, after.Name, options);
        if (before is Slide was && after is Slide now)
        {
            sink.Text("layout", was.Layout?.Name, now.Layout?.Name);
            sink.Flag("hidden", was.Hidden, now.Hidden);
            SlideTransition? from = was.Transition;
            SlideTransition? to = now.Transition;
            sink.Text("transition.kind", from?.Kind.ToString(), to?.Kind.ToString());
            sink.Text("transition.duration", from?.Duration?.ToString("c"), to?.Duration?.ToString("c"));
            sink.Text("transition.advanceAfter", from?.AdvanceAfter?.ToString("c"), to?.AdvanceAfter?.ToString("c"));
        }

        if (options.IncludeFormatting)
        {
            Formatting.SlideBackground old = before.Background;
            Formatting.SlideBackground young = after.Background;
            sink.Add(
                !Equals(old.Properties, young.Properties) || !Equals(old.StyleReference, young.StyleReference),
                "background",
                Describe(old),
                Describe(young));
        }
    }

    private static string? Describe(Formatting.SlideBackground background)
    {
        return background.StyleReference is { } style ? "style " + style.Index.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + style.Color : ShapeDetector.Describe(background.Properties?.Fill);
    }
}
