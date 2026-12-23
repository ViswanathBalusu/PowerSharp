// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Charts;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Integration.Tests.Charts;

/// <summary>The fallback pictures that a save makes for extended charts (T17.23.05).</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("FR-CHR-164")]
public sealed class ChartExFallbackIntegrationTests
{
    private static readonly ChartSnapshotRequest s_request = new(Dpi: 192, TransparentBackground: true);

    private static byte[] Save(Presentation presentation, LayoutServices layout)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { Layout = layout });
        return output.ToArray();
    }

    // The PNG pictures of the package, without the thumbnail.
    private static string[] GetPictures(byte[] package)
    {
        using var archive = new ZipArchive(new MemoryStream(package));
        return
        [
            .. archive.Entries.Where(static entry => entry.FullName.StartsWith("ppt/media/", StringComparison.Ordinal) && entry.FullName.EndsWith(".png", StringComparison.Ordinal)).Select(static entry =>
            {
                using Stream stream = entry.Open();
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(copy.ToArray()));
            }),
        ];
    }

    private static string Snapshot(ChartFrame frame)
    {
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(new ChartSnapshotService().Render(frame, s_request).Bytes.Span));
    }

    [TestMethod]
    public void EditedChart_GetsAFreshPicture_AndKeepsTheOldOneWithoutTheService()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
        var bounds = new Rect2D(Length.FromPoints(30), Length.FromPoints(40), Length.FromPoints(120), Length.FromPoints(80));
        ChartFrame frame = slide.Shapes.Shapes.AddChart(ChartType.Waterfall, bounds, new NewChartData(["A", "B", "C"], [new NewChartSeries("S", [5, -2, 4])]));

        byte[] first = Save(presentation, RenderingLayoutServices.Default);

        string old = Snapshot(frame);
        Assert.AreEqual(old, GetPictures(first).Single());

        using var loaded = Presentation.Load(first, new LoadOptions { Format = DocumentFormat.Pptx });
        ChartFrame read = loaded.Slides[0].Shapes.Shapes.OfType<ChartFrame>().Single();
        _ = read.Chart.SetTitle("Changed");
        string fresh = Snapshot(read);
        Assert.AreNotEqual(old, fresh);

        Assert.AreEqual(old, GetPictures(Save(loaded, LayoutServices.None)).Single(), "Without the service the picture that was read stays.");
        Assert.AreEqual(fresh, GetPictures(Save(loaded, RenderingLayoutServices.Default)).Single());
    }
}
