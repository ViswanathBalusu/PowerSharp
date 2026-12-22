// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.AgentInterface.Lint.Rules;

/// <summary>
/// PSL4002 (spec 40 FR-ENH-102, FR-ENH-910): an effective fill, line or text color that is farther than the tolerance of the brand kit
/// (CIEDE2000) from every palette color. A color that the document writes as a theme color follows the theme and is never reported. It
/// reports nothing without a kit or when the kit has no palette.
/// </summary>
internal sealed class PaletteRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL4002", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        if (context.Options.BrandKit is not { Palette.Count: > 0 } kit || !ElementRef.TryOf(context.Slide, out ElementRef? slide))
        {
            return;
        }

        EffectiveTheme theme = context.Slide.GetEffectiveTheme();
        var palette = new ColorF[kit.Palette.Count];
        for (int i = 0; i < palette.Length; i++)
        {
            palette[i] = theme.Resolve(kit.Palette[i]);
        }

        foreach (Shape shape in BrandContent.Shapes(context.Slide))
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            ElementRef shapeRef = shape.Id == 0 ? slide : slide.Append(RefStep.Shape(shape.Id));
            var reported = new HashSet<(ElementRef, string)>();
            if (shape is AutoShape or Connector)
            {
                (Fill? fill, LineProperties? line) = StyleContributor.FormatOf(shape, theme);
                Check(shapeRef, "fill", fill);
                Check(shapeRef, "line", line?.Fill);
            }

            foreach ((_, EffectiveRunProperties run, ElementRef target) in BrandContent.Text(shape, shapeRef))
            {
                Check(target, "text", run.Fill);
            }

            void Check(ElementRef target, string use, Fill? fill)
            {
                switch (fill)
                {
                    case SolidFill solid:
                        CheckColor(target, use, solid.Color);
                        break;
                    case GradientFill gradient:
                        foreach (GradientStop stop in gradient.Stops)
                        {
                            CheckColor(target, use, stop.Color);
                        }

                        break;
                    case PatternFill pattern:
                        CheckColor(target, use, pattern.Foreground);
                        CheckColor(target, use, pattern.Background);
                        break;
                    default:
                        break;
                }
            }

            void CheckColor(ElementRef target, string use, ColorSpec? color)
            {
                if (color is not { } spec || spec.Kind == ColorKind.Scheme)
                {
                    return;
                }

                ColorF resolved = theme.Resolve(spec);
                int nearest = 0;
                double deltaE = double.PositiveInfinity;
                for (int i = 0; i < palette.Length; i++)
                {
                    double distance = ColorMetrics.DeltaE2000(resolved, palette[i]);
                    if (distance < deltaE)
                    {
                        (nearest, deltaE) = (i, distance);
                    }
                }

                if (deltaE <= kit.ColorTolerance)
                {
                    return;
                }

                string hex = Hex(resolved);
                if (reported.Add((target, use + hex)))
                {
                    context.Report(
                        target,
                        "The {use} color {color} is {deltaE} from the nearest palette color {nearest}.",
                        [new LintValue("use", use), new LintValue("color", hex), new LintValue("deltaE", Math.Round(deltaE, 2)), new LintValue("nearest", Hex(palette[nearest]))]);
                }
            }
        }
    }

    private static string Hex(ColorF color)
    {
        return string.Create(CultureInfo.InvariantCulture, $"#{Channel(color.R):X2}{Channel(color.G):X2}{Channel(color.B):X2}");
    }

    private static int Channel(float value)
    {
        return (int)Math.Round(Math.Clamp(value, 0f, 1f) * 255.0, MidpointRounding.AwayFromZero);
    }
}
