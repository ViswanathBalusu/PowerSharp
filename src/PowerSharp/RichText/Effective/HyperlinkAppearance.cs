// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.RichText;

// What a hyperlink does to the look of its run or field (spec 11 section 6.10, FR-TXT-194, deviation register row 3): the theme
// hlink colour, unless the colour source of the link says to keep the text colour, and always a single underline. A hover link counts
// only without a click link, and as PowerPoint does it (a switch of OfficeDeviations). Line breaks, end-of-paragraph properties and bullets keep their own look.
internal static class HyperlinkAppearance
{
    internal static EffectiveRunProperties Apply(EffectiveRunProperties values)
    {
        return LinkOf(values) is not { } link
            ? values
            : values with
            {
                Fill = OfficeDeviations.GetHyperlinkFill(link, values.Fill),
                Underline = OfficeDeviations.HyperlinkUnderline,
                HasHyperlinkAppearance = true,
            };
    }

    private static Hyperlink? LinkOf(EffectiveRunProperties values)
    {
        return values.ClickHyperlink ?? (OfficeDeviations.HoverHyperlinkChangesAppearance ? values.HoverHyperlink : null);
    }

    // The explanation of a property that the link overrides: the link is a step of its own, in front, and what the chain
    // found is shown as ignored.
    internal static EffectiveExplanation Explain(RunProperty property, EffectiveRunProperties values, EffectiveExplanation chain)
    {
        object value;
        if (property == RunProperty.Underline)
        {
            value = values.Underline;
        }
        else if (property == RunProperty.Fill && LinkOf(values)!.ColorSource != HyperlinkColorSource.Text)
        {
            value = values.Fill;
        }
        else
        {
            return chain;
        }

        var steps = new List<EffectiveExplanationStep>(chain.Steps.Count + 1)
        {
            new(SourceLevel.Declared, values.Explain(values.ClickHyperlink is null ? RunProperty.HoverHyperlink : RunProperty.ClickHyperlink).SourceNode, EffectiveStepState.Declared, value, isEffective: true),
        };
        foreach (EffectiveExplanationStep step in chain.Steps)
        {
            EffectiveStepState state = step.IsEffective && step.State == EffectiveStepState.Declared ? EffectiveStepState.Ignored : step.State;
            steps.Add(new EffectiveExplanationStep(step.Level, step.Node, state, step.Value, isEffective: false));
        }

        return new EffectiveExplanation(chain.Property, [.. steps], 0);
    }
}
