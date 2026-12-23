// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Color;

/// <summary>
/// Tests of the default color spaces of ISO 32000-2 section 8.6.5.6 in <see cref="ColorSpaceReader"/>. The replacing spaces are Separation spaces whose tint
/// transform inverts, so that every use of them can be seen.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-140")]
public sealed class DefaultColorSpaceTests
{
    private const string Invert = "<< /FunctionType 2 /Domain [0 1] /C0 [1] /C1 [0] /N 1 >>";
    private const string Gray = "/DefaultGray [/Separation /X /DeviceGray " + Invert + "]";

    // Three and four colorants that become a gray: 0.2 whatever the values are.
    private const string Fixed = "<< /FunctionType 4 /Domain [0 1 0 1 0 1] /Range [0 1] >>";

    private static string Colors(string content, string spaces, params (string, byte[]?)[] objects)
    {
        using var run = new PdfContentRun(content, $"/ColorSpace << {spaces} >>", null, objects);
        return string.Join(' ', run.Page.Marks.Cast<PathMark>().Select(static mark => $"{mark.Fill!.Color.R:X2}{mark.Fill.Color.G:X2}{mark.Fill.Color.B:X2}"));
    }

    [TestMethod]
    [DataRow("0.2 g 0 0 1 1 re f", "CCCCCC", DisplayName = "g")]
    [DataRow("/DeviceGray cs 0.2 sc 0 0 1 1 re f", "CCCCCC", DisplayName = "cs")]
    [DataRow("0.2 0.2 0.2 rg 0 0 1 1 re f", "333333", DisplayName = "Another device space")]
    [DataRow("/I cs 1 sc 0 0 1 1 re f", "CCCCCC", DisplayName = "The base of an Indexed space")]
    public void DeviceGray_IsReplaced(string content, string expected)
    {
        Assert.AreEqual(expected, Colors(content, Gray + " /I [/Indexed /DeviceGray 1 <0033>]"));
    }

    [TestMethod]
    public void DeviceRgb_IsReplaced()
    {
        Assert.AreEqual("333333", Colors("1 0 0 rg 0 0 1 1 re f", "/DefaultRGB [/DeviceN [/A /B /C] /DeviceGray 5 0 R]", (Fixed, "{ pop pop pop 0.2 }"u8.ToArray())));
    }

    [TestMethod]
    public void DeviceCmyk_IsReplacedAndKeepsItsInitialColor()
    {
        // The replacing space shows the black component only.
        const string Black = "/DefaultCMYK [/DeviceN [/A /B /C /D] /DeviceGray 5 0 R]";
        const string Function = "<< /FunctionType 4 /Domain [0 1 0 1 0 1 0 1] /Range [0 1] >>";
        Assert.AreEqual("333333 FFFFFF", Colors("1 1 1 0.2 k 0 0 1 1 re f /DeviceCMYK cs 0 0 1 1 re f", Black, (Function, "{ 4 1 roll pop pop pop }"u8.ToArray())));
    }

    [TestMethod]
    public void ADefaultSpace_IsNotReplacedInItself()
    {
        // The alternate space of the default is DeviceGray, which would lead back to it.
        Assert.AreEqual("333333", Colors("0.8 g 0 0 1 1 re f", Gray));
        Assert.AreEqual("CCCCCC", Colors("0.8 g 0 0 1 1 re f", "/DefaultGray /DeviceGray"));
    }

    [TestMethod]
    public void UnusableDefaults_AreReportedOnce()
    {
        foreach (string space in (string[])["[/Indexed /DeviceGray 1 <0033>]", "/DeviceRGB", "/Pattern", "[/Lab << /WhitePoint [0.95 1 1.09] >>]", "/Missing"])
        {
            using var run = new PdfContentRun("0.2 g 0 0 1 1 re f 0.4 g 0 0 1 1 re f", $"/ColorSpace << /DefaultGray {space} >>");
            Assert.AreEqual(new PdfRgb(51, 51, 51), ((PathMark)run.Page.Marks[0]).Fill!.Color, space);
            run.AssertReported(("PS3104", 1));
        }
    }

    [TestMethod]
    public void EachResources_HaveTheirOwnDefaults()
    {
        // The form has no defaults, and the space 6, which is used in both places, is read for each.
        using var run = new PdfContentRun(
            "/I cs 1 sc 0 0 1 1 re f /F Do /I cs 1 sc 0 0 1 1 re f",
            $"/ColorSpace << {Gray} /I 6 0 R >> /XObject << /F 5 0 R >>",
            null,
            ("<< /Subtype /Form /Resources << /ColorSpace << /I 6 0 R >> >> >>", "/I cs 1 sc 0 0 1 1 re f"u8.ToArray()),
            ("[/Indexed /DeviceGray 1 <0033>]", null));
        Assert.AreEqual("204 51 204", string.Join(' ', run.Page.Marks.Cast<PathMark>().Select(static mark => mark.Fill!.Color.R)));
    }
}
