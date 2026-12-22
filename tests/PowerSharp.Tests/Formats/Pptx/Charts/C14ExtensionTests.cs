// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Charts;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The extensions of Office 2010 in chart parts (T16.11.03).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("SR-CHM-081")]
public sealed class C14ExtensionTests
{
    private const string Red = "<a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill>";
    private const string Line = "<a:ln w=\"12700\"><a:noFill/></a:ln>";

    [TestMethod]
    [DataRow("barChart")]
    [DataRow("bar3DChart")]
    [DataRow("bubbleChart")]
    public void TheColor_IsReadAndWritten_WithTheOtherProperties(string group)
    {
        Chart chart = Load(group, "<c:invertIfNegative val=\"0\"/>", Extension(Red + Line));
        Assert.AreEqual(ColorSpec.FromSrgb(255, 0, 0), chart.Series[0].InvertedFillColor);
        Assert.AreEqual(Extension(Red + Line), Write(chart));

        chart.Series[0].InvertedFillColor = ColorSpec.FromSrgb(0, 0, 255);
        Assert.AreEqual(Extension(Red.Replace("FF0000", "0000FF", System.StringComparison.Ordinal) + Line), Write(chart));
    }

    [TestMethod]
    public void AnotherKindOfSeries_KeepsTheExtension()
    {
        Chart chart = Load("lineChart", string.Empty, Extension(Red));
        Assert.IsNull(chart.Series[0].InvertedFillColor);
        Assert.AreEqual(Extension(Red), Write(chart));
    }

    [TestMethod]
    public void AnotherFill_IsKept_UntilAColorIsSet()
    {
        Chart chart = Load("barChart", string.Empty, Extension("<a:noFill/>"));
        Assert.IsNull(chart.Series[0].InvertedFillColor);
        Assert.AreEqual(Extension("<a:noFill/>"), Write(chart));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ANewColor_IsWrittenOnlyWithTheSwitch(bool invert)
    {
        Chart chart = new ChartDeck { PlotArea = "<c:barChart>" + ChartDeck.Series + "</c:barChart>" }.LoadChart();
        chart.Series[0].InvertedFillColor = ColorSpec.FromSrgb(255, 0, 0);
        chart.Series[0].InvertIfNegative = invert;
        string xml = ChartWriting.Write(chart);
        Assert.AreEqual(invert, xml.Contains("invertSolidFillFmt", System.StringComparison.Ordinal));
        if (invert)
        {
            Assert.AreEqual(Extension(Red), ChartWriting.Element(xml, "ext"));
        }
    }

    [TestMethod]
    public void ARemovedColor_RemovesTheExtension()
    {
        Chart chart = Load("barChart", "<c:invertIfNegative val=\"1\"/>", Extension(Red));
        chart.Series[0].InvertedFillColor = null;
        Assert.IsFalse(ChartWriting.Write(chart).Contains("extLst", System.StringComparison.Ordinal));
    }

    [TestMethod]
    public void PivotOptions_ArePreserved()
    {
        const string Options = "<c:ext uri=\"" + ChartExtensionUris.PivotOptions + "\"><c14:pivotOptions><c14:dropZonesVisible val=\"1\"/></c14:pivotOptions></c:ext>";
        Chart chart = new ChartDeck { Space = "<c:chart><c:plotArea><c:barChart/></c:plotArea></c:chart><c:extLst xmlns:c14=\"" + ChartDeck.C14 + "\">" + Options + "</c:extLst>" }.LoadChart();
        Assert.AreEqual(Options, Write(chart));
    }

    private static string Extension(string properties)
    {
        return "<c:ext uri=\"" + ChartExtensionUris.InvertedFill + "\"><c14:invertSolidFillFmt><c14:spPr>" + properties + "</c14:spPr></c14:invertSolidFillFmt></c:ext>";
    }

    private static Chart Load(string group, string content, string extension)
    {
        return new ChartDeck
        {
            PlotArea = "<c:" + group + "><c:ser" + ChartExtensionRegistryTests.Declarations + "><c:idx val=\"0\"/><c:order val=\"0\"/>" + content + "<c:extLst>" + extension + "</c:extLst></c:ser></c:" + group + ">",
        }.LoadChart();
    }

    private static string Write(Chart chart)
    {
        return ChartWriting.Element(ChartWriting.Write(chart), "ext");
    }
}
