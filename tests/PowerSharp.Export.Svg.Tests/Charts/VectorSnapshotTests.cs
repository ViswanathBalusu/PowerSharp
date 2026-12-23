// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Imaging.Metafiles;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Export.Svg.Tests.Charts;

/// <summary>EMF and SVG pictures of charts (T17.23.03).</summary>
[TestClass]
[Requirement("SR-CHR-061")]
[Requirement("SR-CHR-062")]
[Requirement("TR-CHR-030")]
public sealed class VectorSnapshotTests
{
    private static readonly ChartSnapshotService s_service = new ChartSnapshotService().WithVectorFormats();

    // 360 x 216 points: 5 x 3 inches, 12,700 x 7,620 hundredths of a millimeter.
    private static ChartFrame AddChart(Presentation presentation)
    {
        Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
        var bounds = new Rect2D(Length.FromPoints(30), Length.FromPoints(40), Length.FromPoints(360), Length.FromPoints(216));
        return slide.Shapes.Shapes.AddChart(ChartType.ClusteredColumn, bounds, new NewChartData(["A", "B"], [new NewChartSeries("S", [1, 2])]));
    }

    [TestMethod]
    public void Emf_HasTheFrameAsItsPictureFrame_AndCanBeRead()
    {
        using var presentation = Presentation.Create();
        ChartFrame frame = AddChart(presentation);

        ChartSnapshot picture = s_service.Render(frame, new ChartSnapshotRequest(ChartSnapshotFormat.Emf, Dpi: 96));

        // MS-EMF 2.2.9: the frame is the third field of the header, in 0.01 mm.
        int[] box = [.. Enumerable.Range(0, 4).Select(i => BinaryPrimitives.ReadInt32LittleEndian(picture.Bytes.Span[(24 + (4 * i))..]))];
        Assert.AreEqual(12_700, box[2] - box[0], 2.0);
        Assert.AreEqual(7_620, box[3] - box[1], 2.0);
        Assert.AreEqual((480, 288), (picture.PixelWidth, picture.PixelHeight));
        Imaging.VectorImage image = MetafileInterpreter.Interpret(picture.Bytes.Span, new MetafileOptions());
        Assert.IsGreaterThan(10, image.Content.CommandCount);
    }

    [TestMethod]
    public void Svg_HasTheFrameAsItsViewBoxInPoints()
    {
        using var presentation = Presentation.Create();
        ChartFrame frame = AddChart(presentation);

        ChartSnapshot picture = s_service.Render(frame, new ChartSnapshotRequest(ChartSnapshotFormat.Svg));

        XElement root = XDocument.Load(new MemoryStream(picture.Bytes.ToArray())).Root!;
        double[] box = [.. root.Attribute("viewBox")!.Value.Split(' ').Select(static number => double.Parse(number, CultureInfo.InvariantCulture))];
        Assert.AreEqual("svg", root.Name.LocalName);
        Assert.AreEqual("0|0|360|216", string.Join('|', box.Select(static number => number.ToString(CultureInfo.InvariantCulture))));
        Assert.IsGreaterThan(2, root.Descendants().Count(static element => element.Name.LocalName is "path" or "rect"));
    }

    [TestMethod]
    [DataRow(ChartSnapshotFormat.Emf)]
    [DataRow(ChartSnapshotFormat.Svg)]
    public void Pictures_AreEqualForEqualRequests_AndHonourTheLimits(ChartSnapshotFormat format)
    {
        using var presentation = Presentation.Create();
        ChartFrame frame = AddChart(presentation);
        var request = new ChartSnapshotRequest(format);

        CollectionAssert.AreEqual(s_service.Render(frame, request).Bytes.ToArray(), s_service.Render(frame, request).Bytes.ToArray());
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => s_service.Render(frame, request with { Limits = new ChartRenderLimits { MaxPlottedPointsPerChart = 1 } }));
    }
}
