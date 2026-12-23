// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Formatting;
using PowerSharp.Rendering.Tests.Tables;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Tables;

/// <summary>
/// The width of every border that is drawn for the built-in styles against the definition of the style (spec 13 sections 6.2 to 6.4). The comparison of pictures (RR-TBL-016) does not see
/// a white line on a pale fill that is a point too wide; this one does not depend on pixels. <c>BuiltInTableStyleConformanceTests</c> compares the definitions with those of PowerPoint.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("RR-TBL-005")]
[Requirement("RR-TBL-016")]
public sealed class BuiltInStyleBorderWidthTests
{
    private const int Size = 5;
    private const double CellWidth = 60;
    private const double CellHeight = 40;
    private const double ThinnestCell = 10;

    // The list of the drawing has two decimals.
    private const double Tolerance = 0.025;

    private static readonly TableOptions s_none = new() { FirstRow = false, BandedRows = false };

    private static readonly TableOptions[] s_variants =
    [
        s_none,
        s_none with { FirstRow = true, BandedRows = true },
        s_none with { FirstRow = true },
        s_none with { FirstColumn = true },
        s_none with { LastRow = true },
        s_none with { LastColumn = true },
        s_none with { BandedRows = true },
        s_none with { BandedColumns = true },
        s_none with { FirstRow = true, LastRow = true, FirstColumn = true, LastColumn = true, BandedRows = true, BandedColumns = true },
    ];

    public static IEnumerable<BuiltInTableStyle> Styles => Enum.GetValues<BuiltInTableStyle>();

    [TestMethod]
    [DynamicData(nameof(Styles))]
    public void EveryBorder_HasTheWidthOfTheDefinition(BuiltInTableStyle style)
    {
        foreach (TableOptions options in s_variants)
        {
            using TableTestDeck deck = new();
            Table table = Add(deck, style, options);

            List<string> faults = FindFaults(deck, table);

            Assert.IsEmpty(faults, $"{options}\n{string.Join('\n', faults)}");
        }
    }

    // The fault that the pictures do not show: one white border of the default style, 1 pt wide, drawn with 2.25 pt.
    [TestMethod]
    public void AWhiteBorderThatIsTooThick_IsFound()
    {
        using TableTestDeck deck = new();
        Table table = Add(deck, BuiltInTableStyle.MediumStyle2Accent1, s_variants[1]);
        double?[] expected = Expected(deck, table);
        table[1, 2].Format.BorderBottom = new LineProperties(Primitives.Length.FromPoints(2.25), fill: Fill.Solid(Primitives.Colors.ColorSpec.FromSrgb(255, 255, 255)));

        Assert.HasCount(1, Compare(expected, Drawn(deck)));
    }

    private static Table Add(TableTestDeck deck, BuiltInTableStyle style, TableOptions options)
    {
        Table table = deck.Add([.. Enumerable.Repeat(CellWidth, Size)], [.. Enumerable.Repeat(CellHeight, Size)]);
        table.Style = new BuiltInTableStyleReference(style);
        table.Options = options;
        return table;
    }

    private static List<string> FindFaults(TableTestDeck deck, Table table)
    {
        return Compare(Expected(deck, table), Drawn(deck));
    }

    private static List<string> Compare(double?[] expected, double?[] drawn)
    {
        List<string> faults = [];
        for (int i = 0; i < expected.Length; i++)
        {
            if (expected[i].HasValue != drawn[i].HasValue || Math.Abs((expected[i] ?? 0) - (drawn[i] ?? 0)) > Tolerance)
            {
                string place = i < Size * (Size + 1) ? $"horizontal line {i / Size}, column {i % Size}" : $"vertical line {(i / Size) - Size - 1}, row {i % Size}";
                faults.Add($"{place}: {drawn[i]?.ToString(CultureInfo.InvariantCulture) ?? "nothing"} instead of {expected[i]?.ToString(CultureInfo.InvariantCulture) ?? "nothing"}");
            }
        }

        return faults;
    }

    private static int Horizontal(int line, int column)
    {
        return (line * Size) + column;
    }

    private static int Vertical(int line, int row)
    {
        return ((Size + 1 + line) * Size) + row;
    }

    // The width at the middle of each side of each cell, from the display list. A single line is a stroke; a double line is two thin fills, whose outer edges count.
    private static double?[] Drawn(TableTestDeck deck)
    {
        (double Low, double High)?[] bands = new (double, double)?[2 * Size * (Size + 1)];
        foreach (string[] item in TableDrawing.List(TableDrawing.Build(deck)).Select(static item => item.Split(' ')).Where(static item => item[0] is "line" or "fill"))
        {
            double[] values = [.. item.Skip(1).Take(item[0] == "line" ? 5 : 4).Select(static value => double.Parse(value, CultureInfo.InvariantCulture))];
            (double x, double y) = (values[0] - 100, values[1] - 50);
            if (item[0] == "line")
            {
                double half = values[4] / 2;
                bool horizontal = values[1] == values[3];
                Assert.IsTrue(horizontal || values[0] == values[2], string.Join(' ', item));
                if (horizontal)
                {
                    Add(true, x, values[2] - 100, y - half, y + half, false);
                }
                else
                {
                    Add(false, y, values[3] - 50, x - half, x + half, false);
                }
            }
            else if (values[3] < ThinnestCell)
            {
                Add(true, x, x + values[2], y, y + values[3], true);
            }
            else if (values[2] < ThinnestCell)
            {
                Add(false, y, y + values[3], x, x + values[2], true);
            }
        }

        return [.. bands.Select(static band => band is { } both ? both.High - both.Low : (double?)null)];

        void Add(bool horizontal, double from, double to, double low, double high, bool isPart)
        {
            (double step, double across) = horizontal ? (CellWidth, CellHeight) : (CellHeight, CellWidth);
            int line = (int)Math.Round((low + high) / 2 / across);
            if (!isPart)
            {
                Assert.AreEqual(line * across, (low + high) / 2, Tolerance);
            }

            for (int i = 0; i < Size; i++)
            {
                double middle = (i + 0.5) * step;
                if (middle > from && middle < to)
                {
                    int index = horizontal ? Horizontal(line, i) : Vertical(line, i);
                    Assert.IsTrue(isPart || bands[index] is null, "A border is drawn twice.");
                    bands[index] = bands[index] is { } other ? (Math.Min(low, other.Low), Math.Max(high, other.High)) : (low, high);
                }
            }
        }
    }

    // The regions from the lowest to the highest precedence, each writing its lines over those before it. Within a level the cells go in reading order, so that the cell below or right of
    // a shared side has the last word.
    private static double?[] Expected(TableTestDeck deck, Table table)
    {
        double?[] widths = new double?[2 * Size * (Size + 1)];
        TableStyle style = deck.Presentation.TableStyles.EnsureBuiltIn(((BuiltInTableStyleReference)table.Style).Style);
        IReadOnlyList<LineProperties> themeLines = deck.Presentation.Masters[0].Theme.Formats.LineStyles;
        TableOptions options = table.Options;
        const int Last = Size - 1;
        (int firstRow, int lastRow) = (options.FirstRow ? 1 : 0, options.LastRow ? Last - 1 : Last);
        (int firstColumn, int lastColumn) = (options.FirstColumn ? 1 : 0, options.LastColumn ? Last - 1 : Last);
        Write(TableRegion.WholeTable, 0, 0, Last, Last);
        for (int column = firstColumn; options.BandedColumns && column <= lastColumn; column++)
        {
            Write((column - firstColumn) % 2 == 0 ? TableRegion.Band1Vertical : TableRegion.Band2Vertical, 0, column, Last, column);
        }

        for (int row = firstRow; options.BandedRows && row <= lastRow; row++)
        {
            Write((row - firstRow) % 2 == 0 ? TableRegion.Band1Horizontal : TableRegion.Band2Horizontal, row, 0, row, Last);
        }

        WriteWhen(options.LastColumn, TableRegion.LastColumn, 0, Last, Last, Last);
        WriteWhen(options.FirstColumn, TableRegion.FirstColumn, 0, 0, Last, 0);
        WriteWhen(options.LastRow, TableRegion.LastRow, Last, 0, Last, Last);
        WriteWhen(options.FirstRow, TableRegion.FirstRow, 0, 0, 0, Last);
        WriteWhen(options.LastRow && options.LastColumn, TableRegion.SouthEastCell, Last, Last, Last, Last);
        WriteWhen(options.LastRow && options.FirstColumn, TableRegion.SouthWestCell, Last, 0, Last, 0);
        WriteWhen(options.FirstRow && options.LastColumn, TableRegion.NorthEastCell, 0, Last, 0, Last);
        WriteWhen(options.FirstRow && options.FirstColumn, TableRegion.NorthWestCell, 0, 0, 0, 0);
        return widths;

        void WriteWhen(bool isOn, TableRegion region, int top, int left, int bottom, int right)
        {
            if (isOn)
            {
                Write(region, top, left, bottom, right);
            }
        }

        void Write(TableRegion region, int top, int left, int bottom, int right)
        {
            if (style[region]?.Cell?.Borders is not { } borders)
            {
                return;
            }

            for (int row = top; row <= bottom; row++)
            {
                for (int column = left; column <= right; column++)
                {
                    Set(Horizontal(row, column), row == top ? borders.Top : borders.InsideHorizontal);
                    Set(Vertical(column, row), column == left ? borders.Left : borders.InsideVertical);
                    Set(Horizontal(row + 1, column), row == bottom ? borders.Bottom : borders.InsideHorizontal);
                    Set(Vertical(column + 1, row), column == right ? borders.Right : borders.InsideVertical);
                }
            }
        }

        void Set(int index, StyledLine? line)
        {
            if (line is not null)
            {
                LineProperties? properties = line is ReferencedStyledLine reference ? (reference.Index == 0 ? null : themeLines[reference.Index - 1]) : ((DirectStyledLine)line).Line;
                widths[index] = properties?.Fill is null or NoFill ? null : properties.Width!.Value.ToPoints();
            }
        }
    }
}
