// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Localization;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Lint;

/// <summary>
/// PSL4010 (spec 40 FR-ENH-142, FR-ENH-911): text that will not fit once a translation makes it longer. The rule pseudo-localizes a copy of the deck, lays it out with the engine of PSL3820 and reports the
/// shapes of the deck whose text is too high there. The suggestion is the first step that is expected to help: normal autofit, then a smaller size.
/// </summary>
/// <remarks>
/// The rule is off by default: it saves, loads and lays out the whole deck once more, and it only matters for a deck that will be translated. Enable it in <see cref="LintOptions.Rules"/>.
/// </remarks>
internal sealed class PseudoLocalizedOverflowRule(ILayoutMeasurement measurement) : ILintRule
{
    private const string Factor = "factor";
    private const string Tolerance = "tolerance";
    private const string MinimumSize = "minFontSize";

    /// <inheritdoc/>
    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL4010",
        LintRuleTarget.Deck,
        [
            new LintThreshold(Factor, PseudoLocalizer.DefaultFactor, PseudoLocalizer.MinFactor, PseudoLocalizer.MaxFactor, "How long the text is expected to get, as a multiple of its length."),
            new LintThreshold(Tolerance, 1, 0, 100, "The overflow, in points, that is not reported."),
            new LintThreshold(MinimumSize, 12, 1, 400, "The smallest font size, in points, that a suggestion shrinks text to."),
        ],
        requiresLayout: true,
        enabledByDefault: false);

    /// <inheritdoc/>
    public void Check(LintContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        double tolerance = context.GetThreshold(Tolerance);
        double minimum = context.GetThreshold(MinimumSize);
        using Presentation copy = PseudoLocalizer.CreateCopy(context.Presentation, context.GetThreshold(Factor));
        for (int i = 0; i < context.Presentation.Slides.Count; i++)
        {
            SlideMeasurement longer = measurement.MeasureSlide(copy.Slides[i], context.CancellationToken);
            foreach (Shape shape in context.Presentation.Slides[i].Shapes.Descendants())
            {
                // The copy has the IDs of the deck, so a ref names the same shape in both.
                if (shape is ITextBodyOwner { TextBody: { } body } && ElementRef.TryOf(shape, out ElementRef? reference) && longer.TryFind(reference, out ElementMeasurement? element)
                    && element.Text is { } text && text.OverflowPoints > tolerance)
                {
                    context.Report(
                        reference,
                        "At {factor} times its length the text is {points} points and {lines} lines too high.",
                        [new LintValue("points", Math.Round(text.OverflowPoints, 1, MidpointRounding.ToEven)), new LintValue("lines", text.OverflowLines)],
                        OverflowRule.Shrink(body, text, minimum));
                }
            }
        }
    }
}
