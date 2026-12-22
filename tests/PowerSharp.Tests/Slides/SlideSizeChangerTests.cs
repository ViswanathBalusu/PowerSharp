// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Slides;

/// <summary>Tests of SetSlideSize without scaling (T07.13.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SlideSizeChangerTests
{
    [TestMethod]
    [Requirement("FR-DOM-083")]
    public void SetSlideSize_DoNotScale_SetsSizeAndPresetAndLeavesShapes()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        AutoShape shape = slide.Shapes.Shapes.AddTextBox(new Primitives.Geometry.Rect2D(new Length(100), new Length(200), new Length(300), new Length(400)), "text");
        DeclaredTransform? bounds = shape.Transform;
        long version = presentation.Version;

        presentation.SetSlideSize(SlideSize.FromPreset(SlideSizePreset.Screen4x3, SlideOrientation.Portrait));

        Assert.AreEqual(new SlideSize(new Length(6_858_000), new Length(9_144_000), SlideSizePreset.Screen4x3), presentation.SlideSize);
        Assert.AreEqual(SlideOrientation.Portrait, presentation.SlideSize.Orientation);
        Assert.IsNotNull(bounds);
        Assert.AreEqual(bounds, shape.Transform);
        Assert.IsTrue(presentation.Version > version);
    }

    [TestMethod]
    [Requirement("FR-DOM-081")]
    [DataRow(914_399L, 6_858_000L)]
    [DataRow(6_858_000L, 914_399L)]
    [DataRow(51_206_401L, 6_858_000L)]
    [DataRow(6_858_000L, 51_206_401L)]
    public void SetSlideSize_OutOfRange_IsRefused(long width, long height)
    {
        using var presentation = Presentation.Create();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => presentation.SetSlideSize(new SlideSize(new Length(width), new Length(height))));
        Assert.AreEqual(new Length(12_192_000), presentation.SlideSize.Width);
    }

    [TestMethod]
    [Requirement("FR-DOM-081")]
    public void SetSlideSize_Limits_AreAccepted_AndUndefinedModesAreRefused()
    {
        using var presentation = Presentation.Create();

        presentation.SetSlideSize(new SlideSize(new Length(914_400), new Length(51_206_400)));

        Assert.AreEqual(new Length(51_206_400), presentation.SlideSize.Height);
        var size = SlideSize.FromPreset(SlideSizePreset.Widescreen);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => presentation.SetSlideSize(size, (SlideSizeScaling)3));
    }

    [TestMethod]
    [Requirement("FR-DOM-083")]
    public void SetSlideSize_OfALoadedDeck_IsSaved()
    {
        using var created = Presentation.Create();
        _ = created.Slides.Add(created.Masters[0].Layouts[0]);
        using var loaded = Presentation.Load(new MemoryStream(Bytes(created), writable: false));

        loaded.SetSlideSize(new SlideSize(new Length(10_000_000), new Length(5_000_000)));

        using var zip = new ZipArchive(new MemoryStream(Bytes(loaded), writable: false), ZipArchiveMode.Read);
        using var reader = new StreamReader(zip.GetEntry("ppt/presentation.xml")!.Open());
        StringAssert.Contains(reader.ReadToEnd(), "<p:sldSz cx=\"10000000\" cy=\"5000000\"");
        using var again = Presentation.Load(new MemoryStream(Bytes(loaded), writable: false));
        Assert.AreEqual(loaded.SlideSize, again.SlideSize);
    }

    private static byte[] Bytes(Presentation presentation)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }
}
