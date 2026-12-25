// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Tables.AutoFit;

/// <summary>The fit modes of a new table (FR-TBL-153).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-153")]
public sealed class FitOnCreateTests
{
    private static readonly string?[][] s_data = [["a", "a much longer text than the other"], ["b", "c"]];

    private static Table Add(TableTestDeck deck, TableFitMode mode, double height)
    {
        var bounds = new Rect2D(Length.FromPoints(50), Length.FromPoints(50), Length.FromPoints(400), Length.FromPoints(height));
        return deck.Presentation.Slides[0].Shapes.Shapes.AddTableFromData(s_data, bounds, new AddTableOptions { Fit = mode, Layout = RenderingLayoutServices.Create(deck.Fonts) });
    }

    private static Length?[] Sizes(Table table)
    {
        return [.. table.Rows.SelectMany(static row => row.Cells).SelectMany(static cell => cell.TextBody!.Paragraphs).SelectMany(static paragraph => paragraph.Runs).Select(static run => run.Properties.Size)];
    }

    [TestMethod]
    public void Columns_FollowTheText_AndTheTableKeepsItsWidth()
    {
        using var deck = new TableTestDeck();
        Table table = Add(deck, TableFitMode.Columns, 100);

        Assert.IsGreaterThan(table.Columns[0].Width.Emu * 2, table.Columns[1].Width.Emu);
        Assert.AreEqual(400, table.Columns.Sum(static column => column.Width.ToPoints()), 0.01);
        Assert.IsTrue(Sizes(table).All(static size => size is null));
    }

    [TestMethod]
    public void ShrinkText_MakesTheTextSmaller_AndKeepsTheColumns()
    {
        using var deck = new TableTestDeck();
        Table table = Add(deck, TableFitMode.ShrinkText, 45);

        Assert.AreEqual(table.Columns[0].Width, table.Columns[1].Width);
        Assert.IsTrue(Sizes(table).All(static size => size is { } value && value < Length.FromPoints(18)));
    }

    [TestMethod]
    public void NoMode_LeavesTheTableAlone()
    {
        using var deck = new TableTestDeck();
        Table table = Add(deck, TableFitMode.None, 45);

        Assert.AreEqual(table.Columns[0].Width, table.Columns[1].Width);
        Assert.IsTrue(Sizes(table).All(static size => size is null));
    }
}
