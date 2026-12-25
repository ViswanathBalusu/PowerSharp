// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Tables;
using static PowerSharp.Tests.Tables.TableEditFixtures;

namespace PowerSharp.Tests.Tables.Effective;

/// <summary>Tables with a custom style whose values tell the parts apart.</summary>
internal static class TableStyleFixtures
{
    internal static (Table Table, TableStyle Style) Add(Presentation presentation, int rows, int columns, TableOptions options = default)
    {
        Table table = TableEditFixtures.Add(presentation, rows, columns);
        TableStyle style = presentation.TableStyles.AddCustom("Probe");
        table.Style = new TableStyleIdReference(style.StyleId);
        table.Options = options;
        return (table, style);
    }

    internal static ColorSpec Color(byte value)
    {
        return ColorSpec.FromSrgb(value, value, value);
    }

    internal static LineProperties Line(byte value)
    {
        return LineProperties.Solid(Color(value), new Length(12_700));
    }

    internal static StyledLine Styled(byte value)
    {
        return new DirectStyledLine(Line(value));
    }

    /// <summary>All eight lines of a part: left, right, top, bottom, insideH, insideV, tl2br, tr2bl are value to value + 7.</summary>
    internal static TableBorderStyle Borders(byte value)
    {
        return new TableBorderStyle(
            Styled(value), Styled((byte)(value + 1)), Styled((byte)(value + 2)), Styled((byte)(value + 3)),
            Styled((byte)(value + 4)), Styled((byte)(value + 5)), Styled((byte)(value + 6)), Styled((byte)(value + 7)));
    }

    internal static TableStylePart Part(TableBorderStyle? borders = null, byte? fill = null, TableCellTextStyle? text = null)
    {
        StyledFill? styled = fill is { } value ? new DirectStyledFill(Fill.Solid(Color(value))) : null;
        return new TableStylePart(text, new TableCellStyle(borders, styled, null));
    }

    /// <summary>The gray level of a solid line, or null for no border.</summary>
    internal static byte? Gray(EffectiveValue<LineProperties?> border)
    {
        return border.Value is { Fill: SolidFill solid } ? solid.Color.Srgb.R : null;
    }

    internal static byte? Gray(EffectiveValue<Fill> fill)
    {
        return fill.Value is SolidFill solid ? solid.Color.Srgb.R : null;
    }
}
