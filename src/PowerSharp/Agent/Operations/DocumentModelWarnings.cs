// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp.AgentInterface.Operations.Slides;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The sections of a presentation before an operation that deletes or moves slides, to warn about those that hold other slides afterwards (FR-DOM-407). The other two kinds of dependent data warn on
/// their own, with the ref of the element: the model reports <c>PS0703</c> for each link that loses its slide and <c>PS0709</c> for each comment whose shape is gone, and the engine puts what the model
/// reports into the result of the operation.
/// </summary>
internal sealed class SectionSnapshot
{
    private const string SectionSlidesChanged = "PSA0726";
    private const int MaxListed = 20;

    private readonly List<(Section Section, Slide[] Slides)> _before;

    private SectionSnapshot(List<(Section Section, Slide[] Slides)> before)
    {
        _before = before;
    }

    /// <summary>Notes the slides of every section.</summary>
    /// <param name="context">The context.</param>
    /// <returns>The snapshot.</returns>
    public static SectionSnapshot Take(ApplyContext context)
    {
        return new SectionSnapshot([.. (context.Presentation.SectionsOrNull ?? (IEnumerable<Section>)[]).Select(static section => (section, section.Slides.ToArray()))]);
    }

    /// <summary>Reports each section that is still there and holds other slides than before.</summary>
    /// <param name="context">The context.</param>
    /// <param name="warn">Whether a warning is given too; <see langword="false"/> for an operation that was asked for the change.</param>
    public void Report(ApplyContext context, bool warn = true)
    {
        SectionCollection? sections = context.Presentation.SectionsOrNull;
        foreach ((Section section, Slide[] before) in _before)
        {
            if (sections is null || !sections.Contains(section))
            {
                continue;
            }

            Slide[] lost = [.. before.Except(section.Slides)];
            Slide[] gained = [.. section.Slides.Except(before)];
            if (lost.Length + gained.Length == 0)
            {
                continue;
            }

            string reference = SlideTargets.RefOf(section).ToString();
            string change = string.Join(" and ", ((string?[])[Describe("lost", lost), Describe("gained", gained)]).OfType<string>());
            context.ReportChanged(SlideTargets.RefOf(section));
            if (!warn)
            {
                continue;
            }

            context.ReportWarning(
                SectionSlidesChanged,
                string.Empty,
                PsaCodes.Format(SectionSlidesChanged, section.Slides.Count == 0 ? "The section is empty now." : null, ("section", reference), ("change", change)),
                reference);
        }
    }

    // A deleted slide has no ref any more, so its ID is given.
    private static string? Describe(string verb, Slide[] slides)
    {
        if (slides.Length == 0)
        {
            return null;
        }

        string listed = string.Join(", ", slides.Take(MaxListed).Select(static slide => "slide:" + slide.Id.ToString(CultureInfo.InvariantCulture)));
        return verb + " " + listed + (slides.Length > MaxListed ? " and " + (slides.Length - MaxListed).ToString(CultureInfo.InvariantCulture) + " more" : string.Empty);
    }
}
