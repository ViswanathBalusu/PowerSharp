// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Tests.Tables;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Tables.Effective;
using PowerSharp.Testing.Diagnostics;
using static PowerSharp.Rendering.Tests.Scene.Tables.TableDrawing;

namespace PowerSharp.Rendering.Tests.Scene.Tables;

[TestClass]
public sealed class TableSceneBuilderTests
{
    [TestMethod]
    [TestProperty("Requirement", "RR-TBL-002")]
    public void Background_fills_borders_diagonals_and_text_are_drawn_in_this_order()
    {
        using var deck = new TableTestDeck();
        Table table = AddFull(deck);

        AssertList(
            deck,
            "fill 100 50 200 60 r1",
            "fill 100 50 101 60 r2",
            "fill 200 50 100 60 r3",
            "line 200 50 200 110 4 r4",
            "line 100 50 200 110 1 r5",
            "text 107.2 53.6",
            "text 207.2 53.6");
        Assert.IsNotNull(table.Transform);
    }

    [TestMethod]
    [TestProperty("Requirement", "RR-TBL-004")]
    public void Effects_are_one_layer_around_everything_but_the_text()
    {
        using var deck = new TableTestDeck();
        AddFull(deck).Effects = new EffectList(Glow: new Glow(ColorSpec.FromSrgb(9, 9, 9), Length.FromPoints(5)));

        string[] items = List(Build(deck));

        Assert.AreEqual("layer fill fill fill line line end text text", string.Join(' ', items.Select(static item => item.Split(' ')[0])));
    }

    // PowerPoint 16.0 draws a table upright at the corner of its frame, with the size of the grid.
    [TestMethod]
    [TestProperty("Requirement", "RR-TBL-001")]
    [DataRow(90, false)]
    [DataRow(30, true)]
    [DataRow(0, true)]
    public void Rotation_flips_and_the_size_of_the_frame_do_not_count(double degrees, bool flip)
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100], [60], frameWidth: 300);
        table[0, 0].Format.Fill = Solid(7);
        table.Transform = table.Transform! with { Rotation = Angle.FromDegrees(degrees), FlipHorizontal = flip };
        var sink = new RecordingDiagnosticsSink();

        string[] items = List(Build(deck, sink));

        Assert.AreEqual("fill 100 50 100 60 r7", items.Single());
        sink.AssertCount("PS1304", 1);
    }

    private static Table AddFull(TableTestDeck deck)
    {
        Table table = deck.Add([100, 100], [60]);
        table.Background = Solid(1);
        table[0, 0].Format.Fill = Solid(2);
        table[0, 1].Format.Fill = Solid(3);
        table[0, 0].Format.SetDeclaredBorder(CellEdge.Right, Line(4, 4));
        table[0, 0].Format.BorderDiagonalDown = Line(1, 5);
        TableTestDeck.Write(table[0, 0], "a");
        TableTestDeck.Write(table[0, 1], "b");
        return table;
    }
}
