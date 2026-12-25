// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.Tables;
using PowerSharp.Tables;
using static PowerSharp.Rendering.Tests.Scene.Tables.TableDrawing;

namespace PowerSharp.Rendering.Tests.Scene.Tables;

[TestClass]
[TestProperty("Requirement", "RR-TBL-003")]
public sealed class CellFillPainterTests
{
    [TestMethod]
    public void Neighbors_meet_at_the_grid_lines_and_areas_are_filled_once()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([33.3, 66.7, 50], [40, 40.5, 60]);
        MergeMap.SetArea(table, new TableRange(1, 0, 2, 2));
        table[0, 0].Format.Fill = Solid(1);
        table[0, 1].Format.Fill = Solid(2);
        table[1, 0].Format.Fill = Solid(3);
        table[2, 1].Format.Fill = Solid(4);
        table[2, 2].Format.Fill = Solid(5);

        // A color reaches 1 pt under the opaque color that is painted after it: to the right and below, where those are painted later.
        AssertList(
            deck,
            "fill 100 50 34.3 41 r1",
            "fill 133.3 50 66.7 41 r2",
            "fill 100 90 101 100.5 r3",
            "fill 200 130.5 50 60 r5");
    }

    [TestMethod]
    public void The_fill_of_the_table_covers_grown_rows()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100], [10]);
        table.Background = Solid(1);
        TableTestDeck.Write(table[0, 0], "a");

        Assert.AreEqual("fill 100 50 100 31.2 r1", List(Build(deck))[0]);
    }

    [TestMethod]
    public void A_translucent_fill_shows_the_fill_of_the_table()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([100], [40]);
        table.Background = Solid(1);
        table[0, 0].Format.Fill = Fill.Solid(ColorSpec.FromSrgb(2, 0, 0).WithAlpha(Ratio.FromFraction(0.5)));

        ScenePage page = Build(deck);

        Assert.AreEqual("fill 100 50 100 40 r1|fill 100 50 100 40 r2", string.Join('|', List(page)));
        Assert.AreEqual(0.5f, page.Paints<SolidPaint>()[^1].Color.A, 0.001f);
    }

    [TestMethod]
    [TestProperty("Requirement", "RR-TBL-012")]
    public void A_right_to_left_table_starts_at_the_right()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([30, 70], [40]);
        table.Options = table.Options with { RightToLeft = true };
        table[0, 0].Format.Fill = Solid(1);
        table[0, 1].Format.Fill = Solid(2);

        AssertList(deck, "fill 169 50 31 40 r1", "fill 100 50 70 40 r2");
    }

    [TestMethod]
    [TestProperty("Requirement", "RR-TBL-003")]
    public void No_ground_shows_between_cells_of_one_color_or_of_two()
    {
        using var deck = new TableTestDeck();
        Table table = deck.Add([55, 55, 55], [25, 25]);
        for (int column = 0; column < 3; column++)
        {
            table[0, column].Format.Fill = Fill.Solid(ColorSpec.FromSrgb(255, 0, 0));
            table[1, column].Format.Fill = Fill.Solid(ColorSpec.FromSrgb(column == 1 ? (byte)255 : (byte)0, 0, column == 1 ? (byte)0 : (byte)255));
        }

        // At 4/3 pixels per point the grid lines lie inside pixels: a seam would show the white ground as green.
        using RenderedImage image = deck.Presentation.Slides[0].RenderToImage(new RasterOptions { Width = 1280, Height = 720 });

        for (int y = 68; y < 132; y++)
        {
            ReadOnlySpan<byte> row = image.Pixels.GetRowSpan(y);
            for (int x = 135; x < 351; x++)
            {
                Assert.AreEqual((byte)0, row[(4 * x) + 1], string.Create(CultureInfo.InvariantCulture, $"pixel {x},{y}"));
            }
        }
    }
}
