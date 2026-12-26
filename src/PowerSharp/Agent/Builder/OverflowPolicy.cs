// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Builder;

/// <summary>What the overflow policy did with a text: the step that helped (none when the text fits or nothing helped) and what goes to the next slide.</summary>
internal readonly record struct OverflowResult(bool Overflowed, OverflowStep? Step, double FontSizePoints, IReadOnlyList<MarkdownParagraph>? Rest);

/// <summary>A text fit service that can say whether a text overflows without searching for the autofit values that would make it fit.</summary>
internal interface ITextOverflowProbe
{
    /// <summary>Gets <see cref="TextFitMeasurement.Overflows"/> of <see cref="ITextFitService.Measure"/>, at the cost of one layout.</summary>
    bool Overflows(ModelNode textOwner, CancellationToken cancellationToken);
}

/// <summary>Writes the paragraphs of the Markdown subset into a shape, and applies the steps of an <see cref="OverflowPolicy"/> to text that does not fit.</summary>
/// <remarks>
/// <list type="bullet">
/// <item><b>Autofit</b> declares normal autofit with the scale that makes the text fit. It is not taken when the smallest text would get below the smallest size.</item>
/// <item><b>Shrink</b> declares font sizes: all are reduced by the same share, and none gets below the smallest size. Text that was smaller before keeps its size.</item>
/// <item><b>Split</b> leaves the text at its size and moves the rest to the next slide. It cuts between paragraphs, before an item of the first level if it can, and
/// shares the paragraphs evenly over the slides. A paragraph that is longer than a slide is cut between words.</item>
/// <item><b>Error</b> gives up.</item>
/// </list>
/// After a split the next slides are split too, without the steps that come before it, so that all of them show the same size.
/// </remarks>
internal sealed class TextFiller(OverflowPolicy policy, ITextFitService? service, CancellationToken cancellationToken)
{
    private const double CharacterWidth = 0.5;
    private const double LineHeight = 1.2;
    private const double Tolerance = 1e-6;
    private const double BulletIndent = 18;

    // The scale that a layout engine stops at, also when the text still does not fit.
    private const double SmallestScale = 0.25;
    private const string CodeFont = "Consolas";

    // The steps of normal autofit: font scale and line spacing reduction.
    private static readonly (double Scale, double Reduction)[] s_scales =
        [(1, 0.1), (0.925, 0.1), (0.925, 0.2), (0.85, 0.2), (0.775, 0.2), (0.7, 0.2), (0.625, 0.2), (0.55, 0.2), (0.475, 0.2), (0.4, 0.2), (0.325, 0.2)];

    /// <summary>Writes a text and makes it fit.</summary>
    internal OverflowResult Fill(Shape shape, IReadOnlyList<MarkdownParagraph> paragraphs, bool canSplit, bool isContinued)
    {
        Write(shape, paragraphs);
        if (Fits(shape))
        {
            return default;
        }

        TextBody body = BodyOf(shape);
        double smallest = Sizes(body).Min();
        foreach (OverflowStep step in StepsOf(policy, canSplit && isContinued))
        {
            cancellationToken.ThrowIfCancellationRequested();
            switch (step)
            {
                case OverflowStep.Autofit when FindScale(shape, policy.MinFontSizePoints / smallest) is { } fit:
                    body.Properties.Autofit = new Autofit.Normal(Ratio.FromFraction(fit.Scale), fit.Reduction > 0 ? Ratio.FromFraction(fit.Reduction) : null);
                    return new OverflowResult(true, step, Math.Round(smallest * fit.Scale, 1), null);
                case OverflowStep.Shrink when Shrink(shape):
                    return new OverflowResult(true, step, Sizes(body).Min(), null);
                case OverflowStep.Split when canSplit && Split(shape, paragraphs) is { } rest:
                    return new OverflowResult(true, step, smallest, rest);
                case OverflowStep.Error:
                    return new OverflowResult(true, step, smallest, null);
                default:
                    break;
            }
        }

        return new OverflowResult(true, null, smallest, null);
    }

    /// <summary>Returns the steps in their order; for content that is being split already, from the split on.</summary>
    internal static IEnumerable<OverflowStep> StepsOf(OverflowPolicy policy, bool isContinued)
    {
        return isContinued ? policy.Steps.SkipWhile(static step => step != OverflowStep.Split) : policy.Steps;
    }

    /// <summary>Counts the lines of a text whose lines hold a number of characters; words are not cut unless they are longer than a line.</summary>
    internal static int CountLines(ReadOnlySpan<char> text, double perLine)
    {
        double most = Math.Max(1, perLine + Tolerance);
        int lines = 1;
        double used = 0;
        while (true)
        {
            int end = text.IndexOf(' ');
            double length = end < 0 ? text.Length : end;
            if (used > 0 && used + 1 + length > most)
            {
                lines++;
                used = 0;
            }

            used += used > 0 ? length + 1 : length;
            while (used > most)
            {
                lines++;
                used -= Math.Floor(most);
            }

            if (end < 0)
            {
                return lines;
            }

            text = text[(end + 1)..];
        }
    }

    private static TextBody BodyOf(Shape shape)
    {
        return ((ITextBodyOwner)shape).TextBody!;
    }

    private void Write(Shape shape, IReadOnlyList<MarkdownParagraph> paragraphs)
    {
        cancellationToken.ThrowIfCancellationRequested();
        TextBody body = BodyOf(shape);
        bool keepsList = shape.Placeholder?.Type != PlaceholderType.Subtitle;
        int[] starts = NumberStarts(paragraphs);
        int highest = paragraphs.Count(static paragraph => paragraph.Kind == MarkdownKind.Number) + starts.Max();

        // The same content and the same code as setText with paragraphs and keepFormatting false (spec 11 section 12.3).
        TextContent.Replace(body, 0, body.Paragraphs.Count, [.. paragraphs.Select(ContentOf)], keep: false, context: null);

        // No paragraph changes what another one inherits. A change makes the presentation look up all of it again, so everything is read first.
        EffectiveParagraphProperties[] effective = [.. body.Paragraphs.Select(static paragraph => paragraph.GetEffective())];
        for (int i = 0; i < paragraphs.Count; i++)
        {
            SetBullet(body.Paragraphs[i].Properties, effective[i], paragraphs[i], starts[i], highest, keepsList);
        }
    }

    private static TextParagraphJson ContentOf(MarkdownParagraph source)
    {
        return new TextParagraphJson
        {
            Level = source.Level > 0 ? source.Level : null,
            Runs =
            [
                .. source.Spans.Select(static span => new TextRunJson
                {
                    Text = span.Text,
                    Bold = span.Bold ? true : null,
                    Italic = span.Italic ? true : null,
                    Font = span.Code ? CodeFont : null,
                    Link = span.Url is { } url ? new TextLinkJson { Url = url } : null,
                }),
            ],
        };
    }
    // The placeholder decides how its list looks; only what it does not say is declared.
    private static void SetBullet(ParagraphProperties declared, EffectiveParagraphProperties effective, MarkdownParagraph source, int start, int highest, bool keepsList)
    {
        bool hasBullet = effective.Bullet.Kind != BulletKind.None;
        if (source.Kind == MarkdownKind.Paragraph || !keepsList)
        {
            if (hasBullet)
            {
                declared.Bullet = new Bullet.None();
                declared.MarginLeft = Length.Zero;
                declared.Indent = Length.Zero;
            }

            return;
        }

        if (source.Kind == MarkdownKind.Number)
        {
            declared.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, Math.Max(start, 1));

            // The space of a bullet is too narrow for a number: each digit takes 0.56 of the size, the period 0.28, and 0.35 stay free.
            int digits = highest.ToString(CultureInfo.InvariantCulture).Length;
            var needed = Length.FromPoints(Math.Round(effective.DefaultRun.Size.ToPoints() * ((0.56 * digits) + 0.63)));
            Length indent = hasBullet && effective.Indent.Emu < 0 ? -effective.Indent : Length.Zero;
            if (indent < needed)
            {
                declared.MarginLeft = effective.MarginLeft - indent + needed;
                declared.Indent = -needed;
            }

            return;
        }
        if (!hasBullet)
        {
            declared.Bullet = new Bullet.Character("\u2022");
        }

        if (!hasBullet && effective.Indent.Emu >= 0)
        {
            declared.MarginLeft = Length.FromPoints(BulletIndent * (source.Level + 1));
            declared.Indent = Length.FromPoints(-BulletIndent);
        }
    }

    // The items of a list declare the number that the list starts with, and the application counts them.
    private static int[] NumberStarts(IReadOnlyList<MarkdownParagraph> paragraphs)
    {
        int[] starts = new int[paragraphs.Count];
        int[] open = new int[MarkdownSubset.MaxLevel + 1];
        for (int i = 0; i < starts.Length; i++)
        {
            MarkdownParagraph paragraph = paragraphs[i];
            bool numbered = paragraph.Kind == MarkdownKind.Number;
            Array.Clear(open, paragraph.Level + 1, open.Length - paragraph.Level - 1);
            if (open[paragraph.Level] == 0 || !numbered)
            {
                open[paragraph.Level] = numbered ? Math.Max(1, paragraph.Number) : 0;
            }

            starts[i] = open[paragraph.Level];
        }

        return starts;
    }

    private bool Fits(Shape shape)
    {
        return service switch
        {
            ITextOverflowProbe probe => !probe.Overflows(shape, cancellationToken),
            not null => !service.Measure(shape, cancellationToken).Overflows,
            null => FitsRoughly(shape, 1, 0),
        };
    }

    private (double Scale, double Reduction)? FindScale(Shape shape, double smallestScale)
    {
        if (smallestScale > 1)
        {
            return null;
        }

        if (service is not null)
        {
            TextFitMeasurement measured = service.Measure(shape, cancellationToken);
            double scale = measured.FontScale.ToFraction();
            return scale + Tolerance >= smallestScale && scale > SmallestScale + Tolerance ? (scale, measured.LineSpacingReduction.ToFraction()) : null;
        }

        foreach ((double scale, double reduction) in s_scales)
        {
            if (scale + Tolerance >= smallestScale && FitsRoughly(shape, scale, reduction))
            {
                return (scale, reduction);
            }
        }

        return null;
    }

    private bool Shrink(Shape shape)
    {
        TextBody body = BodyOf(shape);
        double[] sizes = Sizes(body);
        double least = policy.MinFontSizePoints;
        double largest = sizes.Max();

        // Half points of the largest size; the last one that fits.
        int low = (int)Math.Ceiling(least * 2);
        int high = (int)Math.Ceiling(largest * 2) - 1;
        int found = 0;
        while (low <= high)
        {
            int middle = low + ((high - low) / 2);
            Set(middle);
            if (Fits(shape))
            {
                (found, low) = (middle, middle + 1);
            }
            else
            {
                high = middle - 1;
            }
        }

        Set(found);
        return found > 0;

        void Set(int halves)
        {
            for (int i = 0; i < sizes.Length; i++)
            {
                double size = Math.Max(Math.Min(least, sizes[i]), Math.Floor(sizes[i] * halves / largest) / 2);
                Length? declared = halves == 0 ? null : Length.FromPoints(size);
                foreach (Run run in body.Paragraphs[i].Runs)
                {
                    run.Properties.Size = declared;
                }

                body.Paragraphs[i].EndProperties.Size = declared;
            }
        }
    }

    private MarkdownParagraph[]? Split(Shape shape, IReadOnlyList<MarkdownParagraph> paragraphs)
    {
        // The shape has all paragraphs. The first ones take the same place without the others, unless the width of a number depends on how many follow, so they are not written for each try.
        int count = service is null && paragraphs.All(static paragraph => paragraph.Kind != MarkdownKind.Number)
            ? Math.Min(CountFitting(shape, 1, 0), paragraphs.Count - 1)
            : FindLast(paragraphs.Count - 1, n => Try([.. paragraphs.Take(n)]));
        MarkdownParagraph[] first;
        MarkdownParagraph[] rest;
        if (count > 0)
        {
            int slides = (int)Math.Ceiling((double)paragraphs.Count / count);
            count = BreakBefore(paragraphs, (int)Math.Ceiling((double)paragraphs.Count / slides), count);
            first = [.. paragraphs.Take(count)];
            rest = [.. paragraphs.Skip(count)];
        }
        else
        {
            MarkdownParagraph longest = paragraphs[0];
            string text = longest.Text;
            int[] breaks = [.. Enumerable.Range(1, Math.Max(0, text.Length - 1)).Where(i => text[i] == ' ' && text[i - 1] != ' ')];
            int words = FindLast(breaks.Length, n => Try([longest.Cut(breaks[n - 1]).Head]));
            if (words == 0)
            {
                Write(shape, paragraphs);
                return null;
            }

            (MarkdownParagraph head, MarkdownParagraph tail) = longest.Cut(SentenceEnd(text, breaks, words));
            first = [head];
            rest = [tail, .. paragraphs.Skip(1)];
        }

        Write(shape, first);
        return rest;

        bool Try(MarkdownParagraph[] part)
        {
            Write(shape, part);
            return Fits(shape);
        }
    }

    // The last cut after a sentence in the second half of what fits, or the last cut.
    private static int SentenceEnd(string text, int[] breaks, int words)
    {
        for (int i = words - 1; i >= words / 2; i--)
        {
            if (text[breaks[i] - 1] is '.' or '!' or '?')
            {
                return breaks[i];
            }
        }

        return breaks[words - 1];
    }

    // The place nearest to the wanted one where an item of the first level starts; a parent is not left alone at the end.
    private static int BreakBefore(IReadOnlyList<MarkdownParagraph> paragraphs, int wanted, int most)
    {
        for (int distance = 0; distance <= most; distance++)
        {
            foreach (int count in (ReadOnlySpan<int>)[wanted + distance, wanted - distance])
            {
                if (count >= Math.Max(1, wanted / 2) && count <= most && paragraphs[count].Level == 0)
                {
                    return count;
                }
            }
        }

        int last = Math.Min(wanted, most);
        while (last > 1 && paragraphs[last].Level > paragraphs[last - 1].Level)
        {
            last--;
        }

        return last;
    }

    private static int FindLast(int most, Func<int, bool> holds)
    {
        int low = 1;
        int high = most;
        int found = 0;
        while (low <= high)
        {
            int middle = low + ((high - low) / 2);
            if (holds(middle))
            {
                (found, low) = (middle, middle + 1);
            }
            else
            {
                high = middle - 1;
            }
        }

        return found;
    }

    // The size of each paragraph in points.
    private static double[] Sizes(TextBody body)
    {
        return [.. body.Paragraphs.Select(static paragraph => SizeOf(paragraph).ToPoints())];
    }

    private static Length SizeOf(Paragraph paragraph)
    {
        return paragraph.Runs.FirstOrDefault()?.Properties.Size ?? paragraph.GetEffective().DefaultRun.Size;
    }

    // Without fonts a character is half as wide as the size and a line 1.2 times as high, as in CapacityEstimator.
    private static bool FitsRoughly(Shape shape, double scale, double reduction)
    {
        return CountFitting(shape, scale, reduction) == BodyOf(shape).Paragraphs.Count;
    }

    // The number of paragraphs from the first one on that fit.
    private static int CountFitting(Shape shape, double scale, double reduction)
    {
        TextBody body = BodyOf(shape);
        Rect2D bounds = shape.GetSlideBounds(BoundsKind.Frame);
        EffectiveTextBodyProperties box = body.GetEffective();
        double width = (bounds.Width - box.InsetLeft - box.InsetRight).ToPoints();
        double height = (bounds.Height - box.InsetTop - box.InsetBottom).ToPoints();
        if (box.VerticalType is not (VerticalTextKind.Horizontal or VerticalTextKind.Unknown))
        {
            (width, height) = (height, width);
        }

        int columns = Math.Max(box.ColumnCount, 1);
        width = (width - ((columns - 1) * box.ColumnSpacing.ToPoints())) / columns;
        double most = (height * columns) + Tolerance;
        double used = 0;
        int count = 0;
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            EffectiveParagraphProperties effective = paragraph.GetEffective();
            double size = SizeOf(paragraph).ToPoints() * scale;
            double single = size * LineHeight;
            double line = effective.LineSpacing.Unit == TextSpacingUnit.Percent
                ? single * Math.Max(0.1, effective.LineSpacing.Percent.ToFraction() - reduction)
                : effective.LineSpacing.Points.ToPoints();
            double room = width - effective.MarginLeft.ToPoints() - effective.MarginRight.ToPoints();
            used += (used > 0 ? Space(effective.SpaceBefore) : 0) + (CountLines(AgentText.GetText(paragraph), room / (CharacterWidth * size)) * line) + Space(effective.SpaceAfter);
            if (!(used <= most))
            {
                break;
            }

            count++;

            double Space(TextSpacing spacing)
            {
                return spacing.Unit == TextSpacingUnit.Percent ? spacing.Percent.ToFraction() * single : spacing.Points.ToPoints() * scale;
            }
        }

        return count;
    }
}
