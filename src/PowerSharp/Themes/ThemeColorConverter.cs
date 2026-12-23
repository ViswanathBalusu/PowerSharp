// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Themes;

/// <summary>
/// Replaces literal colors that are close to a theme color by references to it, with transforms that reproduce the literal within
/// <see cref="ReproductionDeltaE"/> (FR-THM-203), so that the deck follows a later change of theme. It looks at declared fills and
/// lines of shapes, table cells and backgrounds and at the fill of text; a color that no transform reproduces stays.
/// </summary>
internal sealed class ThemeColorConverter(EffectiveTheme theme, double maxDeltaE)
{
    /// <summary>How far, by CIEDE2000, a reference may be from the literal it replaces.</summary>
    internal const double ReproductionDeltaE = 0.5;

    /// <summary>The reference in place of a literal color, keeping its transparency; null when the color stays.</summary>
    internal ColorSpec? Convert(ColorSpec color)
    {
        if (color.Kind is ColorKind.Scheme or ColorKind.Unknown)
        {
            return null;
        }

        ColorTransform[] alpha = [.. color.Transforms.Where(IsAlpha)];
        ColorF target = theme.Resolve(color.WithTransforms(color.Transforms.Where(static transform => !IsAlpha(transform))));
        (SchemeColor slot, double distance) = theme.NearestSlot(target);
        if (distance > maxDeltaE)
        {
            return null;
        }

        var reference = ColorSpec.FromScheme(slot);
        if (ColorMetrics.DeltaE2000(theme.Resolve(reference), target) > ReproductionDeltaE)
        {
            double from = Luminance(theme.Resolve(reference));
            double to = Luminance(target);
            if (to < from && from > 0)
            {
                reference = reference.WithTransforms([new ColorTransform(ColorTransformKind.LuminanceModulation, Units(to / from))]);
            }
            else if (to > from && from < 1)
            {
                int modulation = Units((1 - to) / (1 - from));
                reference = reference.WithTransforms(
                    [new ColorTransform(ColorTransformKind.LuminanceModulation, modulation), new ColorTransform(ColorTransformKind.LuminanceOffset, Ratio.UnitsPerWhole - modulation)]);
            }

            if (ColorMetrics.DeltaE2000(theme.Resolve(reference), target) > ReproductionDeltaE)
            {
                return null;
            }
        }

        return alpha.Length == 0 ? reference : reference.WithTransforms([.. reference.Transforms, .. alpha]);
    }

    /// <summary>The fill with its literal colors replaced, or null when none is.</summary>
    internal Fill? Convert(Fill? fill)
    {
        switch (fill)
        {
            case SolidFill solid:
                return Convert(solid.Color) is { } color ? new SolidFill(color) : null;
            case GradientFill gradient:
                GradientStop[] stops = [.. gradient.Stops];
                bool changed = false;
                for (int i = 0; i < stops.Length; i++)
                {
                    if (Convert(stops[i].Color) is { } stop)
                    {
                        stops[i] = new GradientStop(stops[i].Position, stop);
                        changed = true;
                    }
                }

                return changed ? gradient with { Stops = stops } : null;
            case PatternFill pattern:
                ColorSpec? foreground = pattern.Foreground is { } f ? Convert(f) : null;
                ColorSpec? background = pattern.Background is { } b ? Convert(b) : null;
                return foreground is null && background is null
                    ? null
                    : pattern with { Foreground = foreground ?? pattern.Foreground, Background = background ?? pattern.Background };
            default:
                return null;
        }
    }

    /// <summary>Converts the colors of a shape and of its group members; <paramref name="changing"/> runs before the first change of a shape.</summary>
    internal void Convert(Shape shape, Action<Shape> changing, Action<Shape> changed)
    {
        bool touched = false;
        void Change(Action apply)
        {
            if (!touched)
            {
                changing(shape);
                touched = true;
            }

            apply();
        }

        ShapeFormat? format = shape switch
        {
            AutoShape auto => auto.Format,
            Connector connector => connector.Format,
            PictureFrame picture => picture.Format,
            _ => null,
        };
        if (format is not null)
        {
            if (Convert(format.Fill) is { } fill)
            {
                Change(() => format.Fill = fill);
            }

            if (format.Line?.Fill is { } declared && Convert(declared) is { } line)
            {
                Change(() => format.UpdateLine(properties => properties with { Fill = line }));
            }
        }

        if (shape is ITextBodyOwner { TextBody: { } body })
        {
            Convert(body, Change);
        }

        if (shape is Table table)
        {
            foreach (TableRow row in table.Rows)
            {
                foreach (TableCell cell in row.Cells)
                {
                    if (Convert(cell.Format.Fill) is { } fill)
                    {
                        Change(() => cell.Format.Fill = fill);
                    }

                    if (cell.TextBody is { } cellBody)
                    {
                        Convert(cellBody, Change);
                    }
                }
            }
        }

        if (touched)
        {
            changed(shape);
        }

        if (shape is GroupShape group)
        {
            if (Convert(group.Format.Fill) is { } fill)
            {
                changing(shape);
                group.Format.Fill = fill;
                changed(shape);
            }

            foreach (Shape member in new List<Shape>(group.Shapes))
            {
                Convert(member, changing, changed);
            }
        }
    }

    private void Convert(TextBody body, Action<Action> change)
    {
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            foreach (InlineItem item in paragraph.Items)
            {
                RunProperties? properties = item switch
                {
                    Run run => run.Properties,
                    TextField field => field.Properties,
                    _ => null,
                };
                if (properties is not null && Convert(properties.Fill) is { } fill)
                {
                    change(() => properties.Fill = fill);
                }
            }
        }
    }

    private static bool IsAlpha(ColorTransform transform)
    {
        return transform.Kind is ColorTransformKind.Alpha or ColorTransformKind.AlphaModulation or ColorTransformKind.AlphaOffset;
    }

    private static double Luminance(ColorF color)
    {
        return (Math.Max(color.R, Math.Max(color.G, color.B)) + Math.Min(color.R, Math.Min(color.G, color.B))) / 2.0;
    }

    private static int Units(double ratio)
    {
        return (int)Math.Round(Math.Clamp(ratio, 0, 1) * Ratio.UnitsPerWhole, MidpointRounding.AwayFromZero);
    }
}
