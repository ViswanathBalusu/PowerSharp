// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Merging;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class MergeScalerTests
{
    // 4:3 is 9144000 x 6858000 EMU, 16:9 is 12192000 x 6858000: the ratios are 4/3 and 1.
    [TestMethod]
    [Requirement("FR-LOW-042")]
    [DataRow(SlideSizeScaling.EnsureFit, MergeDecks.BoxX + 1_524_000, MergeDecks.BoxY, MergeDecks.BoxWidth, MergeDecks.BoxHeight)]
    [DataRow(SlideSizeScaling.Maximize, 1_333_333, 666_667 - 1_143_000, 2_666_667, 1_066_667)]
    [DataRow(SlideSizeScaling.DoNotScale, MergeDecks.BoxX, MergeDecks.BoxY, MergeDecks.BoxWidth, MergeDecks.BoxHeight)]
    public void SlidesMastersAndLayouts_AreScaledToTheResult(SlideSizeScaling scaling, long x, long y, long width, long height)
    {
        using Presentation wide = MergeDecks.Deck("Wide", 1, SlideSizePreset.Widescreen);
        using Presentation narrow = MergeDecks.Deck("Narrow", 1, SlideSizePreset.Screen4x3).WithOwnMaster("narrow");
        using var output = new MemoryStream();

        MergeResult result = PresentationMerger.Merge([new MergeSource(Presentation: wide), new MergeSource(Presentation: narrow, SectionName: "Old")], output, new MergeOptions { Scaling = scaling });

        output.Position = 0;
        using var merged = Presentation.Load(output);
        Assert.AreEqual(12_192_000, merged.SlideSize.Width.Emu);
        Rect2D box = merged.Slides[1].Shapes.Shapes[0].GetSlideBounds();
        Assert.AreEqual((x, y, width, height), (box.X.Emu, box.Y.Emu, box.Width.Emu, box.Height.Emu));

        // The mark of the master, at 0, 0 with a width of 900000.
        Rect2D mark = merged.Slides[1].Layout!.Master!.Shapes.Shapes[^1].GetSlideBounds();
        Assert.AreEqual(scaling == SlideSizeScaling.Maximize ? 1_200_000 : 900_000, mark.Width.Emu);
        Assert.AreEqual(scaling == SlideSizeScaling.EnsureFit ? 1_524_000 : 0, mark.X.Emu);

        bool scaled = scaling != SlideSizeScaling.DoNotScale;
        Assert.AreEqual(scaled, result.Sources[1].IsScaled);
        Assert.IsFalse(result.Sources[0].IsScaled);
        Diagnostic[] told = [.. result.Warnings.Where(static warning => warning.Code.ToString() == "PS3404")];
        Assert.HasCount(scaled ? 1 : 0, told);
        Assert.IsTrue(told.All(static warning => warning.Location?.PartName == "Old"));
    }

    [TestMethod]
    [Requirement("FR-LOW-042")]
    public void SourcesOfTheSameSize_AreNotScaled()
    {
        using Presentation a = MergeDecks.Deck("A", 1);
        using Presentation b = MergeDecks.Deck("B", 1);
        using var output = new MemoryStream();

        MergeResult result = PresentationMerger.Merge([new MergeSource(Presentation: a), new MergeSource(Presentation: b)], output);

        Assert.IsFalse(result.Sources.Any(static source => source.IsScaled));
        Assert.HasCount(0, result.Warnings);
    }
}
