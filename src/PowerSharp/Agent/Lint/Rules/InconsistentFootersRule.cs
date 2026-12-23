// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Operations.Deck;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Rules;

// PSL0708: a footer, slide number or date that most, but not all, slides of a layout carry.
internal sealed class InconsistentFootersRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL0708",
        LintRuleTarget.Deck,
        [new LintThreshold("minShare", 0.5, 0, 1, "The share of the slides of a layout that carry an item before the others are reported.")]);

    public void Check(LintContext context)
    {
        double share = context.GetThreshold("minShare");
        var groups = new Dictionary<SlideLayout, List<Slide>>();
        var order = new List<SlideLayout>();
        foreach (Slide slide in context.Presentation.Slides)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (slide.Layout is not { } layout)
            {
                continue;
            }

            if (!groups.TryGetValue(layout, out List<Slide>? slides))
            {
                groups.Add(layout, slides = []);
                order.Add(layout);
            }

            slides.Add(slide);
        }

        foreach (SlideLayout layout in order)
        {
            foreach (PlaceholderType item in (PlaceholderType[])[PlaceholderType.Footer, PlaceholderType.SlideNumber, PlaceholderType.DateTime])
            {
                Check(context, layout, groups[layout], item, share);
            }
        }
    }

    private static void Check(LintContext context, SlideLayout layout, List<Slide> slides, PlaceholderType item, double share)
    {
        Shape? example = null;
        var missing = new List<Slide>();
        foreach (Slide slide in slides)
        {
            if (Find(slide, item) is { } found)
            {
                example ??= found;
            }
            else
            {
                missing.Add(slide);
            }
        }

        int present = slides.Count - missing.Count;
        if (example is null || missing.Count == 0 || present < share * slides.Count || !ElementRef.TryOf(layout, out ElementRef? reference))
        {
            return;
        }

        string name = item == PlaceholderType.Footer ? "footer" : item == PlaceholderType.SlideNumber ? "slide number" : "date";
        List<PowerSharp.AgentInterface.Operations.DeckOperation> fix = [];
        if (Find(layout, item) is not null)
        {
            fix.Add(FixOf(item, example, [.. missing.Select(static slide => ElementRef.Of(slide).ToString())]));
        }

        context.Report(
            reference,
            "{present} of {total} slides of the layout have the {item}; {slides} do not.",
            [
                new LintValue("item", name),
                new LintValue("present", present),
                new LintValue("total", slides.Count),
                new LintValue("slides", DocumentRules.Listed(missing)),
            ],
            fix);
    }

    private static Shape? Find(SlideBase page, PlaceholderType type)
    {
        return page.Shapes.Descendants().FirstOrDefault(shape => shape.Placeholder?.Type == type);
    }

    private static SetHeaderFooterOperation FixOf(PlaceholderType item, Shape example, string[] slides)
    {
        var operation = new SetHeaderFooterOperation { Scope = HeaderFooterPages.Slides, Slides = slides };
        TextBody? body = TitleRules.BodyOf(example);
        string text = TitleRules.ComparableText(body) ?? string.Empty;
        if (item == PlaceholderType.Footer)
        {
            return operation with { Footer = new HeaderFooterTextJson { Visible = true, Text = text } };
        }

        if (item == PlaceholderType.SlideNumber)
        {
            return operation with { SlideNumber = new SlideNumberItemJson { Visible = true } };
        }

        string? format = body?.Paragraphs.SelectMany(static paragraph => paragraph.Items).OfType<TextField>()
            .FirstOrDefault(static field => field.Type.Kind == FieldKind.DateTime)?.Type.Token;
        if (format is null)
        {
            return operation with { DateTime = new DateItemJson { Visible = true, FixedText = text } };
        }

        return operation with
        {
            DateTime = new DateItemJson { Visible = true, Auto = new AutoDateJson { Format = format == "datetimeFigureOut" ? "datetime" : format } },
        };
    }
}
