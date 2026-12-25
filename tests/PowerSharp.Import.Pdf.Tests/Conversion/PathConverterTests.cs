// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Import.Pdf.Conversion.Editable;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion;

/// <summary>Tests of <see cref="PathConverter"/> (T31.16.01). One point is 12,700 EMU, and y of the slide is 100 pt minus y of the page.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PathConverterTests
{
    // A circle with the radius 10 around (50, 50); 5.523 is 10 times the distance of the control points.
    private const string Circle = "60 50 m 60 55.523 55.523 60 50 60 c 44.477 60 40 55.523 40 50 c 40 44.477 44.477 40 50 40 c 55.523 40 60 44.477 60 50 c h";

    [TestMethod]
    [Requirement("FR-IMP-290")]
    [Requirement("SR-IMP-003")]
    [Requirement("SR-IMP-004")]
    public void AFilledPath_BecomesAFreeform()
    {
        using var run = new EditableRun("1 0 0 rg 10 10 m 30 10 l 30 20 40 30 10 40 c h f");
        string xml = run.Xml().Single();

        // The curve reaches furthest at t = 0.4: x = 30 * 0.216 + 90 * 0.144 + 120 * 0.096 + 10 * 0.064 = 31.6, so the width is 21.6 pt.
        const long Width = 274320;
        StringAssert.Contains(xml, $"<xfrm><off x=\"127000\" y=\"762000\" /><ext cx=\"{Width}\" cy=\"381000\" /></xfrm>");
        StringAssert.Contains(
            xml,
            $"<custGeom><avLst /><gdLst /><ahLst /><cxnLst /><rect l=\"0\" t=\"0\" r=\"r\" b=\"b\" /><pathLst><path w=\"{Width}\" h=\"381000\">"
            + "<moveTo><pt x=\"0\" y=\"381000\" /></moveTo><lnTo><pt x=\"254000\" y=\"381000\" /></lnTo>"
            + "<cubicBezTo><pt x=\"254000\" y=\"254000\" /><pt x=\"381000\" y=\"127000\" /><pt x=\"0\" y=\"0\" /></cubicBezTo><close /></path></pathLst></custGeom>"
            + "<solidFill><srgbClr val=\"FF0000\" /></solidFill><ln><noFill /></ln>");
        Assert.AreEqual("Freeform " + run.Shapes[0].Id, run.Names);
        run.AssertLooksLikePage();
    }

    [TestMethod]
    [Requirement("FR-IMP-291")]
    [DataRow("10 20 50 30 re f", 635000, 381000)]
    [DataRow("10 20 m 60 20 l 60 50 l 10 50 l f", 635000, 381000)]
    [DataRow("10 20 m 10 50 l 60 50.005 l 60 20 l 10 20 l h f", 634937, 381063)]
    public void AnUprightRectangle_BecomesARectangle(string content, int top, int height)
    {
        using var run = new EditableRun(content);
        string xml = run.Xml().Single();
        StringAssert.Contains(xml, $"<off x=\"127000\" y=\"{top}\" /><ext cx=\"635000\" cy=\"{height}\" />");
        StringAssert.Contains(xml, "<prstGeom prst=\"rect\"><avLst /></prstGeom>");
        Assert.AreEqual("Rectangle", run.Kinds);
    }

    [TestMethod]
    [Requirement("FR-IMP-291")]
    [DataRow("10 20 m 60 20 l 60 50.02 l 10 50 l h f", "Freeform", DisplayName = "a corner that is off by more than 0.01 pt")]
    [DataRow("10 20 m 60 20 l 60 50 l 10 50 l S", "Freeform", DisplayName = "a line that leaves a side out")]
    [DataRow("10 20 m 60 20 l 60 50 l 10 50 l s", "Rectangle", DisplayName = "a line that is closed")]
    [DataRow("10 20 m 60 40 l 55 52.5 l 5 32.5 l h f", "Freeform", DisplayName = "a turned rectangle")]
    [DataRow("10 20 m 60 50 l S", "Straight Connector", DisplayName = "a segment")]
    [DataRow("10 20 m 60 50 l 70 50 l S", "Freeform", DisplayName = "two segments")]
    [DataRow(Circle + " f", "Oval", DisplayName = "a circle")]
    [DataRow("2 0 0 0.5 0 0 cm " + Circle + " f", "Oval", DisplayName = "an ellipse")]
    [DataRow("0.8 0.6 -0.6 0.8 60 0 cm 2 0 0 0.5 0 0 cm " + Circle + " f", "Freeform", DisplayName = "a turned ellipse")]
    [DataRow("60 50 m 60 56 56 60 50 60 c 44 60 40 56 40 50 c 40 44 44 40 50 40 c 56 40 60 44 60 50 c h f", "Freeform", DisplayName = "control points that are off by 5%")]
    public void AShape_HasTheKindOfItsPath(string content, string expected)
    {
        using var run = new EditableRun(content);
        Assert.AreEqual(expected, run.Kinds);
        run.AssertLooksLikePage();
    }

    [TestMethod]
    [Requirement("FR-IMP-291")]
    [Requirement("SR-IMP-019")]
    [DataRow("10 20 m 60 50 l S", "<xfrm flipV=\"1\"><off x=\"127000\" y=\"635000\" /><ext cx=\"635000\" cy=\"381000\" />")]
    [DataRow("60 20 m 10 50 l S", "<xfrm flipH=\"1\" flipV=\"1\"><off x=\"127000\" y=\"635000\" /><ext cx=\"635000\" cy=\"381000\" />")]
    [DataRow("60 50 m 10 20 l S", "<xfrm flipH=\"1\"><off x=\"127000\" y=\"635000\" /><ext cx=\"635000\" cy=\"381000\" />")]
    [DataRow("10 50 m 60 50 l S", "<xfrm><off x=\"127000\" y=\"635000\" /><ext cx=\"635000\" cy=\"0\" />")]
    public void AStraightLine_BecomesAConnectorInItsDirection(string content, string expected)
    {
        using var run = new EditableRun(content);
        string xml = run.Xml().Single();
        StringAssert.StartsWith(xml, "<cxnSp>");
        StringAssert.Contains(xml, expected);
        StringAssert.Contains(xml, "<prstGeom prst=\"line\"><avLst /></prstGeom>");
    }

    [TestMethod]
    [Requirement("FR-IMP-290")]
    public void AFlatPath_HasASizeOfAtLeastOneEmu()
    {
        using var run = new EditableRun("10 20 m 60 20 l 80 20 l S");
        string xml = run.Xml().Single();
        StringAssert.Contains(xml, "<ext cx=\"889000\" cy=\"1\" />");
        StringAssert.Contains(xml, "<path w=\"889000\" h=\"1\">");
    }

    [TestMethod]
    [Requirement("FR-IMP-301")]
    public void TheShapes_AreInPaintingOrderWithTheirIds()
    {
        using var run = new EditableRun("1 0 0 rg 10 10 30 30 re f 0 0 1 RG 0 0 m 50 50 l S 0 1 0 rg " + Circle + " f");
        Assert.AreEqual("Rectangle|Straight Connector|Oval", run.Kinds);
        Assert.IsTrue(run.Shapes.All(static shape => shape.Name!.EndsWith(" " + shape.Id, StringComparison.Ordinal)));
        run.AssertLooksLikePage();
    }
}
