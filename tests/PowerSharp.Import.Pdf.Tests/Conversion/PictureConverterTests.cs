// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Import.Pdf.Conversion.Editable;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion;

/// <summary>Tests of <see cref="PictureConverter"/> (T31.16.06). The image has four rows of six pixels; the colors of its corners are red, green, blue and yellow.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PictureConverterTests
{
    private static readonly byte[] s_pixels = [.. Enumerable.Range(0, 24).SelectMany(static i => (i / 12, i % 6 / 3) switch
    {
        (0, 0) => new byte[] { 255, 0, 0 },
        (0, _) => [0, 255, 0],
        (_, 0) => [0, 0, 255],
        _ => [255, 255, 0],
    })];

    private static EditableRun Open(string content, string entries = "", bool hasRasterizer = true, string resources = "")
    {
        (string, byte[]?) image = ($"<< /Type /XObject /Subtype /Image /Width 6 /Height 4 /BitsPerComponent 8 /ColorSpace /DeviceRGB {entries} >>", s_pixels);
        return new EditableRun(content, "/XObject << /I 5 0 R /J 6 0 R >> " + resources, hasRasterizer, objects: [image, image]);
    }

    [TestMethod]
    [Requirement("FR-IMP-298")]
    [Requirement("SR-IMP-009")]
    [Requirement("SR-IMP-010")]
    public void AnImage_BecomesAPicture()
    {
        using EditableRun run = Open("60 0 0 40 20 30 cm /I Do");
        string xml = run.Xml().Single();
        StringAssert.StartsWith(xml, "<pic><nvPicPr>");
        StringAssert.Contains(xml, "<cNvPicPr><picLocks noChangeAspect=\"1\" /></cNvPicPr>");
        StringAssert.Contains(xml, "<stretch><fillRect /></stretch></blipFill><spPr><xfrm><off x=\"254000\" y=\"381000\" /><ext cx=\"762000\" cy=\"508000\" /></xfrm><prstGeom prst=\"rect\"><avLst /></prstGeom>");
        Assert.AreEqual("Picture " + run.Shapes[0].Id, run.Names);
        Assert.AreEqual("ppt/media/image1.png", run.Media());
        Assert.AreEqual(new EditableCounts(1, 0, 1), run.Counts);
        run.AssertLooksLikePage(0.98, 2);
    }

    [TestMethod]
    [Requirement("SR-IMP-009")]
    [DataRow("0 60 -40 0 80 20 cm", "rot=\"16200000\"", DisplayName = "a quarter to the left")]
    [DataRow("0 -60 40 0 40 80 cm", "rot=\"5400000\"", DisplayName = "a quarter to the right")]
    [DataRow("-60 0 0 -40 80 70 cm", "rot=\"10800000\"", DisplayName = "upside down")]
    [DataRow("-60 0 0 40 80 30 cm", "flipH=\"1\"", DisplayName = "mirrored")]
    [DataRow("60 0 0 -40 20 70 cm", "rot=\"10800000\" flipH=\"1\"", DisplayName = "mirrored at the horizontal axis")]
    [DataRow("48 36 -24 32 60 20 cm", "rot=\"19387806\"", DisplayName = "by 36.87 degrees")]
    [DataRow("-48 36 24 32 90 20 cm", "flipH=\"1\"", DisplayName = "mirrored and turned")]
    public void ATurnedImage_KeepsItsPlace(string matrix, string expected)
    {
        using EditableRun run = Open(matrix + " /I Do");
        StringAssert.Contains(run.Xml().Single(), expected);
        Assert.AreEqual("Picture", run.Kinds);
        run.AssertLooksLikePage(0.97, 3);
    }

    [TestMethod]
    [Requirement("FR-IMP-298")]
    [Requirement("SR-IMP-009")]
    public void ARectangularClip_CropsThePicture()
    {
        // The image covers x from 20 to 80 and y from 30 to 70; the clip leaves x from 35 and y from 40 to 60.
        using EditableRun run = Open("35 40 200 20 re W n 60 0 0 40 20 30 cm /I Do");
        string xml = run.Xml().Single();
        StringAssert.Contains(xml, "<srcRect l=\"25000\" t=\"25000\" b=\"25000\" />");
        StringAssert.Contains(xml, "<off x=\"444500\" y=\"508000\" /><ext cx=\"571500\" cy=\"254000\" />");
        run.AssertLooksLikePage(0.98, 2);
    }

    [TestMethod]
    [Requirement("FR-IMP-298")]
    [DataRow("0 60 -40 0 80 20 cm")]
    [DataRow("0 -60 40 0 40 80 cm")]
    [DataRow("-60 0 0 -40 80 70 cm")]
    [DataRow("-60 0 0 40 80 30 cm")]
    [DataRow("60 0 0 -40 20 70 cm")]
    [DataRow("0 60 40 0 40 20 cm")]
    public void ARectangularClip_CropsATurnedPicture(string matrix)
    {
        using EditableRun run = Open($"45 45 100 20 re W n {matrix} /I Do");
        Assert.AreEqual("Picture", run.Kinds);
        StringAssert.Contains(run.Xml().Single(), "<srcRect ");
        run.AssertLooksLikePage(0.98, 2);
    }

    [TestMethod]
    [Requirement("FR-IMP-298")]
    [Requirement("SR-IMP-008")]
    [DataRow("60 0 0 40 20 30 cm", DisplayName = "upright")]
    [DataRow("0 60 -40 0 80 20 cm", DisplayName = "a quarter to the left")]
    [DataRow("-60 0 0 40 80 30 cm", DisplayName = "mirrored")]
    [DataRow("48 36 -24 32 60 20 cm", DisplayName = "turned")]
    [DataRow("-48 36 24 32 90 20 cm", DisplayName = "mirrored and turned")]
    public void AnotherClip_BecomesAFreeformWithTheImage(string matrix)
    {
        using EditableRun run = Open($"25 25 m 90 35 l 45 85 l h W n {matrix} /I Do");
        string xml = run.Xml().Single();
        StringAssert.Contains(xml, "<custGeom>");
        StringAssert.Contains(xml, "<blipFill rotWithShape=\"1\">");
        Assert.AreEqual("Freeform", run.Kinds);
        run.AssertLooksLikePage(0.97, 3);
    }

    [TestMethod]
    [Requirement("FR-IMP-299")]
    public void AClipAroundTheImage_IsLeftOut_AndOneBesideItRemovesIt()
    {
        using EditableRun run = Open("q 0 0 100 100 re W n 60 0 0 40 20 30 cm /I Do Q q 120 0 50 50 re W n 60 0 0 40 20 30 cm /I Do Q");
        Assert.AreEqual("Picture", run.Kinds);
        Assert.IsFalse(run.Xml().Single().Contains("srcRect l", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("SR-IMP-010")]
    public void EqualImages_AreStoredOnce()
    {
        using EditableRun run = Open("q 60 0 0 40 20 30 cm /I Do Q q 30 0 0 20 100 30 cm /I Do Q q 30 0 0 20 100 60 cm /J Do Q");
        Assert.AreEqual("Picture|Picture|Picture", run.Kinds);
        Assert.AreEqual("ppt/media/image1.png", run.Media());
    }

    [TestMethod]
    [Requirement("FR-IMP-298")]
    public void AnOpacity_BecomesAnEffectOfThePicture()
    {
        using EditableRun run = Open("/G gs 60 0 0 40 20 30 cm /I Do", resources: "/ExtGState << /G << /ca 0.4 >> >>");
        StringAssert.Contains(run.Xml().Single(), "<alphaModFix amt=\"40000\" />");
        run.AssertLooksLikePage(0.98, 2);
    }

    [TestMethod]
    [Requirement("FR-IMP-298")]
    public void AShearedImage_IsDrawnAgain()
    {
        using EditableRun run = Open("60 0 20 40 20 30 cm /I Do");
        Assert.AreEqual("Picture", run.Kinds);
        run.AssertLooksLikePage(0.95, 5);
    }

    [TestMethod]
    [Requirement("FR-IMP-298")]
    [DataRow(true)]
    [DataRow(false)]
    public void AMaskWithAPattern_IsDrawnWhenThereIsARasterizer(bool hasRasterizer)
    {
        const string resources = "/XObject << /M 5 0 R >> /Pattern << /P << /PatternType 2 /Shading << /ShadingType 2 /ColorSpace /DeviceRGB /Coords [20 0 80 0] "
            + "/Function << /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [0 0 1] /N 1 >> >> >> >>";
        using var run = new EditableRun(
            "/Pattern cs /P scn 60 0 0 40 20 30 cm /M Do", resources, hasRasterizer, objects: ("<< /Subtype /Image /ImageMask true /Width 8 /Height 2 /BitsPerComponent 1 >>", [0xF0, 0x0F]));
        Assert.AreEqual("Picture", run.Kinds);
        if (hasRasterizer)
        {
            run.AssertLooksLikePage(0.97, 3);
        }

        run.Run.AssertReported(hasRasterizer ? [] : [("PS3110", 1)]);
    }
}
