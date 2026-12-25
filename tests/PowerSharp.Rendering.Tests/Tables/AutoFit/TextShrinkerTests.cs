// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Rendering.Tables;
using PowerSharp.RichText;
using PowerSharp.Tables;

namespace PowerSharp.Rendering.Tests.Tables.AutoFit;

[TestClass]
[TestProperty("Requirement", "FR-TBL-151")]
public sealed class TextShrinkerTests
{
    // A line is 1.2 times the size high and the margins of a row are 7.2 pt.
    [TestMethod]
    [DataRow(55.2, 1.0, 20, 40, true)]
    [DataRow(53.0, 0.95, 19, 38, true)]
    [DataRow(45.0, 0.75, 15, 30, true)]
    [DataRow(36.0, 0.6, 12, 24, true)]
    [DataRow(18.0, 0.25, 10, 10, false)]
    public void Sizes_fall_in_steps_until_the_table_fits(double target, double scale, double small, double large, bool fits)
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([200, 200], [10]);
        TableTestDeck.Write(table[0, 0], "a", 20);
        TableTestDeck.Write(table[0, 1], "a", 40);
        long version = deck.Presentation.Version;

        TextShrinkResult result = TableAutoFit.ShrinkTextToFit(table, Length.FromPoints(target), new TextShrinkOptions { Fonts = deck.Fonts });

        Assert.AreEqual(scale, result.Scale.ToFraction(), 1e-6);
        Assert.AreEqual(fits, result.Fits);
        Assert.AreEqual(small, SizeOf(table[0, 0]), 0.005);
        Assert.AreEqual(large, SizeOf(table[0, 1]), 0.005);
        Assert.AreEqual(result.Height, deck.Layout(table).Size.Height);
        Assert.AreEqual(scale == 1, version == deck.Presentation.Version);
    }

    [TestMethod]
    public void Sizes_are_whole_hundredths_of_a_point_and_small_text_stays()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([200, 200], [10]);
        TableTestDeck.Write(table[0, 0], "a", 17.3);
        TableTestDeck.Write(table[0, 1], "a", 8);

        // 17.3 · 0.95 = 16.435, which is rounded away from zero.
        TextShrinkResult result = TableAutoFit.ShrinkTextToFit(table, Length.FromPoints(27), new TextShrinkOptions { Fonts = deck.Fonts });

        Assert.IsTrue(result.Fits);
        Assert.AreEqual(Length.FromPoints(16.44), ((Run)table[0, 0].TextBody!.Paragraphs[0].Items[0]).Properties.Size);
        Assert.AreEqual(8, SizeOf(table[0, 1]));
    }

    [TestMethod]
    [TestProperty("Requirement", "FR-TBL-302")]
    public void Cancellation_keeps_the_sizes()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([200], [10]);
        TableTestDeck.Write(table[0, 0], "a", 20);
        long version = deck.Presentation.Version;

        Assert.ThrowsExactly<OperationCanceledException>(
            () => TableAutoFit.ShrinkTextToFit(table, Length.FromPoints(20), new TextShrinkOptions { Fonts = deck.Fonts }, new CancellationToken(true)));

        Assert.AreEqual(20, SizeOf(table[0, 0]));
        Assert.AreEqual(version, deck.Presentation.Version);
    }

    private static double SizeOf(TableCell cell)
    {
        return ((Run)cell.TextBody!.Paragraphs[0].Items[0]).Properties.Size!.Value.ToPoints();
    }
}
