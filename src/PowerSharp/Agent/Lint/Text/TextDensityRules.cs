// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.AgentInterface.Lint.Rules;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.AgentInterface.Lint.Writing;

/// <summary>PSL1101 to PSL1103: too much text in a body or bullet, and bullets nested too deep (spec 11 section 12.4).</summary>
internal static class TextRules
{
    /// <summary>Gets the text rules of chapter 11.</summary>
    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () =>
    [
        new DenseBodyRule(), new LongBulletRule(), new DeepBulletRule(), new TypedNumberingRule(), new BreakListRule(),
        new FragmentedRunsRule(), new ShrunkTextRule(), new LanguageMismatchRule(), new TitleOverrideRule(),
    ]);

    // The visible text bodies of a slide, in groups and table cells too, without the footer placeholders.
    internal static IEnumerable<(Shape Shape, TextBody Body)> Bodies(LintContext context)
    {
        foreach (Shape shape in ContentRules.Shapes(context.Slide))
        {
            foreach (TextBody body in ContentRules.Bodies(shape))
            {
                yield return (shape, body);
            }
        }
    }

    internal static bool IsBulleted(Paragraph paragraph)
    {
        return paragraph.GetEffectiveBullet().IsVisible;
    }
}

internal sealed class DenseBodyRule : ILintRule
{
    private const string Words = "maxWords";

    private const string Items = "maxParagraphs";

    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL1101",
        LintRuleTarget.Slide,
        [
            new LintThreshold(Words, 60, 1, 100_000, "The most words a text body holds without a finding."),
            new LintThreshold(Items, 8, 1, 100_000, "The most paragraphs of level 0 a text body holds without a finding."),
        ]);

    public void Check(LintContext context)
    {
        foreach ((Shape shape, TextBody body) in TextRules.Bodies(context))
        {
            int words = 0;
            int items = 0;
            foreach (Paragraph paragraph in body.Paragraphs)
            {
                int count = ContentRules.CountWords(paragraph.Text);
                words += count;
                items += count > 0 && paragraph.Level == 0 ? 1 : 0;
            }

            if (words > context.GetThreshold(Words) || items > context.GetThreshold(Items))
            {
                // Shrinking the text is the first remedy; splitting the slide needs someone to say where.
                context.Report(
                    ElementRef.Of(body),
                    FormattableString.Invariant($"It has {words} words in {items} paragraphs of level 0."),
                    suggestedOps: shape is Table ? null : [new SetAutofitOperation { Target = ElementRef.Of(shape).ToString(), Mode = AutofitModeJson.Normal }]);
            }
        }
    }
}

internal sealed class LongBulletRule : ILintRule
{
    private const string Words = "maxWords";

    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL1102",
        LintRuleTarget.Slide,
        [new LintThreshold(Words, 30, 1, 100_000, "The most words a bulleted paragraph holds without a finding.")]);

    public void Check(LintContext context)
    {
        double max = context.GetThreshold(Words);
        foreach ((_, TextBody body) in TextRules.Bodies(context))
        {
            foreach (Paragraph paragraph in body.Paragraphs)
            {
                string text = paragraph.Text;
                int words = ContentRules.CountWords(text);
                if (words <= max || !TextRules.IsBulleted(paragraph))
                {
                    continue;
                }

                var reference = ElementRef.Of(paragraph);
                context.Report(reference, FormattableString.Invariant($"The bullet has {words} words."), suggestedOps: Split(paragraph, reference, text, max));
            }
        }
    }

    // Splits after the sentence or clause end that leaves both halves short enough and most even, and indents the second half.
    private static DeckOperation[]? Split(Paragraph paragraph, ElementRef reference, string text, double max)
    {
        int best = 0;
        int longest = int.MaxValue;
        for (int i = 1; i + 1 < text.Length; i++)
        {
            if (text[i] != ' ' || text[i - 1] is not ('.' or ';' or ':' or ',' or '!' or '?'))
            {
                continue;
            }

            int longer = Math.Max(ContentRules.CountWords(text[..i]), ContentRules.CountWords(text[i..]));
            if (longer < longest)
            {
                (best, longest) = (i + 1, longer);
            }
        }

        if (best == 0 || longest > max || paragraph.Level >= 8)
        {
            return null;
        }

        string parent = reference.ToString();
        string at = FormattableString.Invariant($"{parent}@{best}..{best}");
        var body = ElementRef.Of(paragraph.Body!);
        string next = body.Append(RefStep.Paragraph(reference.Steps[^1].Index + 1)).ToString();
        return
        [
            new SplitParagraphOperation { Target = at },
            new SetParagraphFormatOperation { Target = next, Format = new ParagraphFormatJson { Level = paragraph.Level + 1 } },
        ];
    }
}

internal sealed class DeepBulletRule : ILintRule
{
    private const string Level = "maxLevel";

    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL1103",
        LintRuleTarget.Slide,
        [new LintThreshold(Level, 3, 0, 8, "The deepest level of a bulleted paragraph that is no finding; 0 is the first level.")]);

    public void Check(LintContext context)
    {
        int max = (int)context.GetThreshold(Level);
        foreach ((_, TextBody body) in TextRules.Bodies(context))
        {
            foreach (Paragraph paragraph in body.Paragraphs)
            {
                if (paragraph.Level > max && paragraph.Text.Length > 0 && TextRules.IsBulleted(paragraph))
                {
                    var reference = ElementRef.Of(paragraph);
                    context.Report(
                        reference,
                        FormattableString.Invariant($"The bullet is at level {paragraph.Level}."),
                        suggestedOps: [new SetParagraphFormatOperation { Target = reference.ToString(), Format = new ParagraphFormatJson { Level = max } }]);
                }
            }
        }
    }
}
