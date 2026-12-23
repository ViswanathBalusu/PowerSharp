// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Tables.Visual;

/// <summary>Borders, diagonals, anchors, vertical text, clipping, transparency and right to left against PowerPoint (spec 13, TR-TBL-007).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-TBL-007")]
public sealed class BorderTextVisualTests
{
    public TestContext TestContext { get; set; } = null!;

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
        using Presentation deck = TableVisuals.Deck("table-render-borders-text");
        double[] reference = TableVisuals.Reference("table-render-borders-text-reference", number);
        double[] ours = TableVisuals.Render(deck.Slides[number - 1]);

        double score = TableVisuals.Ssim(ours, reference, 0, 0, TableVisuals.Width, TableVisuals.Height);

        if (score < 0.98)
        {
            TableVisuals.WriteDiff(TestContext, "borders" + number.ToString(CultureInfo.InvariantCulture), ours, reference);
        }

        TableVisuals.Judge(score, 0.90, string.Create(CultureInfo.InvariantCulture, $"SSIM {score:F4}"));
    }
}
