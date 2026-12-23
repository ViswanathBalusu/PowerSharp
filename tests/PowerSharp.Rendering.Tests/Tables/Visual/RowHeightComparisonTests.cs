// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Rendering.Tables;
using PowerSharp.Rendering.Tests.Visual;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Tables.Visual;

/// <summary>
/// Grown row heights against PowerPoint (spec 13, TR-TBL-005). Every row asks for 10 points; the name of the table holds the heights that PowerPoint
/// reported after its content made the rows grow.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-TBL-005")]
public sealed class RowHeightComparisonTests
{
    [TestMethod]
    [DataRow(1, DisplayName = "long text")]
    [DataRow(2, DisplayName = "spans")]
    [DataRow(3, DisplayName = "vertical text")]
    [DataRow(4, DisplayName = "empty rows")]
    public void GrownRows_AreWithinOnePoint(int number)
    {
        using Presentation deck = PowerPointRenders.Deck("table-row-growth");
        Table table = deck.Slides[number - 1].Shapes.Shapes.OfType<Table>().Single();
        double[] expected = [.. table.Name.Split(' ').Skip(1).Select(static value => double.Parse(value, CultureInfo.InvariantCulture))];
        Assert.AreEqual(table.Rows.Count, expected.Length);

        double[] actual = [.. TableLayoutEngine.Layout(table).EffectiveRowHeights.Select(static height => height.ToPoints())];

        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], actual[i], 1, string.Create(CultureInfo.InvariantCulture, $"Row {i}: PowerPoint {string.Join(' ', expected)}, ours {string.Join(' ', actual)}."));
        }
    }
}
