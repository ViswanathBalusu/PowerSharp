// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp;

// Stretching to another slide size (spec 40, FR-ENH-120, T40.17.02): the two axes scale independently, and what has no direction (font sizes,
// line widths, effect lengths) scales by the smaller factor. Picture crops are fractions of the image and stay.
public sealed partial class Presentation
{
    private void StretchSlides(SlideSize size)
    {
        SlideSize old = SlideSize;
        if (old.Width.Emu <= 0 || old.Height.Emu <= 0 || (old.Width == size.Width && old.Height == size.Height))
        {
            SlideSize = size;
            return;
        }

        ApplySlideScale(size, new SlideScale(size.Width.Emu, old.Width.Emu, size.Height.Emu, old.Height.Emu, 0, 0), lines: true);
    }

    private readonly partial record struct SlideScale
    {
        public void ApplyToLines(SlideBase page)
        {
            foreach (Shape shape in page.Shapes.Descendants().ToArray())
            {
                switch (shape)
                {
                    case AutoShape { FormatOrNull: { } format }:
                        ApplyTo(format);
                        break;
                    case Connector { FormatOrNull: { } format }:
                        ApplyTo(format);
                        break;
                    case PictureFrame { FormatOrNull: { } format }:
                        ApplyTo(format);
                        break;
                    case ZoomFrame { FormatOrNull: { } format }:
                        ApplyTo(format);
                        break;
                    case GroupShape { FormatOrNull: { Effects: EffectList effects } format }:
                        format.Effects = Scale(effects);
                        break;
                    case Table table:
                        ApplyTo(table);
                        break;
                    default:
                        break;
                }
            }
        }

        private void ApplyTo(ShapeFormat format)
        {
            if (format.Line is { Width: not null } line)
            {
                format.Line = Scale(line);
            }

            if (format.Effects is EffectList effects)
            {
                format.Effects = Scale(effects);
            }
        }

        private void ApplyTo(Table table)
        {
            for (int row = 0; row < table.Rows.Count; row++)
            {
                for (int column = 0; column < table.Columns.Count; column++)
                {
                    if (table[row, column].FormatOrNull is not { } format)
                    {
                        continue;
                    }

                    if (format.BorderLeft is { } left)
                    {
                        format.BorderLeft = Scale(left);
                    }

                    if (format.BorderRight is { } right)
                    {
                        format.BorderRight = Scale(right);
                    }

                    if (format.BorderTop is { } top)
                    {
                        format.BorderTop = Scale(top);
                    }

                    if (format.BorderBottom is { } bottom)
                    {
                        format.BorderBottom = Scale(bottom);
                    }

                    if (format.BorderDiagonalDown is { } down)
                    {
                        format.BorderDiagonalDown = Scale(down);
                    }

                    if (format.BorderDiagonalUp is { } up)
                    {
                        format.BorderDiagonalUp = Scale(up);
                    }
                }
            }
        }

        private LineProperties Scale(LineProperties line)
        {
            return line.Width is { } width ? line with { Width = Small(width) } : line;
        }

        private EffectList Scale(EffectList list)
        {
            SlideScale scale = this;
            return list with
            {
                Blur = list.Blur is { } blur ? blur with { Radius = scale.Small(blur.Radius) } : null,
                Glow = list.Glow is { } glow ? glow with { Radius = scale.Small(glow.Radius) } : null,
                InnerShadow = list.InnerShadow is { } inner ? inner with { BlurRadius = scale.Small(inner.BlurRadius), Distance = scale.Small(inner.Distance) } : null,
                OuterShadow = list.OuterShadow is { } outer ? outer with { BlurRadius = scale.Small(outer.BlurRadius), Distance = scale.Small(outer.Distance) } : null,
                PresetShadow = list.PresetShadow is { } preset ? preset with { Distance = scale.Small(preset.Distance) } : null,
                Reflection = list.Reflection is { } mirror ? mirror with { BlurRadius = scale.Small(mirror.BlurRadius), Distance = scale.Small(mirror.Distance) } : null,
                SoftEdge = list.SoftEdge is { } edge ? edge with { Radius = scale.Small(edge.Radius) } : null,
            };
        }

        private Length Small(Length value)
        {
            return Scaled(value, Numerator, Denominator);
        }
    }
}
