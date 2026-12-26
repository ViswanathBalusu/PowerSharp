// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Lint.Equations;
using PowerSharp.AgentInterface.Lint.Writing;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Equations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Equations;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Equations;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Lint;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>The rules about equations that need layout (spec 19 section 12.4, FR-MTH-407): PSL1901 and PSL1904.</summary>
internal static class MathLayoutRules
{
    internal static ILintRule[] Create(ILayoutMeasurement measurement)
    {
        return [new DegradedMathRule(measurement), new WideEquationRule(measurement)];
    }

    /// <summary>PSL1901: no font with a <c>MATH</c> table lays the equation out: neither its own nor one of the fallback list.</summary>
    private sealed class DegradedMathRule(ILayoutMeasurement measurement) : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL1901", LintRuleTarget.Slide, requiresLayout: true);

        public void Check(LintContext context)
        {
            IFontProvider fonts = FontResolutionRules.GetFonts(context, measurement);
            var provider = new MathInlineObjectProvider(fonts);
            Lazy<string?> available = new(() => FindMathFont(fonts), isThreadSafe: false);
            foreach ((_, MathItem item) in CoreMathRules.Equations(context))
            {
                (string family, MathFontSelection selection) = provider.SelectFont(item);
                if (!selection.IsDegraded)
                {
                    continue;
                }

                var reference = ElementRef.Of(item);
                context.Report(
                    reference,
                    "It asks for {font}, and the font that draws it is {used}.",
                    [new LintValue("font", family), new LintValue("used", selection.TextFace?.FamilyName ?? "none")],
                    available.Value is { } font ? [new SetMathFormatOperation { Target = reference.ToString(), Font = font }] : []);
            }
        }

        // A math font that is there but not on the fallback list, by name.
        private static string? FindMathFont(IFontProvider fonts)
        {
            IEnumerable<string> families = fonts is FontProvider own
                ? own.GetMathFamilies()
                : fonts.GetFamilies().Select(static family => family.Name).Where(MathDefaults.IsMathFont).Order(StringComparer.Ordinal);
            return families.FirstOrDefault(family => fonts.Resolve(new FontRequest(family)).Face is { } face && MathFontData.Create(face) is not null);
        }
    }

    /// <summary>PSL1904: an equation that is wider than the lines of its paragraph. Lines do not divide an equation in text, and display math breaks only at some operators.</summary>
    private sealed class WideEquationRule(ILayoutMeasurement measurement) : ILintRule
    {
        private const string MinimumSize = "minFontSize";
        private const float Tolerance = 0.5f;

        public LintRuleDescriptor Descriptor { get; } = new(
            "PSL1904",
            LintRuleTarget.Slide,
            [new LintThreshold(MinimumSize, 10, 1, 400, "The smallest font size, in points, that a suggestion gives an equation.")],
            requiresLayout: true);

        public void Check(LintContext context)
        {
            IFontProvider fonts = FontResolutionRules.GetFonts(context, measurement);
            var provider = new MathInlineObjectProvider(fonts);
            foreach ((_, TextBody body) in TextRules.Bodies(context))
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                if (!body.Paragraphs.Any(static paragraph => paragraph.Items.Any(static item => item is MathItem)) || TextFrame.Of(body, context.CancellationToken) is not { } frame)
                {
                    continue;
                }

                var builder = new TextLayoutInputBuilder(measurer: provider);
                TextLayoutInput input = builder.Build(body, frame.TextRectangle, frame.ShapeRotationDegrees);
                TextBoxSettings box = frame.Cell is { } cell ? cell.ApplyTo(input.Box) : input.Box;
                if (!box.Wrap)
                {
                    // The lines of such a text have no width to keep to.
                    continue;
                }

                // Normal autofit shrinks equations with the text.
                float scale = body.GetEffective().Autofit is Autofit.Normal && frame.Cell is null
                    ? TextLayoutEngine.Layout(input, fonts, cancellationToken: context.CancellationToken).Autofit?.FontScale ?? 1
                    : 1;

                // The builder knows the insets of the body; a table cell has its own.
                float more = input.Box.InsetLeftPt + input.Box.InsetRightPt - box.InsetLeftPt - box.InsetRightPt;
                foreach (InlineObjectSource source in builder.ObjectSources)
                {
                    if (source.Item is MathItem item)
                    {
                        Check(context, provider, source, item, more, scale);
                    }
                }
            }
        }

        private static void Check(LintContext context, MathInlineObjectProvider provider, InlineObjectSource source, MathItem item, float more, float scale)
        {
            float area = Math.Max(0, source.AvailableWidthPt + more);
            if (!IsWider(provider, source, item, area, scale))
            {
                return;
            }

            float width = provider.Measure(item, source.Surrounding, source.AvailableWidthPt).WidthPt * scale;
            var reference = ElementRef.Of(item);
            context.Report(
                reference,
                "It is {width} points wide, and its lines are {available}.",
                [new LintValue("width", Math.Round((double)width, 1)), new LintValue("available", Math.Round((double)area, 1))],
                Fix(context, provider, source, item, area) is { } size ? [new SetMathFormatOperation { Target = reference.ToString(), Size = size }] : []);
        }

        // Display math is as wide as its paragraph when it has room there.
        private static bool IsWider(MathInlineObjectProvider provider, InlineObjectSource source, MathItem item, float area, float scale)
        {
            float width = provider.Measure(item, source.Surrounding, source.AvailableWidthPt).WidthPt;
            return !(item.IsDisplay && width <= source.AvailableWidthPt) && width * scale > area + Tolerance;
        }

        // The largest size, in half points, at which the equation has room without the help of autofit, which may shrink less afterwards.
        private static double? Fix(LintContext context, MathInlineObjectProvider provider, InlineObjectSource source, MathItem item, float area)
        {
            Length surrounding = source.Surrounding.Size;
            double largest = MathViewBuilder.Walk(item.Content).OfType<MathRun>()
                .Select(run => (run.DeclaredDrawingProperties?.Size ?? surrounding).ToPoints())
                .DefaultIfEmpty(0).Max();
            var trial = MathItem.FromContent(item.Content.Clone());
            int low = (int)Math.Ceiling(context.GetThreshold(MinimumSize) * 2);
            int found = FitHelpers.FindLast(low, (int)Math.Ceiling(largest * 2) - 1, size =>
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                var points = Length.FromPoints(size / 2.0);
                trial.ApplyFormat(properties => properties.Size = points);
                return !IsWider(provider, source, trial, area, 1);
            });
            return found < low ? null : found / 2.0;
        }
    }
}
#pragma warning restore PSR003
