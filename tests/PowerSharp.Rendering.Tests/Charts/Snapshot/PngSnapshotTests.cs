// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Charts;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Charts.Snapshot;

/// <summary>PNG pictures of charts (T17.23.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHR-161")]
[Requirement("FR-CHR-162")]
[Requirement("SR-CHR-060")]
public sealed class PngSnapshotTests
{
    private static ReadOnlySpan<byte> FindChunk(byte[] png, string type)
    {
        for (int at = 8; at < png.Length;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at));
            if (System.Text.Encoding.ASCII.GetString(png, at + 4, 4) == type)
            {
                return png.AsSpan(at + 8, length);
            }

            at += length + 12;
        }

        throw new AssertFailedException("The picture has no chunk " + type + ".");
    }

    // 150.3 points at 144 pixels per inch are 300.6 pixels. The stored resolution makes the picture as wide as the frame: 533 pixels on 200 points are 191.88 per inch.
    [TestMethod]
    [DataRow(200.0, 150.3, 144.0, 400, 301, 5669u)]
    [DataRow(200.0, 150.0, 192.0, 533, 400, 7554u)]
    [DataRow(720.0, 405.0, 96.0, 960, 540, 3780u)]
    public void Picture_HasTheSizeOfTheFrameAndTheResolution(double width, double height, double dpi, int pixelWidth, int pixelHeight, uint perMeter)
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(width: width, height: height);

        ChartSnapshot picture = new ChartSnapshotService(deck.Fonts).Render(chart.Frame, new ChartSnapshotRequest(Dpi: dpi));

        byte[] png = picture.Bytes.ToArray();
        ReadOnlySpan<byte> header = FindChunk(png, "IHDR");
        ReadOnlySpan<byte> resolution = FindChunk(png, "pHYs");
        Assert.AreEqual((pixelWidth, pixelHeight), (picture.PixelWidth, picture.PixelHeight));
        Assert.AreEqual((pixelWidth, pixelHeight), (BinaryPrimitives.ReadInt32BigEndian(header), BinaryPrimitives.ReadInt32BigEndian(header[4..])));
        Assert.AreEqual((8, 6), (header[8], header[9]), "8 bits for each of red, green, blue and opacity");
        Assert.AreEqual((perMeter, perMeter, 1), (BinaryPrimitives.ReadUInt32BigEndian(resolution), BinaryPrimitives.ReadUInt32BigEndian(resolution[4..]), resolution[8]));
    }

    [TestMethod]
    public void Background_IsWhiteOrTransparent_AndTheColumnsAreWhereTheLayoutSays()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(width: 200, height: 150);
        ((BarChartGroup)chart.PlotArea.Groups[0]).Series[0].Format.Fill = ChartTestDeck.Solid(200);
        ChartBox column = deck.GetLayout(chart).Series[0].Points[2].Bounds;
        var service = new ChartSnapshotService(deck.Fonts);

        using RasterImage white = Decode(service.Render(chart.Frame, new ChartSnapshotRequest(Dpi: 72)));
        using RasterImage clear = Decode(service.Render(chart.Frame, new ChartSnapshotRequest(Dpi: 72, TransparentBackground: true)));

        (int x, int y) = ((int)(column.X + (column.Width / 2)).ToPoints(), (int)(column.Y + (column.Height / 2)).ToPoints());
        Assert.AreEqual((255, 255, 255, 255), GetPixel(white, 1, 1));
        Assert.AreEqual(0, GetPixel(clear, 1, 1).A);
        Assert.AreEqual((200, 0, 0, 255), GetPixel(white, x, y));
        Assert.AreEqual((200, 0, 0, 255), GetPixel(clear, x, y));
    }

    [TestMethod]
    public void Rotation_HasNoEffect()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(width: 200, height: 150);
        var service = new ChartSnapshotService(deck.Fonts);
        byte[] level = service.Render(chart.Frame).Bytes.ToArray();

        chart.Frame.DeclaredTransform = chart.Frame.DeclaredTransform! with { Rotation = Angle.FromDegrees(90) };

        CollectionAssert.AreEqual(level, service.Render(chart.Frame).Bytes.ToArray());
    }

    private static RasterImage Decode(ChartSnapshot picture)
    {
        return RasterImage.Decode(picture.Bytes.Span);
    }

    private static (int R, int G, int B, int A) GetPixel(RasterImage image, int x, int y)
    {
        ReadOnlySpan<byte> row = image.GetRowSpan(y)[(4 * x)..];
        return (row[0], row[1], row[2], row[3]);
    }
}
