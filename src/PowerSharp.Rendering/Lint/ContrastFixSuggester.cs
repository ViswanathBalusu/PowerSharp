// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Formatting;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Lint;

/// <summary>
/// What clears a PSL3823 finding (spec 10 FR-FMT-431): for text on a filled shape the nearest variant of a theme color that gives the text
/// enough contrast, as the new fill; otherwise, or when no fill can serve every run, such a color for the text.
/// </summary>
internal static class ContrastFixSuggester
{
    // The tints and shades that the color pickers offer: luminance modulation and offset in percent.
    private static readonly (int Modulation, int Offset)[] s_variants = [(100, 0), (75, 0), (50, 0), (25, 0), (20, 80), (40, 60), (60, 40)];

    private static readonly SchemeColor[] s_slots =
    [
        SchemeColor.Dark1, SchemeColor.Light1, SchemeColor.Dark2, SchemeColor.Light2,
        SchemeColor.Accent1, SchemeColor.Accent2, SchemeColor.Accent3, SchemeColor.Accent4, SchemeColor.Accent5, SchemeColor.Accent6,
    ];

    /// <summary>Gets the WCAG 2.2 contrast ratio of a text color, composed over a background by its alpha, against that background.</summary>
    internal static double Ratio(ColorF text, ColorF background)
    {
        var shown = new ColorF(
            (text.R * text.A) + (background.R * (1 - text.A)),
            (text.G * text.A) + (background.G * (1 - text.A)),
            (text.B * text.A) + (background.B * (1 - text.A)),
            1);
        double a = Luminance(shown);
        double b = Luminance(background);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    /// <summary>Gets the ratio of a run: that against all but the worst tenth of its backgrounds, which are mostly edges.</summary>
    internal static double Ratio(TextRunMeasurement run)
    {
        return RatioWith(run, run.Color);
    }

    /// <summary>Gets the ratio that a run would have with another color.</summary>
    internal static double RatioWith(TextRunMeasurement run, ColorF color)
    {
        double[] ratios = [.. run.Backgrounds.Select(sample => Ratio(color, sample))];
        Array.Sort(ratios);
        return ratios[ratios.Length / 10];
    }

    /// <summary>Gets the ratio that a run needs: large text, of 18 points or of 14 points and bold, needs less.</summary>
    internal static double Required(TextRunMeasurement run, double normal, double large)
    {
        return run.FontSizePoints >= 18 || (run.IsBold && run.FontSizePoints >= 14) ? large : normal;
    }

    /// <summary>Suggests the operations for the runs of one element that lack contrast.</summary>
    /// <param name="shape">The shape of the element, or <see langword="null"/> for a part of a table or diagram.</param>
    /// <param name="runs">All runs of the element.</param>
    /// <param name="failing">The runs that lack contrast.</param>
    /// <param name="required">The ratio that a run needs.</param>
    /// <param name="theme">The theme of the slide.</param>
    internal static IReadOnlyList<DeckOperation> Suggest(
        Shape? shape, IReadOnlyList<TextRunMeasurement> runs, IReadOnlyList<TextRunMeasurement> failing, Func<TextRunMeasurement, double> required, EffectiveTheme theme)
    {
        (ColorSpec Spec, ColorF Color)[] candidates = [.. Candidates(theme)];
        if (shape is AutoShape { } filled && ElementRef.TryOf(filled, out ElementRef? reference) && filled.GetEffectiveFormat().Fill.Value is SolidFill solid)
        {
            ColorF current = theme.Resolve(solid.Color);
            (ColorSpec Spec, ColorF Color)? fill = candidates
                .Where(candidate => runs.All(run => Ratio(run.Color, candidate.Color) >= required(run)))
                .OrderBy(candidate => Distance(candidate.Color, current))
                .Cast<(ColorSpec, ColorF)?>()
                .FirstOrDefault();
            if (current.A >= 1 && fill is { } chosen)
            {
                return [new SetFillOperation { Targets = [reference.ToString()], Fill = FillOf(chosen.Spec) }];
            }
        }

        var colors = new List<(ColorSpec Spec, ColorF Color)>(candidates)
        {
            (ColorSpec.FromSrgb(0, 0, 0), new ColorF(0, 0, 0, 1)),
            (ColorSpec.FromSrgb(255, 255, 255), new ColorF(1, 1, 1, 1)),
        };
        ColorF text = failing[0].Color;
        (ColorSpec Spec, ColorF Color)? best = colors
            .Where(candidate => failing.All(run => RatioWith(run, candidate.Color) >= required(run)))
            .OrderBy(candidate => Distance(candidate.Color, text))
            .Cast<(ColorSpec, ColorF)?>()
            .FirstOrDefault();
        return best is { } picked
            ?
            [
                new FormatTextOperation
                {
                    Targets = [.. failing.Take(64).Select(static run => run.Ref.ToString())],
                    Format = new RunFormatJson { Color = ColorValueJson.FromColor(picked.Spec) },
                },
            ]
            : [];
    }

    /// <summary>Gets the colors of the theme with the tints and shades that the color pickers offer.</summary>
    internal static IEnumerable<(ColorSpec Spec, ColorF Color)> Candidates(EffectiveTheme theme)
    {
        foreach (SchemeColor slot in s_slots)
        {
            foreach ((int modulation, int offset) in s_variants)
            {
                var spec = ColorSpec.FromScheme(slot);
                if (modulation != 100)
                {
                    var transforms = new List<ColorTransform> { ColorTransform.LuminanceModulation(Primitives.Ratio.FromPercent(modulation)) };
                    if (offset != 0)
                    {
                        transforms.Add(ColorTransform.LuminanceOffset(Primitives.Ratio.FromPercent(offset)));
                    }

                    spec = spec.WithTransforms(transforms);
                }

                yield return (spec, theme.Resolve(spec) with { A = 1 });
            }
        }
    }

    private static FillSpecJson FillOf(ColorSpec color)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            ColorLiteralJson.Write(writer, color);
        }

        var reader = new Utf8JsonReader(buffer.WrittenSpan);
        return new FillSpecJson(JsonElement.ParseValue(ref reader));
    }

    private static double Distance(ColorF a, ColorF b)
    {
        return ((a.R - b.R) * (a.R - b.R)) + ((a.G - b.G) * (a.G - b.G)) + ((a.B - b.B) * (a.B - b.B));
    }

    private static double Luminance(ColorF color)
    {
        return (0.2126 * Linear(color.R)) + (0.7152 * Linear(color.G)) + (0.0722 * Linear(color.B));

        static double Linear(float channel)
        {
            double value = Math.Clamp(channel, 0f, 1f);
            return value <= 0.04045 ? value / 12.92 : DeterministicMath.Pow((value + 0.055) / 1.055, 2.4);
        }
    }
}
