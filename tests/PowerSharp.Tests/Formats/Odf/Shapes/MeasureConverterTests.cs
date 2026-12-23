// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Shapes;

/// <summary>Measures (T23.05.06, FR-ODP-122). Without properties the lines are where LibreOffice 26.8 drew them.</summary>
[TestClass]
public sealed class MeasureConverterTests
{
    private static GroupShape Read(OdfReadRun run, string properties = "", string ends = "svg:x1=\"14cm\" svg:y1=\"16cm\" svg:x2=\"20cm\" svg:y2=\"16cm\"")
    {
        Slide slide = run.ReadShapes(
            "<draw:measure draw:name=\"m\" draw:style-name=\"m\" " + ends + "><text:p><text:measure text:kind=\"value\">2.36</text:measure></text:p></draw:measure>",
            "<style:style style:name=\"m\" style:family=\"graphic\"><style:graphic-properties " + properties + "/></style:style>");
        return (GroupShape)slide.Shapes.Shapes[0];
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-122")]
    public void Measure_IsThreeLinesAndTheLength()
    {
        using var run = new OdfReadRun();
        GroupShape group = Read(run);
        Assert.AreEqual("m", group.Name);
        Assert.HasCount(4, group.Shapes);
        Assert.AreEqual((OdfReadRun.Cm(14), OdfReadRun.Cm(15.2), OdfReadRun.Cm(6), 0L), OdfReadRun.Box(group.Shapes[0]));
        Assert.AreEqual((OdfReadRun.Cm(14), OdfReadRun.Cm(15), 0L, OdfReadRun.Cm(0.9)), OdfReadRun.Box(group.Shapes[1]));
        Assert.AreEqual((OdfReadRun.Cm(20), OdfReadRun.Cm(15), 0L, OdfReadRun.Cm(0.9)), OdfReadRun.Box(group.Shapes[2]));

        // The text is 1 cm high and stands on the line.
        Assert.AreEqual("6", OdfReadRun.Text(group.Shapes[3]));
        Assert.AreEqual((OdfReadRun.Cm(14), OdfReadRun.Cm(14.2), OdfReadRun.Cm(6), OdfReadRun.Cm(1)), OdfReadRun.Box(group.Shapes[3]));
        Assert.AreEqual(1, run.Count("PS2331"));
        Assert.IsTrue(group.Preserved.Any(static p => p.LocalName == "measure" && p.Text!.Contains("2.36", StringComparison.Ordinal)), "the element is kept");
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-122")]
    // 6 cm in other units: 60 mm, 0.06 m, 170.0787 pt, 2.3622 in.
    [DataRow("draw:unit=\"mm\" draw:show-unit=\"true\"", "60 mm")]
    [DataRow("draw:unit=\"m\"", "0.06")]
    [DataRow("draw:unit=\"pt\" draw:decimal-places=\"1\"", "170.1")]
    [DataRow("draw:unit=\"inch\" draw:decimal-places=\"3\" draw:show-unit=\"true\"", "2.362 in")]
    [DataRow("draw:unit=\"inch\" draw:decimal-places=\"0\"", "2")]
    [DataRow("draw:unit=\"automatic\" draw:show-unit=\"true\"", "6 cm")]
    public void Text_HasTheUnitAndDecimals(string properties, string expected)
    {
        using var run = new OdfReadRun();
        Assert.AreEqual(expected, OdfReadRun.Text(Read(run, properties).Shapes[3]));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-122")]
    [DataRow("draw:placing=\"above\"", 15.2)]
    [DataRow("draw:placing=\"below\"", 16.8)]
    [DataRow("draw:placing=\"below\" draw:line-distance=\"2cm\"", 18.0)]
    public void Line_IsAboveOrBelowThePoints(string properties, double y)
    {
        using var run = new OdfReadRun();
        Assert.AreEqual(OdfReadRun.Cm(y), OdfReadRun.Box(Read(run, properties).Shapes[0])!.Value.Y);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-122")]
    // The line is at 15.2 cm from 14 cm to 20 cm, and the text 1 cm high.
    [DataRow("draw:measure-vertical-align=\"above\"", 14.0, 14.2, TextAlignment.Center)]
    [DataRow("draw:measure-vertical-align=\"center\"", 14.0, 14.7, TextAlignment.Center)]
    [DataRow("draw:measure-vertical-align=\"below\" draw:measure-align=\"inside\"", 14.0, 15.2, TextAlignment.Center)]
    [DataRow("draw:measure-align=\"left-outside\"", 8.0, 14.2, TextAlignment.Right)]
    [DataRow("draw:measure-align=\"right-outside\"", 20.0, 14.2, TextAlignment.Left)]
    public void Text_IsPlacedAtTheLine(string properties, double x, double y, TextAlignment alignment)
    {
        using var run = new OdfReadRun();
        var text = (AutoShape)Read(run, properties).Shapes[3];
        Assert.AreEqual((OdfReadRun.Cm(x), OdfReadRun.Cm(y), OdfReadRun.Cm(6), OdfReadRun.Cm(1)), OdfReadRun.Box(text));
        Assert.AreEqual(alignment, text.TextBody!.Paragraphs[0].Properties.Alignment);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-122")]
    [DataRow("svg:x1=\"5cm\" svg:y1=\"5cm\" svg:x2=\"8cm\" svg:y2=\"9cm\"", 53.1301, "5", DisplayName = "down to the right")]
    [DataRow("svg:x1=\"8cm\" svg:y1=\"9cm\" svg:x2=\"5cm\" svg:y2=\"5cm\"", 53.1301, "5", DisplayName = "the other way it stays readable")]
    [DataRow("svg:x1=\"5cm\" svg:y1=\"5cm\" svg:x2=\"5cm\" svg:y2=\"5cm\"", 0.0, "0", DisplayName = "no length")]
    public void SlantedMeasure_TurnsTheText(string ends, double rotation, string expected)
    {
        using var run = new OdfReadRun();
        Shape text = Read(run, "draw:unit=\"cm\"", ends).Shapes[3];
        Assert.AreEqual(rotation, text.DeclaredTransform!.Rotation?.Degrees ?? 0, 0.001);
        Assert.AreEqual(expected, OdfReadRun.Text(text));
    }
}
