// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf.Text;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Tests.Formats.Odf.Text;

/// <summary>Tests of text that follows the window on a fill (FR-ODP-196). The colors are those of the shapes that LibreOffice 26.8 was measured with.</summary>
[TestClass]
public sealed class WindowFontColorTests
{
    [TestMethod]
    [DataRow("787878", true)]
    [DataRow("9E9E9E", true)]
    [DataRow("A0A0A0", false)]
    [DataRow("BEBEBE", false)]
    [DataRow("FF0000", true)]
    [DataRow("00FF00", false)]
    [DataRow("0000FF", true)]
    [DataRow("FFFF00", false)]
    [DataRow("00C000", false)]
    [DataRow("FF8080", false)]
    public void IsLightOn_AgreesWithLibreOffice(string color, bool expected)
    {
        Assert.AreEqual(expected, WindowFontColor.IsLightOn(new SolidFill(ColorSpec.FromHex(color))));
    }

    [TestMethod]
    public void IsLightOn_OtherFills_IsFalse()
    {
        Assert.IsFalse(WindowFontColor.IsLightOn(null));
        Assert.IsFalse(WindowFontColor.IsLightOn(Fill.None));
        Assert.IsFalse(WindowFontColor.IsLightOn(new SolidFill(ColorSpec.FromHex("000000").WithAlpha(Ratio.FromPercent(20)))));
    }

    [TestMethod]
    [DataRow("#000000", "Background1")]
    [DataRow("#ffffff", null)]
    public void Read_TextOfAShape_ThatFollowsTheWindow(string fill, string? expected)
    {
        using var run = new OdfReadRun();

        Shape shape = run.ReadShapes(
            "<draw:rect draw:style-name=\"gr1\" svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"4cm\" svg:height=\"3cm\"><text:p>a<text:span text:style-name=\"T1\">b</text:span></text:p></draw:rect>",
            "<style:style style:name=\"gr1\" style:family=\"graphic\"><style:graphic-properties draw:fill=\"solid\" draw:fill-color=\"" + fill + "\"/><style:text-properties style:use-window-font-color=\"true\"/></style:style>"
            + "<style:style style:name=\"T1\" style:family=\"text\"><style:text-properties fo:color=\"#123456\"/></style:style>").Shapes.Shapes[0];

        Run[] runs = [.. ((AutoShape)shape).TextBody!.Paragraphs[0].Runs];
        Assert.AreEqual(expected, (runs[0].Properties.Fill as SolidFill)?.Color.Scheme.ToString());
        Assert.AreEqual("123456", ((SolidFill)runs[1].Properties.Fill!).Color.Srgb.ToHex());
    }
}
