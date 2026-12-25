// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Lint.Rules;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.AgentInterface.Lint.Export;

/// <summary>PSL3004: something of the deck that the flavor of the Markdown file has no syntax for (spec 30 section 12.4 and 6.11).</summary>
internal sealed class MarkdownFlavorRule : ILintRule
{
    private static readonly (MarkdownConstructs Construct, string Name)[] s_names =
    [
        (MarkdownConstructs.Tables, "tables"), (MarkdownConstructs.Strikethrough, "strikethrough"), (MarkdownConstructs.Math, "math"), (MarkdownConstructs.Superscript, "superscript"),
    ];

    public LintRuleDescriptor Descriptor { get; } = new("PSL3004", LintRuleTarget.Deck);

    public void Check(LintContext context)
    {
        var settings = ExportLintSettings.Of(context);
        if (settings.MissingConstructs == MarkdownConstructs.None)
        {
            return;
        }

        var counts = new Dictionary<MarkdownConstructs, int>();
        foreach (Slide slide in settings.ExportedSlides(context.Presentation))
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            foreach (Shape shape in ContentRules.Shapes(slide))
            {
                if (shape is Table)
                {
                    Count(MarkdownConstructs.Tables);
                }

                foreach (InlineItem item in ContentRules.Bodies(shape).SelectMany(static body => body.Paragraphs).SelectMany(static paragraph => paragraph.Items))
                {
                    if (item is MathItem)
                    {
                        Count(MarkdownConstructs.Math);
                    }
                    else if (item is Run run)
                    {
                        if (run.Properties.Strike is TextStrike.Single or TextStrike.Double)
                        {
                            Count(MarkdownConstructs.Strikethrough);
                        }

                        if (run.Properties.Baseline is { } baseline && baseline != default)
                        {
                            Count(MarkdownConstructs.Superscript);
                        }
                    }
                }
            }
        }

        foreach ((MarkdownConstructs construct, string name) in s_names)
        {
            if (settings.MissingConstructs.HasFlag(construct) && counts.TryGetValue(construct, out int count))
            {
                context.Report(ElementRef.Deck, "The flavor has no syntax for {construct}, which the slides have in {places} places.", [new LintValue("construct", name), new LintValue("places", count)]);
            }
        }

        void Count(MarkdownConstructs construct)
        {
            counts[construct] = counts.GetValueOrDefault(construct) + 1;
        }
    }
}
