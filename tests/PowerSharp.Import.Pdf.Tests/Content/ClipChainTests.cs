// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Content;

/// <summary>Tests of <see cref="ClipChain"/> (T31.07.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-127")]
public sealed class ClipChainTests
{
    private const string Paint = " 0 0 9 9 re f ";

    private static ClipChain?[] Clips(PdfContentRun run)
    {
        return [.. run.Page.Marks.Select(static mark => mark.Clip)];
    }

    [TestMethod]
    public void NestedClips_IntersectAndAreRestored()
    {
        using var run = new PdfContentRun(
            Paint + "q 0 0 10 10 re W n" + Paint + "q 2 0 0 2 0 0 cm 2 2 10 10 re W* n" + Paint + Paint + "Q" + Paint + "Q" + Paint);
        ClipChain?[] clips = Clips(run);

        Assert.IsNull(clips[0]);
        Assert.AreEqual((1, PdfFillRule.NonZero, new PdfRectangle(0, 0, 10, 10)), (clips[1]!.Count, clips[1]!.Rule, clips[1]!.Bounds));
        Assert.AreEqual((2, PdfFillRule.EvenOdd, new PdfRectangle(4, 4, 10, 10)), (clips[2]!.Count, clips[2]!.Rule, clips[2]!.Bounds));
        Assert.AreEqual(new PdfRectangle(4, 4, 24, 24), clips[2]!.Path.Bounds, "Page space.");
        Assert.AreSame(clips[1], clips[2]!.Parent);
        Assert.AreSame(clips[2], clips[3], "Marks share the chain.");
        Assert.AreSame(clips[1], clips[4]);
        Assert.IsNull(clips[5]);
        run.AssertReported();
    }

    [TestMethod]
    public void APathThatIsPaintedAndClips_IsNotClippedByItself()
    {
        using var run = new PdfContentRun("0 0 5 5 re W f" + Paint);
        Assert.IsNull(Clips(run)[0]);
        Assert.AreEqual(new PdfRectangle(0, 0, 5, 5), Clips(run)[1]!.Bounds);
    }

    [TestMethod]
    public void TheClip_ComesWithTheNextPaintingOperator()
    {
        // W without a path yet, and an operator in between.
        using var run = new PdfContentRun("W 0 0 5 5 re 3 w n" + Paint + "n" + Paint);
        Assert.AreEqual(new PdfRectangle(0, 0, 5, 5), Clips(run)[0]!.Bounds);
        Assert.AreSame(Clips(run)[0], Clips(run)[1]);
    }

    [TestMethod]
    [DataRow("W n")]
    [DataRow("0 0 5 5 re W n 7 7 5 5 re W n")]
    [DataRow("0 0 5 0 re W n")]
    public void EmptyClips_AreKnown(string content)
    {
        using var run = new PdfContentRun(content + Paint);
        Assert.IsTrue(Clips(run)[0]!.IsEmpty);
    }

    [TestMethod]
    public void AFormAndAShading_ClipToTheirBoxes()
    {
        using var run = new PdfContentRun(
            "/X Do" + Paint + "0 0 8 8 re W n /S sh",
            "/XObject << /X 5 0 R >> /Shading << /S << /ShadingType 2 /ColorSpace /DeviceGray /Coords [0 0 1 1] /Function << /FunctionType 2 /Domain [0 1] /N 1 >> /BBox [1 1 20 20] >> >>",
            null,
            ("<< /Subtype /Form /BBox [0 0 3 3] /Matrix [1 0 0 1 1 1] >>", "0 0 9 9 re f 0 0 2 2 re W"u8.ToArray()));
        ClipChain?[] clips = Clips(run);
        Assert.AreEqual(new PdfRectangle(1, 1, 4, 4), clips[0]!.Bounds);
        Assert.IsNull(clips[1], "A clip that the form leaves open does not reach the page.");
        Assert.AreEqual(new PdfRectangle(1, 1, 8, 8), clips[2]!.Bounds);
        Assert.AreEqual(1, run.State.Clip!.Count, "The box of a shading is only for the shading.");
    }
}
