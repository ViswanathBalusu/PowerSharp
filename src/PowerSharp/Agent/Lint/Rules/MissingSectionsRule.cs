// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Sections;

namespace PowerSharp.AgentInterface.Lint.Rules;

// PSL0707: a long deck without sections. The fix starts one at each slide of a section header or title layout.
internal sealed class MissingSectionsRule : ILintRule
{
    private const int MaxName = 100;

    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL0707",
        LintRuleTarget.Deck,
        [new LintThreshold("maxSlides", 20, 1, 100_000, "The most slides a deck has without sections before it is reported.")]);

    public void Check(LintContext context)
    {
        Presentation presentation = context.Presentation;
        int count = presentation.Slides.Count;
        if (count <= context.GetThreshold("maxSlides") || presentation.SectionsOrNull is { Count: > 0 })
        {
            return;
        }

        var operations = new List<DeckOperation>();
        foreach (Slide slide in presentation.Slides)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (slide.Layout?.LayoutType is not (SlideLayoutType.SectionHeader or SlideLayoutType.Title))
            {
                continue;
            }

            string name = (TitleRules.FindTitle(slide) is { } title ? TitleRules.ComparableText(TitleRules.BodyOf(title)) : null)
                ?? "Section " + (operations.Count + 1).ToString(CultureInfo.InvariantCulture);
            if (name.Length > MaxName)
            {
                name = name[..(char.IsHighSurrogate(name[MaxName - 1]) ? MaxName - 1 : MaxName)];
            }

            operations.Add(new AddSectionOperation { Name = name, FirstSlide = ElementRef.Of(slide).ToString() });
        }

        context.Report(
            ElementRef.Deck,
            "The deck has {slides} slides and no sections.",
            [new LintValue("slides", count)],
            operations);
    }
}
