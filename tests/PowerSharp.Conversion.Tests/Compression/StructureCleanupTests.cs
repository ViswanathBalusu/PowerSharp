// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Compression;

/// <summary>What nothing uses goes (T34.04.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class StructureCleanupTests
{
    [TestMethod]
    [Requirement("FR-LOW-061")]
    public void UnusedLayouts_Go_AndPreservedOnesStay()
    {
        using Presentation deck = CompressionDecks.Create();
        SlideLayout used = deck.Slides[0].Layout!;
        SlideLayout kept = deck.Masters[0].Layouts.First(layout => !ReferenceEquals(layout, used));
        kept.Preserve = true;
        int before = deck.Masters[0].Layouts.Count;

        Assert.AreEqual(before - 2, PresentationCompressor.RemoveUnusedLayouts(deck));

        CollectionAssert.AreEquivalent(new[] { used, kept }, deck.Masters[0].Layouts.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LOW-061")]
    public void UnusedMasters_Go_AndPreservedOnesOnlyWhenAsked()
    {
        using Presentation target = CompressionDecks.Create();
        using Presentation source = CompressionDecks.Create();
        _ = source.Masters[0].Shapes.Shapes.AddTextBox(CompressionDecks.Inches(0, 0, 1, 1), "own");
        using Presentation deck = PresentationMerger.MergeToPresentation([new MergeSource(Presentation: target), new MergeSource(Presentation: source)]);
        Assert.HasCount(2, deck.Masters);
        deck.Slides.RemoveAt(1);
        deck.Masters[1].Preserve = true;

        Assert.AreEqual(0, PresentationCompressor.RemoveUnusedMasters(deck));
        Assert.AreEqual(1, PresentationCompressor.RemoveUnusedMasters(deck, ignorePreserve: true));
        Assert.HasCount(1, deck.Masters);
    }

    [TestMethod]
    [Requirement("FR-LOW-067")]
    public void UnusedImagesAndMedia_Go()
    {
        using Presentation deck = CompressionDecks.Create();
        _ = CompressionDecks.Add(deck.Slides[0], deck.Images.Add(CompressionDecks.Png(20, 20)), CompressionDecks.Inches(0, 0, 1, 1));
        _ = deck.Images.Add(CompressionDecks.Png(30, 30));
        byte[] sound = new byte[5000];
        _ = deck.Media.Add(sound, "audio/mpeg", ".mp3");

        CompressionReport report = PresentationCompressor.Compress(deck, new CompressionOptions { CompressImages = false });

        Assert.AreEqual(2, report.RemovedMedia);
        Assert.IsGreaterThan(sound.Length, report.MediaBytesBefore - report.MediaBytesAfter);
        Assert.HasCount(1, deck.Images);
        Assert.IsEmpty(deck.Media);
    }
}
