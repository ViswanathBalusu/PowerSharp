// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Compression;

/// <summary>The order of the steps, the options and the report (T34.04.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CompressorOrchestrationTests
{
    private readonly List<string> _calls = [];

    [TestMethod]
    [Requirement("FR-LOW-060")]
    [Requirement("FR-LOW-068")]
    public void Compress_RunsAllStepsInOrder_AndReportsThem()
    {
        using Presentation deck = CompressionDecks.Create();

        CompressionReport report = PresentationCompressor.Run(deck, null, Steps(), CancellationToken.None);

        Assert.AreEqual("masters layouts media images fonts", string.Join(' ', _calls));
        Assert.AreEqual(1, report.RemovedMasters);
        Assert.AreEqual(2, report.RemovedLayouts);
        Assert.AreEqual(3, report.RemovedMedia);
        Assert.AreEqual(100 - 40 + 50 - 20, report.BytesSaved);
    }

    [TestMethod]
    [Requirement("FR-LOW-060")]
    public void Compress_LeavesOutTheStepsThatAreOff()
    {
        using Presentation deck = CompressionDecks.Create();
        var options = new CompressionOptions { RemoveUnusedMasters = false, RemoveUnusedMedia = false, SubsetFonts = false };

        CompressionReport report = PresentationCompressor.Run(deck, options, Steps(), CancellationToken.None);

        Assert.AreEqual("layouts images", string.Join(' ', _calls));
        Assert.AreEqual(0, report.RemovedMasters);
        Assert.AreEqual(60, report.BytesSaved);
    }

    [TestMethod]
    [Requirement("FR-LOW-060")]
    public void Compress_ThatIsCancelled_StopsBeforeTheNextStep()
    {
        using Presentation deck = CompressionDecks.Create();
        using var source = new CancellationTokenSource();
        CompressionSteps steps = Steps() with
        {
            RemoveMedia = _ =>
            {
                source.Cancel();
                return 0;
            },
        };

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => PresentationCompressor.Run(deck, null, steps, source.Token));

        Assert.AreEqual("masters layouts", string.Join(' ', _calls));
    }

    [TestMethod]
    [Requirement("FR-LOW-069")]
    public void Compress_GivesTheSameFileEveryTime()
    {
        using Presentation source = CompressionDecks.Create();
        _ = CompressionDecks.Add(source.Slides[0], source.Images.Add(CompressionDecks.Png(600, 600)), CompressionDecks.Inches(0, 0, 1, 1), CompressionDecks.Crop(10, 0, 0, 20));
        using var file = new MemoryStream();
        source.Save(file, DocumentFormat.Pptx);
        byte[] Run()
        {
            using var deck = Presentation.Load(new MemoryStream(file.ToArray()));
            _ = PresentationCompressor.Compress(deck, new CompressionOptions { Images = new ImageCompressionOptions(ConvertOpaquePngToJpeg: true) });
            using var stream = new MemoryStream();
            Converter.Convert(deck, stream, ExportFormat.Pptx);
            return stream.ToArray();
        }

        CollectionAssert.AreEqual(Run(), Run());
    }

    [TestMethod]
    [DataRow(71, 85)]
    [DataRow(1201, 85)]
    [DataRow(220, 0)]
    [DataRow(220, 101)]
    public void Options_OutOfRange_AreRefused(int dpi, int quality)
    {
        using Presentation deck = CompressionDecks.Create();
        var images = new ImageCompressionOptions(dpi, quality);

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PresentationCompressor.CompressImages(deck, images));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PresentationCompressor.Compress(deck, new CompressionOptions { Images = images }));
    }

    private CompressionSteps Steps()
    {
        return new CompressionSteps(
            (_, _) => Note("masters", 1),
            _ => Note("layouts", 2),
            _ => Note("media", 3),
            (_, _, _, _) => Note("images", new ImageCompressionReport([], 100, 40)),
            (_, _) => Note("fonts", new FontCompressionReport(1, 0, 50, 20)));
    }

    private T Note<T>(string name, T result)
    {
        _calls.Add(name);
        return result;
    }
}
