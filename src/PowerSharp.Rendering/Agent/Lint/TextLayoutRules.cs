// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Fonts;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Lint;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>The rules about text that has no room (chapter 12 section 12.4, FR-LYT-456): PSL1206 and PSL1208. The text of table cells has rules of its own.</summary>
internal static class TextLayoutRules
{
    private const string MinimumSize = "minFontSize";

    internal static ILintRule[] Create(ILayoutMeasurement measurement)
    {
        return [new AutofitRule(measurement), new BrokenWordRule(measurement)];
    }

    private static LintThreshold CreateMinimum()
    {
        return new LintThreshold(MinimumSize, 10, 1, 400, "The smallest font size, in points, that a suggestion shrinks text to.");
    }

    private static IEnumerable<(AutoShape Shape, TextBody Body, ElementRef Ref, TextFrame Frame)> GetTexts(LintContext context)
    {
        foreach (AutoShape shape in context.Slide.Shapes.Descendants().OfType<AutoShape>())
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (shape.TextBody is { } body && ElementRef.TryOf(body, out ElementRef? reference) && context.IsInScope(reference) && TextFrame.Of(body, context.CancellationToken) is { } frame)
            {
                yield return (shape, body, reference, frame);
            }
        }
    }

    /// <summary>PSL1206: text with normal autofit that does not fit at the smallest scale.</summary>
    private sealed class AutofitRule(ILayoutMeasurement measurement) : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL1206", LintRuleTarget.Slide, [CreateMinimum()], requiresLayout: true);

        public void Check(LintContext context)
        {
            IFontProvider fonts = FontResolutionRules.GetFonts(context, measurement);
            foreach ((AutoShape shape, TextBody body, ElementRef reference, TextFrame frame) in GetTexts(context))
            {
                if (body.GetEffective().Autofit is not Autofit.Normal)
                {
                    continue;
                }

                TextLayout layout = frame.LayOut(fonts, new LayoutAutofit(LayoutAutofitKind.Normal, IsStale: true), context.CancellationToken);
                if (layout.Overflow is not { Fits: false, ExcessHeightPt: var excess })
                {
                    continue;
                }

                context.Report(
                    reference,
                    "At a font scale of {fontScale} percent the text is still {points} points too high.",
                    [new LintValue("fontScale", Math.Round(layout.Autofit!.FontScale * 100.0, 1)), new LintValue("points", Math.Round(Math.Max(excess, 0f) + 0.0, 1))],
                    Fix(context, fonts, shape, body, reference, frame));
            }
        }

        private static List<DeckOperation> Fix(LintContext context, IFontProvider fonts, AutoShape shape, TextBody body, ElementRef reference, TextFrame frame)
        {
            double minimum = context.GetThreshold(MinimumSize);
            if (new TextFitService(fonts).FitBySize(body, Length.FromPoints(minimum), Length.FromPoints(minimum), context.CancellationToken).Overflow <= Length.Zero)
            {
                return [new FitTextOperation { Target = reference.ToString(), Mode = FitTextMode.ShrinkFont, MinSize = LengthJson.FromLength(Length.FromPoints(minimum)) }];
            }

            float available = frame.TextRectangle.Height;
            float needed = available + Math.Max(0, frame.LayOut(fonts, LayoutAutofit.None, context.CancellationToken).Overflow.ExcessHeightPt);
            return needed > 0 ? OverflowRule.Split(context, shape, body, available / needed) : [];
        }
    }

    /// <summary>PSL1208: a word that is wider than its line and is broken inside.</summary>
    private sealed class BrokenWordRule(ILayoutMeasurement measurement) : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL1208", LintRuleTarget.Slide, [CreateMinimum()], requiresLayout: true);

        public void Check(LintContext context)
        {
            IFontProvider fonts = FontResolutionRules.GetFonts(context, measurement);
            foreach ((_, TextBody body, ElementRef reference, TextFrame frame) in GetTexts(context))
            {
                TextLayoutInput input = frame.BuildInput();
                TextLayout layout = TextLayoutEngine.Layout(input, fonts, cancellationToken: context.CancellationToken);
                int breaks = CountBreaks(layout);
                if (breaks == 0)
                {
                    continue;
                }

                int paragraph = layout.Lines.First(static line => line.EndReason == LineEndReason.Emergency).ParagraphIndex;
                context.Report(
                    reference.Append(RefStep.Paragraph(paragraph)),
                    "{breaks} lines of the text end inside a word.",
                    [new LintValue("breaks", breaks)],
                    [Fix(context, fonts, body, reference, input)]);
            }
        }

        // The largest size, in half points, at which every word has room and the text fits; without one the text is not wrapped.
        private static DeckOperation Fix(LintContext context, IFontProvider fonts, TextBody body, ElementRef reference, TextLayoutInput input)
        {
            double minimum = context.GetThreshold(MinimumSize);
            float largest = input.Paragraphs.SelectMany(static paragraph => paragraph.Inlines).Select(static inline => inline.Style.SizePt).DefaultIfEmpty(0).Max();
            input = input with { Box = input.Box with { Autofit = LayoutAutofit.None } };
            bool[] keepBullets = [.. body.Paragraphs.Select(static paragraph => paragraph.GetEffective().Bullet.Size is BulletSize.Points)];
            int low = (int)Math.Ceiling(minimum * 2);
            int found = FitHelpers.FindLast(low, (int)Math.Floor(largest * 2), size =>
            {
                TextLayout layout = TextLayoutEngine.Layout(FitHelpers.WithSize(input, size / 2f, keepBullets), fonts, cancellationToken: context.CancellationToken);
                return layout.Overflow.Fits && CountBreaks(layout) == 0;
            });
            return found < low
                ? new SetTextBodyFormatOperation { Target = reference.ToString(), Wrap = TextWrapping.None }
                : new FitTextOperation
                {
                    Target = reference.ToString(),
                    Mode = FitTextMode.ShrinkFont,
                    MinSize = LengthJson.FromLength(Length.FromPoints(minimum)),
                    MaxSize = LengthJson.FromLength(Length.FromPoints(found / 2.0)),
                };
        }

        private static int CountBreaks(TextLayout layout)
        {
            return layout.Lines.Count(static line => line.EndReason == LineEndReason.Emergency);
        }
    }
}
#pragma warning restore PSR003
