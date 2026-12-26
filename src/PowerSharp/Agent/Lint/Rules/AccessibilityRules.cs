// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using PowerSharp.Accessibility;
using PowerSharp.AgentInterface.Lint.SmartArt;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Accessibility;
using PowerSharp.AgentInterface.Operations.Charts;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Charts;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;

namespace PowerSharp.AgentInterface.Lint.Rules;

/// <summary>
/// The lint rules about access for people with disabilities that need no layout (spec 38 section 7, T38.04.03): <c>PSL3810</c> graphics without alternative
/// text (WCAG 1.1.1), <c>PSL3812</c> tables without a header row (WCAG 1.3.1), <c>PSL3813</c> link text that says nothing (WCAG 2.4.4) and <c>PSL3814</c> text
/// without a language in a deck with several (WCAG 3.1.2).
/// </summary>
/// <remarks>
/// <para>
/// <b>PSL3810</b> looks at pictures, media, charts, SmartArt, embedded objects, zooms, 3D models, ink and graphics of unknown kinds. Tables and shapes with text are read
/// as text, and other shapes are mostly decoration, so they are not reported. Alternative text of white space is none. Members of a group that has alternative
/// text or is decorative are covered by it. When the title of the alternative text is filled, <c>setAltText</c> with it is suggested.
/// Otherwise nothing is: only the picture tells what it shows, and agents apply suggested operations without looking, so <c>setDecorative</c> would hide
/// informative pictures from blind readers. The message says to look at the picture first. A chart is different: its data tells what it shows, so <c>applyChartSummary</c> is suggested.
/// </para>
/// <para><b>PSL3812</b> leaves out tables of one row, which have nothing below a header. No operation sets the header row yet.</para>
/// <para>
/// <b>PSL3813</b> joins neighbours with the same link. Text says nothing when it is a web address, or one of a list of English phrases such as "click here"; case
/// and marks at the ends do not count. A link of a whole shape has no text.
/// </para>
/// <para>
/// <b>PSL3814</b> compares the languages that runs and fields declare themselves, without regions, so that <c>en-US</c> and <c>en-GB</c> are one. A language that comes only
/// from a master or the defaults says nothing about the text and does not count. Text without a letter needs no language. Each shape is reported once.
/// </para>
/// </remarks>
internal static class AccessibilityRules
{
    private static readonly FrozenSet<string> s_emptyPhrases = FrozenSet.Create(
        StringComparer.Ordinal,
        "click",
        "click here",
        "click this",
        "click this link",
        "details",
        "follow this link",
        "go",
        "here",
        "info",
        "learn more",
        "link",
        "more",
        "more details",
        "more info",
        "more information",
        "open",
        "press here",
        "read more",
        "see here",
        "see more",
        "tap here",
        "this",
        "this link",
        "this page",
        "this site",
        "url",
        "view more",
        "visit",
        "website");

    /// <summary>Gets the rules of this file.</summary>
    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () => [new AltTextRule(), new TableHeaderRule(), new LinkTextRule(), new LanguageRule()]);

    /// <summary>Tells whether the text of a link does not say where it goes.</summary>
    internal static bool IsEmptyLinkText(string text)
    {
        ReadOnlySpan<char> span = text;
        while (!span.IsEmpty && !char.IsLetterOrDigit(span[0]))
        {
            span = span[1..];
        }

        if (span.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || span.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || span.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
        {
            return !span.TrimEnd().ToString().Any(char.IsWhiteSpace);
        }

        while (!span.IsEmpty && !char.IsLetterOrDigit(span[^1]))
        {
            span = span[..^1];
        }

        string words = string.Join(' ', span.ToString().ToLowerInvariant().Split(default(char[]), StringSplitOptions.RemoveEmptyEntries));
        return words.Length > 0 && s_emptyPhrases.Contains(words);
    }

    private static ElementRef RefOf(object node, ElementRef fallback)
    {
        return ElementRef.TryOf(node, out ElementRef? reference) ? reference : fallback;
    }

    private sealed class AltTextRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL3810", LintRuleTarget.Slide);

        public void Check(LintContext context)
        {
            Check(context, context.Slide.Shapes.Shapes);
        }

        private static void Check(LintContext context, ShapeCollection shapes)
        {
            foreach (Shape shape in shapes)
            {
                if (shape.IsHidden || shape.IsDecorative || !string.IsNullOrWhiteSpace(shape.AltText))
                {
                    continue;
                }

                if (shape is GroupShape group)
                {
                    Check(context, group.Shapes);
                }
                else if (NeedsAltText(shape.Kind) && ElementRef.TryOf(shape, out ElementRef? reference))
                {
                    LintValue[] values = [new LintValue("kind", ContentContributor.KindToken(shape.Kind))];
                    if (shape is SmartArtFrame diagram && SmartArtAltText.Report(context, diagram, reference, values))
                    {
                        continue;
                    }

                    if (shape is ChartFrame { Chart.IsReadable: true })
                    {
                        context.Report(
                            reference,
                            "The {kind} has none. The suggested fix writes the summary of its data.",
                            values,
                            [new ApplyChartSummaryOperation { Target = ElementRef.Of(((ChartFrame)shape).Chart).ToString() }]);
                    }
                    else if (string.IsNullOrWhiteSpace(shape.AltTextTitle))
                    {
                        context.Report(
                            reference,
                            "The {kind} has none. Look at it first (RenderForVision with Crop), then write what it shows with setAltText; use setDecorative only when it carries no information.",
                            values);
                    }
                    else
                    {
                        context.Report(
                            reference,
                            "The {kind} has only a title for it. The suggested fix uses the title; look at the {kind} (RenderForVision with Crop) to write a better text.",
                            values,
                            [new SetAltTextOperation { Target = reference.ToString(), AltText = shape.AltTextTitle }]);
                    }
                }
            }
        }

        private static bool NeedsAltText(ShapeKind kind)
        {
            return kind is not (ShapeKind.AutoShape or ShapeKind.TextBox or ShapeKind.Connector or ShapeKind.Table or ShapeKind.Group or ShapeKind.UnknownShape);
        }
    }

    private sealed class TableHeaderRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL3812", LintRuleTarget.Slide);

        public void Check(LintContext context)
        {
            foreach (Table table in ContentRules.Shapes(context.Slide).OfType<Table>())
            {
                if (table.Rows.Count > 1 && !table.Options.FirstRow && ElementRef.TryOf(table, out ElementRef? reference))
                {
                    // A first row that looks like the others may be data, so nothing is suggested then.
                    bool looksLikeHeader = HeaderRowDetector.Examine(table, out _) == HeaderRowEvidence.Distinct;
                    context.Report(
                        reference,
                        "None of the {rows} rows is marked as the header.",
                        [new LintValue("rows", table.Rows.Count)],
                        looksLikeHeader ? [new FixTableHeadersOperation { Targets = [reference.ToString()] }] : []);
                }
            }
        }
    }

    private sealed class LinkTextRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL3813", LintRuleTarget.Slide);

        public void Check(LintContext context)
        {
            foreach (Shape shape in ContentRules.Shapes(context.Slide))
            {
                if (!ElementRef.TryOf(shape, out ElementRef? reference))
                {
                    continue;
                }

                foreach (Paragraph paragraph in ContentRules.Bodies(shape).SelectMany(static body => body.Paragraphs))
                {
                    Check(context, paragraph, reference);
                }
            }
        }

        private static void Check(LintContext context, Paragraph paragraph, ElementRef shape)
        {
            var text = new StringBuilder();
            Hyperlink? open = null;
            InlineItem? first = null;
            foreach (InlineItem item in paragraph.Items)
            {
                (string part, RunProperties? properties) = TextOf(item);
                Hyperlink? link = properties?.ClickHyperlink;
                if (!Equals(link, open))
                {
                    Close();
                    open = link;
                    first = item;
                }

                if (link is not null)
                {
                    _ = text.Append(part);
                }
            }

            Close();

            void Close()
            {
                if (open is not null && first is not null && IsEmptyLinkText(text.ToString()))
                {
                    context.Report(RefOf(first, shape), "The text is {text}. Name what the link opens.", [new LintValue("text", text.ToString())]);
                }

                _ = text.Clear();
            }
        }
    }

    private static (string Text, RunProperties? Properties) TextOf(InlineItem item)
    {
        return item switch
        {
            Run run => (run.Text, run.Properties),
            TextField field => (field.CachedText, field.Properties),
            LineBreak lineBreak => (" ", lineBreak.Properties),
            _ => (string.Empty, null),
        };
    }

    private sealed class LanguageRule : ILintRule
    {
        // The key of what PageMemo keeps for ReadPage.
        private static readonly object s_languagesOfPage = new();

        public LintRuleDescriptor Descriptor { get; } = new("PSL3814", LintRuleTarget.Deck);

        public void Check(LintContext context)
        {
            var memo = PageMemo.For(context.Presentation);
            var pages = new List<PageLanguages>(context.Presentation.Slides.Count);
            foreach (Slide slide in context.Presentation.Slides)
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                pages.Add(memo.Get(slide, s_languagesOfPage, ReadPage));
            }

            var languages = new SortedSet<string>(pages.SelectMany(static page => page.Languages), StringComparer.Ordinal);
            if (languages.Count < 2)
            {
                return;
            }

            string all = string.Join(", ", languages);
            foreach ((ElementRef shape, string text) in pages.SelectMany(static page => page.Untagged))
            {
                context.Report(shape, "The deck has text in {languages}, and {text} has no language.", [new LintValue("languages", all), new LintValue("text", text)]);
            }
        }

        private static PageLanguages ReadPage(SlideBase page)
        {
            var languages = new HashSet<string>(StringComparer.Ordinal);
            var untagged = new List<(ElementRef Shape, string Text)>();
            foreach (Shape shape in ContentRules.Shapes((Slide)page))
            {
                string? sample = null;
                foreach (InlineItem item in ContentRules.Bodies(shape).SelectMany(static body => body.Paragraphs).SelectMany(static paragraph => paragraph.Items))
                {
                    (string text, RunProperties? properties) = TextOf(item);
                    if (!text.Any(char.IsLetter))
                    {
                        continue;
                    }

                    if (properties?.Language is { Length: > 0 } language)
                    {
                        _ = languages.Add(language.Split('-', 2)[0].ToLowerInvariant());
                    }
                    else
                    {
                        sample ??= text;
                    }
                }

                if (sample is not null && ElementRef.TryOf(shape, out ElementRef? reference))
                {
                    untagged.Add((reference, sample));
                }
            }

            return new PageLanguages([.. languages], [.. untagged]);
        }

        private sealed record PageLanguages(string[] Languages, (ElementRef Shape, string Text)[] Untagged);
    }
}
