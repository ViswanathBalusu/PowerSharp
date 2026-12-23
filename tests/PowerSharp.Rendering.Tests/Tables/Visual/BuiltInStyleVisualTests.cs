// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Visual;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Tests.Tables.Visual;

/// <summary>
/// Every built-in style in every variant against PowerPoint (spec 13, RR-TBL-016, TR-TBL-002): the fills and borders of tables without text at the limits of
/// <see cref="TableVisuals.FindFillFaults"/>, and the text alone, which is the picture with text minus the one without, word by word.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("RR-TBL-016")]
public sealed class BuiltInStyleVisualTests
{
    private const string WithText = "table-render-styles";
    private const string WithoutText = "table-render-chrome";

    // The slides of Medium Style 2 - Accent 1, the default of PowerPoint, and of No Style, Table Grid (corpus/tables/builtin-styles/styles.txt).
    private const int DefaultStyle = 44;
    private const int TableGrid = 2;

    // The styles whose correct drawing does not reach the limit, by slide: Measured is the smallest value of their eight variants (PowerPoint 16.0 build 20625). All four have dark lines
    // of 1 pt around every cell on white or pale fills. PowerPoint draws such a line, 1.33 pixels, as one whole pixel; we cover the second one in part. That the widths are those of the
    // style is checked in the display list (BuiltInStyleBorderWidthTests). A style that is not here must reach TableVisuals.SsimLimit.
    private static readonly Dictionary<int, (string Style, double Measured, double Floor)> s_exceptions = new()
    {
        [2] = ("No Style, Table Grid", 0.9771, 0.976),
        [29] = ("Light Style 3", 0.9774, 0.976),
        [36] = ("Medium Style 1", 0.9790, 0.978),
        [57] = ("Medium Style 4", 0.9778, 0.976),
    };

    private static readonly string[] s_variants = ["default", "firstRow", "firstColumn", "lastRow", "lastColumn", "bandedRows", "bandedColumns", "all"];

    public TestContext TestContext { get; set; } = null!;

    public static IEnumerable<int> Slides => Enumerable.Range(1, 74);

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    [DynamicData(nameof(Slides))]
    public void EveryVariant_HasTheTextOfPowerPoint(int number)
    {
        using Presentation deck = PowerPointRenders.Deck(WithText);

        Check(number, WithText, CompareText(deck, number));
    }

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    [DynamicData(nameof(Slides))]
    public void EveryVariant_WithoutText_HasTheFillsAndBordersOfPowerPoint(int number)
    {
        using Presentation deck = PowerPointRenders.Deck(WithoutText);

        Check(number, WithoutText, CompareFills(deck, number));
    }

    /// <summary>An exception names the style of its slide, lies below the general limit, and has a floor just below what was measured.</summary>
    [TestMethod]
    public void EveryException_IsNamedAndMeasured()
    {
        string[] styles = File.ReadAllLines(PowerSharp.Tests.Diagnostics.RepositoryFiles.Path("corpus/tables/builtin-styles/styles.txt"));
        foreach ((int number, (string style, double measured, double floor)) in s_exceptions)
        {
            Assert.AreEqual(styles[number - 1].Split('|')[1], style);
            Assert.IsLessThan(TableVisuals.SsimLimit, measured, style);
            Assert.IsInRange(0.975, measured, floor, style);
        }
    }

    // The comparison must be able to fail. The faults are as small as a reader can notice: half a point, a dark gray for black, one pixel.
    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    [DataRow("size")]
    [DataRow("bold")]
    [DataRow("font")]
    [DataRow("similar font")]
    [DataRow("color")]
    [DataRow("gray")]
    [DataRow("place")]
    [DataRow("missing word")]
    public void AFaultOfTheText_IsFound(string fault)
    {
        foreach (int number in (int[])[DefaultStyle, TableGrid])
        {
            using Presentation deck = PowerPointRenders.Deck(WithText);
            foreach (TableCell cell in Tables(deck, number).SelectMany(static table => table.Rows).SelectMany(static row => row.Cells))
            {
                TableVisuals.Spoil(cell, fault);
            }

            Assert.IsNotEmpty(CompareText(deck, number).SelectMany(static variant => variant), $"slide {number}");
        }
    }

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    [DataRow("first row")]
    [DataRow("banded rows")]
    [DataRow("fill")]
    [DataRow("thick border")]
    [DataRow("no border")]
    public void AFaultOfTheFillsOrBorders_IsFound(string fault)
    {
        // One border that is too thick shows with the black lines of the grid. Between the white lines and pale fills of the default style, 22 of 255 apart, it stays within the limits; BuiltInStyleBorderWidthTests finds it there.
        int number = fault == "thick border" ? TableGrid : DefaultStyle;
        using Presentation deck = PowerPointRenders.Deck(WithoutText);
        foreach (Table table in Tables(deck, number))
        {
            switch (fault)
            {
                case "first row":
                    table.Options = table.Options with { FirstRow = !table.Options.FirstRow };
                    break;
                case "banded rows":
                    table.Options = table.Options with { BandedRows = !table.Options.BandedRows };
                    break;
                case "fill":
                    // The fill of the style is E9EBF5 or CFD5EA.
                    table[1, 1].Format.Fill = Fill.Solid(ColorSpec.FromSrgb(0xD3, 0xD5, 0xEA));
                    break;
                case "thick border":
                    table[2, 2].Format.BorderTop = new LineProperties(Length.FromPoints(2.25), fill: Fill.Solid(ColorSpec.FromSrgb(0, 0, 0)));
                    break;
                default:
                    table[1, 1].Format.BorderTop = new LineProperties(Length.FromPoints(1), fill: Fill.None);
                    break;
            }
        }

        IReadOnlyList<string>[] faults = CompareFills(deck, number);

        // The variant with the default flags shows every one of these faults.
        Assert.IsNotEmpty(faults[0]);
    }

    private static IEnumerable<Table> Tables(Presentation deck, int number)
    {
        return deck.Slides[number - 1].Shapes.Shapes.OfType<Table>();
    }

    // The words of each variant.
    private static IReadOnlyList<string>[] CompareText(Presentation deck, int number)
    {
        using Presentation blank = PowerPointRenders.Deck(WithoutText);
        IReadOnlyList<TextInkWord> words = TextInk.Compare(
            PowerPointRenders.Reference(WithText, number),
            PowerPointRenders.Reference(WithoutText, number),
            PowerPointRenders.Render(deck.Slides[number - 1]),
            PowerPointRenders.Render(blank.Slides[number - 1]));
        ILookup<int, TextInkWord> variants = words.ToLookup(static word => ((((word.X * 3 / 4) - 8) / 236) + (word.Y >= 390 ? 4 : 0)));
        return [.. Enumerable.Range(0, 8).Select(variant => PowerPointRenders.FindTextFaults([.. variants[variant]], PowerPointRenders.MedianTextLimits))];
    }

    private static IReadOnlyList<string>[] CompareFills(Presentation deck, int number)
    {
        RgbaImage reference = PowerPointRenders.Reference(WithoutText, number);
        RgbaImage ours = PowerPointRenders.Render(deck.Slides[number - 1]);
        double limit = s_exceptions.TryGetValue(number, out (string Style, double Measured, double Floor) exception) ? exception.Floor : TableVisuals.SsimLimit;
        return
        [
            .. Enumerable.Range(0, 8).Select(variant =>
            {
                (int left, int top) = ((8 + (236 * (variant % 4))) * 4 / 3, (32 + (260 * (variant / 4))) * 4 / 3);
                return TableVisuals.FindFillFaults(reference, ours, left, top, Math.Min(236 * 4 / 3, PowerPointRenders.Width - left), 130 * 4 / 3, TableVisuals.FillLimit, limit);
            }),
        ];
    }

    private void Check(int number, string feature, IReadOnlyList<string>[] faults)
    {
        string[] wrong = [.. faults.SelectMany((list, variant) => list.Take(5).Select(fault => s_variants[variant] + ": " + fault))];
        if (wrong.Length > 0)
        {
            using Presentation deck = PowerPointRenders.Deck(feature);
            TableVisuals.WriteDiff(TestContext, feature + "-" + number.ToString(CultureInfo.InvariantCulture), PowerPointRenders.Render(deck.Slides[number - 1]), PowerPointRenders.Reference(feature, number));
        }

        Assert.IsEmpty(wrong, $"{string.Join('\n', wrong)}\nWhen only header or banded variants differ, look at the region precedence (spec 13 section 6.3).");
    }
}
