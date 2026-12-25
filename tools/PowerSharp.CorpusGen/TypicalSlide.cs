// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Charts;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;

namespace PowerSharp.CorpusGen;

/// <summary>What a slide carries beside its text shapes, auto shapes, lines, pictures and groups.</summary>
/// <param name="Table">Whether it has the 4 by 5 table.</param>
/// <param name="Chart">Whether it has the clustered column chart.</param>
public sealed record SlideContent(bool Table = true, bool Chart = true)
{
    /// <summary>A SmartArt diagram of 10 nodes, in place of an auto shape.</summary>
    public bool SmartArt { get; init; }

    /// <summary>A video, in place of an auto shape; or no bytes for none.</summary>
    public ReadOnlyMemory<byte> Video { get; init; }
}

/// <summary>
/// The typical slide of spec 35 section 3.1 (FR-NFR-053): 40 shapes on the slide, namely 20 text shapes, 10 auto shapes, 4 lines, 2 pictures, one
/// 4 by 5 table, one clustered column chart of 4 series and 12 categories and 2 groups, with exactly <see cref="Glyphs"/> Latin glyphs in the text
/// shapes and table cells, in the fonts of the theme. The members of the two groups are not counted among the 40. A table, chart that is left out
/// is replaced by an auto shape, so that every slide keeps <see cref="ShapeCount"/> shapes.
/// </summary>
public static class TypicalSlide
{
    public const int ShapeCount = 40;
    public const int TextShapeCount = 20;
    public const int AutoShapeCount = 10;
    public const int LineCount = 4;
    public const int PictureCount = 2;
    public const int GroupCount = 2;
    public const int TableRows = 4;
    public const int TableColumns = 5;
    public const int Glyphs = 500;

    private const int GlyphsPerCell = 5;

    private static readonly PresetShape[] s_presets =
        [PresetShape.Rectangle, PresetShape.RoundRectangle, PresetShape.Ellipse, PresetShape.Triangle, PresetShape.RightArrow];

    /// <summary>Removes what is on <paramref name="slide"/> and fills it with a typical slide.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="random">The source of the text and the chart values.</param>
    /// <param name="pictures">The two images of the presentation that the slide shows.</param>
    /// <param name="content">What the slide carries; all of the typical slide when <see langword="null"/>.</param>
    public static void Fill(Slide slide, CorpusRandom random, IReadOnlyList<ImageReference> pictures, SlideContent? content = null)
    {
        ArgumentNullException.ThrowIfNull(slide);
        ArgumentNullException.ThrowIfNull(random);
        ArgumentNullException.ThrowIfNull(pictures);
        ArgumentOutOfRangeException.ThrowIfLessThan(pictures.Count, PictureCount, nameof(pictures));
        content ??= new SlideContent();
        ShapeCollection shapes = slide.Shapes.Shapes;
        shapes.Clear();

        int textGlyphs = Glyphs - (content.Table ? TableRows * TableColumns * GlyphsPerCell : 0);
        for (int i = 0; i < TextShapeCount; i++)
        {
            _ = shapes.AddTextBox(Box(20 + ((i % 4) * 232), 16 + ((i / 4) * 44), 224, 40), random.Words(textGlyphs / TextShapeCount));
        }

        for (int i = 0; i < PictureCount; i++)
        {
            _ = shapes.AddPicture(pictures[i], Box(20 + (i * 200), 244, 180, 120));
        }

        for (int i = 0; i < LineCount; i++)
        {
            _ = shapes.AddLine(Point(420, 250 + (i * 12)), Point(560 + random.Next(60), 250 + (i * 12)));
        }

        if (content.Table)
        {
            Tables.Table table = shapes.AddTable(TableRows, TableColumns, Box(20, 380, 440, 140));
            for (int row = 0; row < TableRows; row++)
            {
                for (int column = 0; column < TableColumns; column++)
                {
                    table[row, column].TextBody!.SetText(random.Words(GlyphsPerCell));
                }
            }
        }

        if (content.Chart)
        {
            _ = shapes.AddChart(ChartType.ClusteredColumn, Box(480, 340, 440, 190), ChartData(random));
        }

        int autoShapes = AutoShapeCount + (content.Table ? 0 : 1) + (content.Chart ? 0 : 1) - (content.SmartArt ? 1 : 0) - (content.Video.IsEmpty ? 0 : 1);
        for (int i = 0; i < autoShapes; i++)
        {
            _ = shapes.AddAutoShape(s_presets[i % s_presets.Length], Box(600 + ((i % 4) * 80), 244 + ((i / 4) * 34), 70, 28));
        }

        if (content.SmartArt)
        {
            SmartArtNodeSpec[] nodes = [.. Enumerable.Range(0, 10).Select(_ => new SmartArtNodeSpec(random.Words(6)))];
            _ = shapes.AddSmartArt(Box(20, 244, 380, 130), SmartArtLayout.BasicBlockList, new SmartArtCreateOptions { Nodes = nodes });
        }

        if (!content.Video.IsEmpty)
        {
            _ = shapes.AddVideo(content.Video, Box(400, 300, 64, 36), "video/mp4");
        }

        for (int i = 0; i < GroupCount; i++)
        {
            double left = 20 + (i * 120);
            Shape first = shapes.AddAutoShape(PresetShape.Rectangle, Box(left, 224, 50, 16));
            Shape second = shapes.AddAutoShape(PresetShape.Ellipse, Box(left + 56, 224, 50, 16));
            _ = slide.Shapes.Group([first, second]);
        }

        Describe(shapes);
    }

    // What an accessible deck says about its figures, so that the accessibility profiles of the exports accept it.
    private static void Describe(IEnumerable<Shape> shapes)
    {
        foreach (Shape shape in shapes)
        {
            if (shape is Connector || (shape is AutoShape auto && auto.TextBody?.Paragraphs.All(paragraph => paragraph.Text.Length == 0) != false))
            {
                shape.IsDecorative = true;
            }
            else if (shape is GroupShape group)
            {
                group.AltText = "A group of two shapes";
                Describe(group.Shapes);
            }
            else if (shape is not AutoShape)
            {
                shape.AltText = "A figure of the benchmark deck";
            }
        }
    }

    private static NewChartData ChartData(CorpusRandom random)
    {
        string?[] categories = [.. Enumerable.Range(1, 12).Select(i => "Month " + i.ToString(CultureInfo.InvariantCulture))];
        NewChartSeries[] series =
        [
            .. Enumerable.Range(1, 4).Select(i => new NewChartSeries(
                "Series " + i.ToString(CultureInfo.InvariantCulture),
                [.. Enumerable.Range(0, 12).Select(_ => (double?)(1 + random.Next(100)))])),
        ];
        return new NewChartData(categories, series);
    }

    private static Point2D Point(double x, double y)
    {
        return new Point2D(Length.FromPoints(x), Length.FromPoints(y));
    }

    public static Rect2D Box(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(width), Length.FromPoints(height));
    }
}
