// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text;
using PowerSharp.Import.Pdf.Conversion.Picture;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion;

/// <summary>Tests of <see cref="DisplayListAdapter"/> (T31.15.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("RR-IMP-001")]
public sealed class DisplayListAdapterTests
{
    private const string Red = "1 0 0 rg ";

    private static (string, byte[]?) Form(string content, string entries = "")
    {
        return ($"<< /Subtype /Form /BBox [0 0 200 100] /Group << /S /Transparency {entries} >> >>", Encoding.ASCII.GetBytes(content));
    }

    [TestMethod]
    [Requirement("RR-IMP-003")]
    [DataRow("f", "NonZero")]
    [DataRow("f*", "EvenOdd")]
    public void Areas_KeepTheirRule(string operation, string rule)
    {
        using var run = new ListRun($"{Red}10 20 30 40 re {operation}");
        Assert.AreEqual($"path1 = M 10 80 L 40 80 L 40 40 L 10 40 Z paint1 = Solid rgba(1 0 0 1) FillPath path1 paint1 {rule}", run.Text());
    }

    [TestMethod]
    [Requirement("RR-IMP-004")]
    [Requirement("RR-IMP-005")]
    public void Lines_BecomeStrokes()
    {
        using var hairline = new ListRun("0 w true SA 0 0 m 10 0 l S", "");
        StringAssert.Contains(hairline.Text(), "width 0", StringComparison.Ordinal);
        using var dashes = new ListRun("2 0 0 2 0 0 cm 3 w 1 J 2 j [4 1 0] 5 d 0 0 m 10 0 l S");
        StringAssert.Contains(dashes.Text(), "width 6 cap Round join Bevel", StringComparison.Ordinal);
        StringAssert.Contains(dashes.Text(), "8 2 0.001 8 2 0.001", StringComparison.Ordinal);
    }

    [TestMethod]
    public void ALineInAStretchedSpace_HasTwoWidths()
    {
        // 4 wide units are 20 points for the vertical part and 4 for the horizontal one.
        using var run = new ListRun("5 0 0 1 0 0 cm 4 w 1 0 0 RG 10 10 m 10 90 l 30 90 l S");
        Assert.AreEqual("FFFFFF FF0000 FF0000 FFFFFF FF0000 FFFFFF", run.Pixels((38, 50), (42, 50), (58, 50), (62, 50), (100, 90), (100, 94)));
    }

    [TestMethod]
    public void Clips_AreSharedByNeighbors()
    {
        using var run = new ListRun("q 0 0 50 50 re W n 0 0 9 9 re f 20 0 9 9 re W n 0 0 90 9 re f Q 0 0 9 9 re f");
        string[] commands = [.. run.Text().Split(' ').Where(static word => word is "PushClip" or "PopClip" or "FillPath")];
        Assert.AreEqual("PushClip FillPath PushClip FillPath PopClip PopClip FillPath", string.Join(' ', commands));
    }

    [TestMethod]
    [Requirement("RR-IMP-010")]
    public void BlendModesAndGroups_BecomeLayers()
    {
        using var run = new ListRun(
            "1 1 0 rg 0 0 100 100 re f /G gs 0 1 1 rg 50 0 100 100 re f /H gs /X Do", "/ExtGState << /G << /BM /Multiply >> /H << /BM /Normal /ca .5 >> >> /XObject << /X 5 0 R >>",
            Form("0 0 1 rg 0 0 200 20 re f 1 0 0 rg 0 0 200 10 re f"));

        // Yellow times cyan is green; the group is half transparent as a whole, so its blue does not shine through its red.
        Assert.AreEqual("FFFF00 00FF00 00FFFF FFFFFF FF7F7F 7F7FFF", run.Pixels((20, 50), (70, 50), (120, 50), (180, 50), (180, 5), (180, 15)));
    }

    [TestMethod]
    public void AnAreaAndItsLine_AreTransparentTogether()
    {
        using var run = new ListRun("/G gs 1 0 0 rg 0 0 1 RG 20 w 50 20 100 60 re B", "/ExtGState << /G << /ca .5 /CA .5 >> >>");
        Assert.AreEqual("FF7F7F 7F7FFF 7F7FFF", run.Pixels((100, 50), (55, 50), (45, 50)));
        run.Run.AssertReported();
        using var other = new ListRun("/G gs 0 0 9 9 re B", "/ExtGState << /G << /ca .5 /CA .25 >> >>");
        other.Run.AssertReported(("PS3112", 1));
    }

    [TestMethod]
    [Requirement("RR-IMP-009")]
    [DataRow("/S /Luminosity", "FF7F7F FFFFFF")]
    [DataRow("/S /Luminosity /BC [1]", "FF7F7F FF0000")]
    [DataRow("/S /Alpha", "FF0000 FFFFFF")]
    [DataRow("/S /Alpha /TR << /FunctionType 2 /Domain [0 1] /C0 [1] /C1 [0] /N 1 >>", "FFFFFF FF0000")]
    public void SoftMasks_BecomeMasks(string mask, string pixels)
    {
        using var run = new ListRun(
            $"/G gs {Red} 0 0 200 100 re f", $"/ExtGState << /G << /SMask << /G 5 0 R {mask} >> >> >>", Form(".5 g 0 0 100 100 re f", "/CS /DeviceGray"));
        Assert.AreEqual(pixels, run.Pixels((50, 50), (150, 50)));
    }

    [TestMethod]
    [Requirement("RR-IMP-011")]
    public void Images_StandUpright()
    {
        // The first row is red and green, the second blue and white.
        byte[] pixels = [255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 255];
        using var run = new ListRun("100 0 0 100 50 0 cm /X Do", "/XObject << /X 5 0 R >>", ("<< /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 8 >>", pixels));
        Assert.AreEqual("FF0000 00FF00 0000FF FFFFFF", run.Pixels((60, 90), (140, 90), (60, 10), (140, 10)));
        Assert.IsFalse(run.Text().Contains("HighQuality", StringComparison.Ordinal));

        using var small = new ListRun("1 0 0 1 50 0 cm /X Do", "/XObject << /X 5 0 R >>", ("<< /Subtype /Image /Width 3 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 >>", [1, 2, 3]));
        StringAssert.Contains(small.Text(), "HighQuality", StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("RR-IMP-016")]
    public void AnImageThatCannotBeDecoded_IsAGrayRectangle()
    {
        using var run = new ListRun("100 0 0 100 50 0 cm /X Do", "/XObject << /X 5 0 R >>", ("<< /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /JPXDecode >>", [1, 2]));
        Assert.AreEqual("BFBFBF FFFFFF", run.Pixels((60, 90), (20, 90)));
    }

    [TestMethod]
    public void AStencil_IsPaintedWithAPattern()
    {
        // The left half of the stencil paints.
        using var run = new ListRun(
            "/Pattern cs /P scn 200 0 0 100 0 0 cm /X Do",
            "/XObject << /X 5 0 R >> /Pattern << /P << /PatternType 2 /Shading << /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 0 100] /Function << /FunctionType 3 /Domain [0 1] "
            + "/Bounds [.5] /Encode [0 1 0 1] /Functions [<< /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [1 0 0] /N 1 >> << /FunctionType 2 /Domain [0 1] /C0 [0 0 1] /C1 [0 0 1] /N 1 >>] >> >> >> >>",
            ("<< /Subtype /Image /ImageMask true /Width 2 /Height 1 /BitsPerComponent 1 >>", [0x40]));
        Assert.AreEqual("FF0000 0000FF FFFFFF", run.Pixels((40, 20), (40, 80), (160, 20)));
    }

    [TestMethod]
    public void MarksFarAway_AreLeftOut()
    {
        using var run = new ListRun("1e30 0 9 9 re f 0 0 9 9 re f");
        Assert.AreEqual(1, run.List.CommandCount);
    }

    [TestMethod]
    [Requirement("RR-IMP-015")]
    public void HiddenContent_IsNotDrawn()
    {
        (string, byte[]?)[] objects = PdfTestDocument.PageObjects("/OC /Off BDC 0 0 9 9 re f EMC"u8.ToArray(), "/Properties << /Off 5 0 R >>", ("<< /Type /OCG >>", null));
        objects[0] = ("<< /Type /Catalog /Pages 2 0 R /OCProperties << /D << /OFF [5 0 R] >> >> >>", null);
        using var document = PdfTestDocument.Open(null, objects);
        Assert.IsEmpty(new Import.Pdf.Content.ContentInterpreter(document.Document).Interpret(document.Document.Pages.Pages.Single()).Marks);
    }
}
