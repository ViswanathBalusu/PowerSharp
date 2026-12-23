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

/// <summary>Borders, diagonals, anchors, vertical text, clipping, transparency and right to left against PowerPoint (spec 13, TR-TBL-007).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-TBL-007")]
public sealed class BorderTextVisualTests
{
    private const string WithText = "table-render-borders-text";
    private const string WithoutText = "table-render-borders-notext";

    public TestContext TestContext { get; set; } = null!;

    // 14 points are 18.67 pixels, which PowerPoint fits to 19: correct text is 0.65 pixels to the left of PowerPoint's and 2.5% narrower. The limits lie around these values, because
    // around zero they would have to be so wide that text of 14.5 points, or a pixel to the right, passes.
    private static TextInkLimits MedianLimits { get; } = new() { ExpectedOffset = (-0.65, 0.4), Offset = 0.35, ExpectedSpread = 0.975, Spread = 0.025, Amount = 0.12, Color = 0.02, Shape = 0.855 };

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    [DataRow(1, DisplayName = "borders")]
    [DataRow(2, DisplayName = "diagonals")]
    [DataRow(3, DisplayName = "anchors")]
    [DataRow(4, DisplayName = "vertical text")]
    [DataRow(5, DisplayName = "overflowing word")]
    [DataRow(6, DisplayName = "transparency")]
    [DataRow(7, DisplayName = "right to left")]
    public void TheSlide_LooksAsInPowerPoint(int number)
    {
        using Presentation deck = PowerPointRenders.Deck(WithText);

        List<string> faults = Compare(deck, number);

        if (faults.Count > 0)
        {
            TableVisuals.WriteDiff(TestContext, "borders" + number.ToString(CultureInfo.InvariantCulture), PowerPointRenders.Render(deck.Slides[number - 1]), PowerPointRenders.Reference(WithText, number));
        }

        Assert.IsEmpty(faults, string.Join('\n', faults));
    }

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    [DataRow(3, "anchor")]
    [DataRow(4, "direction")]
    [DataRow(1, "size")]
    [DataRow(3, "bold")]
    [DataRow(3, "font")]
    [DataRow(3, "similar font")]
    [DataRow(3, "color")]
    [DataRow(3, "place")]
    [DataRow(7, "missing word")]
    public void AFaultOfTheText_IsFound(int number, string fault)
    {
        using Presentation deck = PowerPointRenders.Deck(WithText);
        foreach (TableCell cell in deck.Slides[number - 1].Shapes.Shapes.OfType<Table>().SelectMany(static table => table.Rows).SelectMany(static row => row.Cells))
        {
            TableVisuals.Spoil(cell, fault);
        }

        Assert.IsNotEmpty(Compare(deck, number));
    }

    private static List<string> Compare(Presentation deck, int number)
    {
        using Presentation blank = PowerPointRenders.Deck(WithoutText);
        RgbaImage reference = PowerPointRenders.Reference(WithoutText, number);
        RgbaImage ours = PowerPointRenders.Render(blank.Slides[number - 1]);
        IReadOnlyList<TextInkWord> words = TextInk.Compare(PowerPointRenders.Reference(WithText, number), reference, PowerPointRenders.Render(deck.Slides[number - 1]), ours);

        // An exception to the limit: the slide with transparency has 0.944 (PowerPoint 16.0 build 20625), because its shape and cells have most of their edges between two pixels, which
        // PowerPoint moves to a whole one.
        double ssim = number == 6 ? 0.94 : TableVisuals.SsimLimit;
        return
        [
            .. TableVisuals.FindFillFaults(reference, ours, 0, 0, PowerPointRenders.Width, PowerPointRenders.Height, TableVisuals.FillLimit, ssim),

            // The rounding to whole pixels goes along the lines, which run downwards in some cells of the slide with vertical text.
            .. PowerPointRenders.FindTextFaults(words, number == 4 ? MedianLimits with { Spread = 0.075 } : MedianLimits),
        ];
    }
}
