// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Tests.Charts.Families;
using PowerSharp.Rendering.Tests.Scene.Testing;

namespace PowerSharp.Rendering.Tests.Charts.Geometry;

[TestClass]
public sealed class MarkerGeometryTests
{
    private static readonly MarkerSymbol[] s_symbols = [.. Enum.GetValues<MarkerSymbol>().Where(static symbol => symbol is not (MarkerSymbol.Auto or MarkerSymbol.None))];

    // The boxes that PowerPoint draws, in parts of the size.
    [TestMethod]
    [DataRow(MarkerSymbol.Circle, -0.5, -0.5, 1.0, 1.0)]
    [DataRow(MarkerSymbol.Square, -0.5, -0.5, 1.0, 1.0)]
    [DataRow(MarkerSymbol.Picture, -0.5, -0.5, 1.0, 1.0)]
    [DataRow(MarkerSymbol.Diamond, -0.5, -0.5, 1.0, 1.0)]
    [DataRow(MarkerSymbol.Triangle, -0.5, -0.5, 1.0, 1.0)]
    [DataRow(MarkerSymbol.X, -0.5, -0.5, 1.0, 1.0)]
    [DataRow(MarkerSymbol.Plus, -0.5, -0.5, 1.0, 1.0)]
    [DataRow(MarkerSymbol.Star, -0.5, -0.5, 1.0, 1.0)]
    [DataRow(MarkerSymbol.Dash, -0.5, -0.1, 1.0, 0.2)]
    [DataRow(MarkerSymbol.Dot, 0.0, -0.1, 0.5, 0.2)]
    public void Create_EverySize_FillsItsBox(MarkerSymbol symbol, double x, double y, double width, double height)
    {
        for (int size = 2; size <= 72; size++)
        {
            RectangleF bounds = MarkerGeometry.Create(symbol, size).Bounds;

            Assert.AreEqual(x * size, bounds.X, 0.001);
            Assert.AreEqual(y * size, bounds.Y, 0.001);
            Assert.AreEqual(width * size, bounds.Width, 0.001);
            Assert.AreEqual(height * size, bounds.Height, 0.001);
        }
    }

    [TestMethod]
    public void Create_None_IsEmpty()
    {
        Assert.AreEqual(0, MarkerGeometry.Create(MarkerSymbol.None, 5).Points.Length);
    }

    [TestMethod]
    [DataRow(5)]
    [DataRow(20)]
    public void Draw_EverySymbol_IsTheCommittedList(int size)
    {
        using var deck = new ChartTestDeck();
        ScenePage page = Draw(deck, scene =>
        {
            for (int i = 0; i < s_symbols.Length; i++)
            {
                MarkerGeometry.Draw(scene, new PlottedMarker(s_symbols[i], size, new ChartElementStyle(null, FamilyTestChart.Line(1))), new Vector2(40 * (i + 1), 100));
            }
        });

        TestSceneEnvironment.AssertSnapshot(page, $"symbols{size}");
    }

    // PowerPoint puts a square in the color of the fill behind a symbol of lines.
    [TestMethod]
    public void Draw_FilledSymbolOfLines_HasASquareBehind()
    {
        using var deck = new ChartTestDeck();
        ScenePage page = Draw(deck, static scene => MarkerGeometry.Draw(scene, new PlottedMarker(MarkerSymbol.Plus, 10, new ChartElementStyle(ChartTestDeck.Solid(2), FamilyTestChart.Line(1, 2))), new Vector2(50, 50)));

        ChartTestDeck.AssertItems("fill 020000 R 45 45 10 10|line 2 020000 R 45 45 10 10|line 2 010000 M50,45 L50,55 M45,50 L55,50", FamilyTestChart.List(page));
    }

    [TestMethod]
    public void Draw_Picture_IsTheFillOfTheSquare()
    {
        using var deck = new ChartTestDeck();
        PresentationImage image = deck.Presentation.Images.Add(Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=="));
        var style = new ChartElementStyle(new PictureFill(new Blip(image.Reference), mode: new StretchMode(null)));

        ScenePage page = Draw(deck, scene => MarkerGeometry.Draw(scene, new PlottedMarker(MarkerSymbol.Picture, 10, style), new Vector2(50, 50)));

        Assert.AreEqual(1, page.DisplayList.Commands.ToArray().Count(static command => command.Opcode == Opcode.DrawImage));
        deck.Sink.AssertNone();
    }

    private static ScenePage Draw(ChartTestDeck deck, Action<ChartScene> draw)
    {
        Chart chart = deck.AddColumns();
        return deck.Draw(chart, scene =>
        {
            ChartRenderInput input = ChartRenderInputBuilder.Build(chart);
            ChartFrameLayout layout = ChartLayoutEngine.Layout(input, scene.Element.Size.Width, scene.Element.Size.Height, scene.Text, ChartRenderParameters.Default);
            draw(new ChartScene(scene.Element, scene.ToPage, input, layout, scene.Text, ChartRenderParameters.Default));
        });
    }
}
