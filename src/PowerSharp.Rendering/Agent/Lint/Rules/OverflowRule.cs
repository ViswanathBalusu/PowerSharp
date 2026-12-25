// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.AgentInterface.Operations.Slides;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Lint;

/// <summary>
/// PSL3820: text that overflows its shape or placeholder (spec 38 section 7). The suggestion is the first step of the chain that is expected
/// to make it fit: normal autofit, a smaller size, a second slide with the rest of the paragraphs, and last a taller box. Text of table cells
/// and diagram nodes has its own rules (PSL1304, PSL1805).
/// </summary>
internal sealed class OverflowRule(ILayoutMeasurement measurement) : LayoutRule(
    "PSL3820",
    measurement,
    new LintThreshold(Tolerance, 1, 0, 100, "The overflow, in points, that is not reported."),
    new LintThreshold(MinimumSize, 12, 1, 400, "The smallest font size, in points, that a suggestion shrinks text to."))
{
    private const string Tolerance = "tolerance";
    private const string MinimumSize = "minFontSize";

    // The height of wrapped text goes with the square of its size; lines break unevenly, so a suggestion aims a little lower.
    private const double Margin = 0.93;

    protected override void Check(LintContext context, SlideMeasurement slide)
    {
        double tolerance = context.GetThreshold(Tolerance);
        double minimum = context.GetThreshold(MinimumSize);
        foreach ((ElementRef reference, Shape shape) in ShapesOf(context))
        {
            if (!slide.TryFind(reference, out ElementMeasurement? element) || element.Text is not { } text || !(text.OverflowPoints > tolerance)
                || shape is not ITextBodyOwner { TextBody: { } body })
            {
                continue;
            }

            context.Report(
                reference,
                "The text is {points} points and {lines} lines too high.",
                [new LintValue("points", Round(text.OverflowPoints)), new LintValue("lines", text.OverflowLines)],
                Fix(context, shape, body, reference, text, minimum));
        }
    }

    private static List<DeckOperation> Fix(LintContext context, Shape shape, TextBody body, ElementRef reference, TextMeasurement text, double minimum)
    {
        double available = text.AvailableBounds.Height;
        if (!(available > 0) || !ElementRef.TryOf(body, out _))
        {
            return [];
        }

        if (Shrink(body, text, minimum) is { Count: > 0 } smaller)
        {
            return smaller;
        }

        if (Split(context, shape, body, available / (available + text.OverflowPoints)) is { Count: > 0 } split)
        {
            return split;
        }

        Rect2D frame = shape.GetSlideBounds(BoundsKind.Frame);
        long height = frame.Height.Emu + (long)Math.Ceiling((text.OverflowPoints + 2) * Length.EmuPerPoint);
        return shape.ParentGroup is null && shape.GetEffectiveFrame().Value.Rotation.Units == 0 && frame.Y.Emu + height <= context.Presentation.SlideSize.Height.Emu
            ? [new SetBoundsOperation { Target = reference.ToString(), Height = LengthJson.FromEmu(height) }]
            : [];
    }

    /// <summary>Suggests normal autofit, or a smaller size when the text has autofit already or would get too small; nothing when neither helps.</summary>
    /// <param name="body">The text to change.</param>
    /// <param name="text">What the text takes, which can be the measurement of a longer text in the same place.</param>
    /// <param name="minimum">The smallest size in points.</param>
    internal static List<DeckOperation> Shrink(TextBody body, TextMeasurement text, double minimum)
    {
        double available = text.AvailableBounds.Height;
        if (!(available > 0) || !ElementRef.TryOf(body, out ElementRef? place))
        {
            return [];
        }

        double factor = Math.Sqrt(available / (available + text.OverflowPoints)) * Margin;
        double smallest = text.Runs.Count == 0 ? 0 : text.Runs.Min(static run => run.FontSizePoints);
        if (body.GetEffective().Autofit is not Autofit.Normal && smallest * factor >= minimum)
        {
            return [new SetAutofitOperation { Target = place.ToString(), Mode = AutofitModeJson.Normal }];
        }

        // One size for all the text keeps the hierarchy of a body with several sizes as it is.
        if (smallest > 0 && text.Runs.All(run => run.FontSizePoints == smallest))
        {
            double size = Math.Floor(smallest * factor / text.FontScaleApplied * 2) / 2;
            if (size * text.FontScaleApplied >= minimum)
            {
                return [new FormatTextOperation { Target = place.ToString(), Format = new RunFormatJson { Size = size } }];
            }
        }

        return [];
    }

    /// <summary>Moves the paragraphs that do not fit to a copy of the slide.</summary>
    internal static List<DeckOperation> Split(LintContext context, Shape shape, TextBody body, double share)
    {
        int count = body.Paragraphs.Count;
        int kept = Math.Clamp((int)Math.Floor(count * share * Margin), 1, Math.Max(1, count - 1));
        if (count < 2 || shape.ParentGroup is not null || !ElementRef.TryOf(context.Slide, out ElementRef? slide))
        {
            return [];
        }

        var places = new List<string>(count);
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            if (!ElementRef.TryOf(paragraph, out ElementRef? place))
            {
                return [];
            }

            places.Add(place.ToString());
        }

        string from = slide.ToString();
        string alias = "continued" + shape.Id.ToString(CultureInfo.InvariantCulture);
        return
        [
            new DuplicateSlideOperation { Slide = from, As = alias },
            new DeleteParagraphOperation { Targets = [.. places.Skip(kept)] },
            new DeleteParagraphOperation { Targets = [.. places.Take(kept).Select(place => "$" + alias + place[from.Length..])] },
        ];
    }
}
