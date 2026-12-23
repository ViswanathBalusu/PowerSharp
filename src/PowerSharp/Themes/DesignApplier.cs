// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats;
using PowerSharp.Themes;

namespace PowerSharp.Themes;

/// <summary>The options of <see cref="Presentation.ApplyDesign"/>.</summary>
public sealed record ApplyDesignOptions
{
    /// <summary>
    /// Gets a value indicating whether the deck takes the slide size of the template, with its content scaled so that it fits
    /// (<see cref="SlideSizeScaling.EnsureFit"/>).
    /// </summary>
    public bool UseTemplateSlideSize { get; init; }
}

/// <summary>Applies the design of another presentation (spec 08 section 6.7, T08.06.05).</summary>
internal static class DesignApplier
{
    internal static void Apply(Presentation presentation, Presentation template, ApplyDesignOptions options)
    {
        // The imports of the masters have transactions of their own; this one holds them all, so that undo takes the design back as one step.
        using var transaction = ImportTransaction.Begin(presentation);
        using (var mutation = MutationScope.Begin(presentation.VersionStamp))
        {
            presentation.VersionStamp.BeginBatch();
            try
            {
                if (options.UseTemplateSlideSize)
                {
                    presentation.SetSlideSize(template.SlideSize, SlideSizeScaling.EnsureFit);
                }

                SlideMaster[] old = [.. presentation.Masters];
                var imported = new List<SlideMaster>();
                foreach (SlideMaster master in template.Masters)
                {
                    imported.Add(presentation.Masters.AddClone(master));
                }

                SlideLayout[] layouts = [.. imported.SelectMany(static master => master.Layouts)];
                foreach (Slide slide in presentation.Slides)
                {
                    slide.ApplyLayout(Pick(layouts, slide.Layout));
                }

                foreach (SlideMaster master in old)
                {
                    if (!master.Preserve && !imported.Contains(master) && !master.Layouts.Any(static layout => layout.DependentSlides.Count > 0))
                    {
                        presentation.Masters.Remove(master);
                    }
                }
            }
            finally
            {
                presentation.VersionStamp.EndBatch(presentation, changed: false);
            }
        }

        transaction.Commit();
    }

    // The same type and name, else the same type, else the first layout.
    private static SlideLayout Pick(SlideLayout[] layouts, SlideLayout? current)
    {
        if (current is null)
        {
            return layouts[0];
        }

        return layouts.FirstOrDefault(layout => layout.LayoutType == current.LayoutType && string.Equals(layout.Name, current.Name, StringComparison.Ordinal))
            ?? layouts.FirstOrDefault(layout => layout.LayoutType == current.LayoutType)
            ?? layouts[0];
    }
}
