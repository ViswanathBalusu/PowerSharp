// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.RichText;

namespace PowerSharp.AgentInterface.Lint.Writing;

// PSL1104: numbers or bullets typed as text where the paragraphs have no bullet of their own.
internal sealed partial class TypedNumberingRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL1104", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        var group = new List<(Paragraph Paragraph, Marker Marker)>();
        foreach ((_, TextBody body) in TextRules.Bodies(context))
        {
            foreach (Paragraph paragraph in body.Paragraphs)
            {
                Marker? found = TextRules.IsBulleted(paragraph) ? null : Marker.Of(paragraph.Text);
                if (found is { } marker)
                {
                    if (group.Count > 0 && !group[^1].Marker.IsFollowedBy(marker))
                    {
                        Report(context, body, group);
                    }

                    group.Add((paragraph, marker));
                }
                else
                {
                    Report(context, body, group);
                }
            }

            Report(context, body, group);
        }
    }

    private static void Report(LintContext context, TextBody body, List<(Paragraph Paragraph, Marker Marker)> group)
    {
        if (group.Count > 1)
        {
            var operations = new List<DeckOperation>(group.Count + 1);
            var targets = new List<string>(group.Count);
            foreach ((Paragraph paragraph, Marker marker) in group)
            {
                string reference = ElementRef.Of(paragraph).ToString();
                targets.Add(reference);
                operations.Add(new DeleteTextOperation { Target = FormattableString.Invariant($"{reference}@0..{marker.Length}") });
            }

            Marker first = group[0].Marker;
            operations.Add(new SetBulletsOperation
            {
                Targets = targets,
                Bullet = first.Scheme is null
                    ? new BulletJson { Kind = BulletKindJson.Character, Character = "\u2022" }
                    : new BulletJson { Kind = BulletKindJson.Number, Scheme = first.Scheme, StartAt = first.Number },
            });
            context.Report(
                ElementRef.Of(body),
                FormattableString.Invariant($"{group.Count} paragraphs start with typed numbers or bullets."),
                suggestedOps: operations);
        }

        group.Clear();
    }

    [GeneratedRegex(@"^(?:(?<number>[1-9][0-9]{0,2})(?<close>[.)])|(?<letter>[a-zA-Z])(?<close>[.)])|(?<bullet>[\u2022\u25AA\u25CF\u2013*-]))[ \t]+(?=\S)", RegexOptions.CultureInvariant)]
    private static partial Regex Prefix();

    // What a paragraph starts with: a bullet character, or a number or letter that counts.
    private readonly record struct Marker(int Length, string? Scheme, int Number, char Bullet)
    {
        public static Marker? Of(string text)
        {
            Match match = Prefix().Match(text);
            if (!match.Success)
            {
                return null;
            }

            if (match.Groups["bullet"].Success)
            {
                return new Marker(match.Length, null, 0, match.Groups["bullet"].Value[0]);
            }

            bool period = match.Groups["close"].Value == ".";
            if (match.Groups["number"].Success)
            {
                int number = int.Parse(match.Groups["number"].ValueSpan, System.Globalization.CultureInfo.InvariantCulture);
                return new Marker(match.Length, period ? "arabicPeriod" : "arabicParenR", number, default);
            }

            char letter = match.Groups["letter"].Value[0];
            bool upper = char.IsAsciiLetterUpper(letter);
            string scheme = (upper ? "alphaUc" : "alphaLc") + (period ? "Period" : "ParenR");
            return new Marker(match.Length, scheme, letter - (upper ? 'A' : 'a') + 1, default);
        }

        // Numbers must count up, so that initials and years at the start of a line are no list.
        public bool IsFollowedBy(Marker next)
        {
            return Scheme == next.Scheme && Bullet == next.Bullet && (Scheme is null || next.Number == Number + 1);
        }
    }
}

// PSL1106: one bulleted paragraph holding a list of lines.
internal sealed class BreakListRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL1106", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        foreach ((_, TextBody body) in TextRules.Bodies(context))
        {
            // From the last paragraph to the first, so that a split does not move a paragraph that is still to be split.
            for (int index = body.Paragraphs.Count - 1; index >= 0; index--)
            {
                Paragraph paragraph = body.Paragraphs[index];
                string text = paragraph.Text;
                string[] lines = text.Split('\n');
                if (lines.Length < 3 || !TextRules.IsBulleted(paragraph) || Array.Exists(lines, string.IsNullOrWhiteSpace))
                {
                    continue;
                }

                var reference = ElementRef.Of(paragraph);
                string prefix = reference.ToString();
                var operations = new List<DeckOperation>();
                for (int at = text.LastIndexOf('\n'); at >= 0; at = text.LastIndexOf('\n', Math.Max(at - 1, 0)))
                {
                    // Splitting keeps the formatting of the paragraph and of its runs, which writing the text anew would lose.
                    operations.Add(new SplitParagraphOperation { Target = FormattableString.Invariant($"{prefix}@{at + 1}..{at + 1}") });
                    operations.Add(new DeleteTextOperation { Target = FormattableString.Invariant($"{prefix}@{at}..{at + 1}") });
                }

                context.Report(reference, FormattableString.Invariant($"The bullet holds {lines.Length} lines."), suggestedOps: operations);
            }
        }
    }
}
