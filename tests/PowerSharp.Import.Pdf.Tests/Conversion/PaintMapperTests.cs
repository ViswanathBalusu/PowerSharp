// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Import.Pdf.Conversion.Editable;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion;

/// <summary>Tests of <see cref="PaintMapper"/> (T31.16.02). The dash presets are those of ECMA-376 part 1, 20.1.10.48.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PaintMapperTests
{
    [TestMethod]
    [Requirement("FR-IMP-292")]
    [Requirement("SR-IMP-005")]
    [Requirement("SR-IMP-006")]
    [DataRow("2 w", "<ln w=\"25400\" cap=\"flat\"><solidFill><srgbClr val=\"0000FF\" /></solidFill><prstDash val=\"solid\" /><miter lim=\"1000000\" /></ln>", DisplayName = "butt and miter")]
    [DataRow("2 w 1 J 1 j", "<ln w=\"25400\" cap=\"rnd\"><solidFill><srgbClr val=\"0000FF\" /></solidFill><prstDash val=\"solid\" /><round /></ln>", DisplayName = "round")]
    [DataRow("2 w 2 J 2 j", "<ln w=\"25400\" cap=\"sq\"><solidFill><srgbClr val=\"0000FF\" /></solidFill><prstDash val=\"solid\" /><bevel /></ln>", DisplayName = "square and bevel")]
    [DataRow("2 w 4 M", "<ln w=\"25400\" cap=\"flat\"><solidFill><srgbClr val=\"0000FF\" /></solidFill><prstDash val=\"solid\" /><miter lim=\"400000\" /></ln>", DisplayName = "miter limit")]
    [DataRow("0 w", "<ln w=\"3175\" ", DisplayName = "hairline")]
    [DataRow("2 0 0 3 0 0 cm 1 w", "<ln w=\"31109\" ", DisplayName = "the geometric mean, sqrt(6) pt, of the scales 2 and 3")]
    public void ALine_HasItsWidthCapAndJoin(string state, string expected)
    {
        using var run = new EditableRun($"0 0 1 RG {state} 5 5 m 20 5 l 20 20 l S");
        StringAssert.Contains(run.Xml().Single(), expected);
    }

    [TestMethod]
    [Requirement("FR-IMP-292")]
    [Requirement("SR-IMP-006")]
    [DataRow("[4 3] 0", "<prstDash val=\"sysDash\" />", "", DisplayName = "3 to 1 is not 4 to 3 widths")]
    [DataRow("[8 6] 0", "", "<prstDash val=\"dash\" />", DisplayName = "4 to 3 widths")]
    [DataRow("[8.2 5.9] 0", "", "<prstDash val=\"dash\" />", DisplayName = "within 5%")]
    [DataRow("[2 6] 0", "", "<prstDash val=\"dot\" />", DisplayName = "1 to 3")]
    [DataRow("[16 6] 0", "", "<prstDash val=\"lgDash\" />", DisplayName = "8 to 3")]
    [DataRow("[8 6 2 6] 0", "", "<prstDash val=\"dashDot\" />", DisplayName = "4, 3, 1, 3")]
    [DataRow("[16 6 2 6] 0", "", "<prstDash val=\"lgDashDot\" />", DisplayName = "8, 3, 1, 3")]
    [DataRow("[16 6 2 6 2 6] 0", "", "<prstDash val=\"lgDashDotDot\" />", DisplayName = "8, 3, 1, 3, 1, 3")]
    [DataRow("[2 2] 0", "", "<prstDash val=\"sysDot\" />", DisplayName = "1 to 1")]
    [DataRow("[6 2] 0", "", "<prstDash val=\"sysDash\" />", DisplayName = "3 to 1")]
    [DataRow("[6 2 2 2] 0", "", "<prstDash val=\"sysDashDot\" />", DisplayName = "3, 1, 1, 1")]
    [DataRow("[6 2 2 2 2 2] 0", "", "<prstDash val=\"sysDashDotDot\" />", DisplayName = "3, 1, 1, 1, 1, 1")]
    [DataRow("[10 4] 0", "<prstDash", "<custDash><ds d=\"500000\" sp=\"200000\" /></custDash>", DisplayName = "custom")]
    [DataRow("[5] 0", "<prstDash", "<custDash><ds d=\"250000\" sp=\"250000\" /></custDash>", DisplayName = "one length")]
    [DataRow("[10 4] 14", "<prstDash", "<custDash><ds d=\"500000\" sp=\"200000\" /></custDash>", DisplayName = "a phase of the whole pattern")]
    [DataRow("[10 4 3 5] 14", "<prstDash", "<custDash><ds d=\"150000\" sp=\"250000\" /><ds d=\"500000\" sp=\"200000\" /></custDash>", DisplayName = "a phase of one pair")]
    public void ADash_BecomesAPresetOrACustomDash(string dash, string excluded, string expected)
    {
        using var run = new EditableRun($"2 w {dash} d 5 50 m 190 50 l S");
        string xml = run.Xml().Single();
        StringAssert.Contains(xml, expected);
        if (excluded.Length > 0)
        {
            Assert.IsFalse(xml.Contains(excluded, System.StringComparison.Ordinal), xml);
        }

        run.AssertLooksLikePage(0.97);
    }

    [TestMethod]
    [Requirement("FR-IMP-292")]
    [DataRow("[10 4] 5")]
    [DataRow("[10 4] 12")]
    public void APhaseInsideOfAPattern_StartsThere(string dash)
    {
        using var run = new EditableRun($"4 w {dash} d 5 50 m 190 50 l S");
        run.AssertLooksLikePage(0.97);
    }

    [TestMethod]
    [Requirement("FR-IMP-292")]
    public void ARoundDash_KeepsItsLength()
    {
        // PDF adds the caps to the dashes, DrawingML has them inside.
        using var run = new EditableRun("4 w 1 J [12 12] 0 d 10 50 m 190 50 l S");
        StringAssert.Contains(run.Xml().Single(), "<custDash><ds d=\"400000\" sp=\"200000\" /></custDash>");
        run.AssertLooksLikePage(0.97);
    }

    [TestMethod]
    [Requirement("FR-IMP-292")]
    [Requirement("SR-IMP-005")]
    public void AnOpacity_BecomesAlpha()
    {
        using var run = new EditableRun("/G gs 0.2 0.4 0.6 rg 1 0 0 RG 4 w 20 20 60 40 re B", "/ExtGState << /G << /ca 0.5 /CA 0.25 >> >>");
        string xml = run.Xml().Single();
        StringAssert.Contains(xml, "<solidFill><srgbClr val=\"336699\"><alpha val=\"50000\" /></srgbClr></solidFill><ln w=\"50800\"");
        StringAssert.Contains(xml, "<solidFill><srgbClr val=\"FF0000\"><alpha val=\"25000\" /></srgbClr></solidFill>");
        run.AssertLooksLikePage();
    }

    [TestMethod]
    [Requirement("FR-IMP-293")]
    [DataRow(1.45, false)]
    [DataRow(1.55, true)]
    [DataRow(4.0, true)]
    public void AStretchedLine_BecomesItsOutline(double stretch, bool isOutline)
    {
        using var run = new EditableRun(System.FormattableString.Invariant($"{stretch} 0 0 1 0 0 cm 1 0 0 RG 6 w 10 20 m 30 20 l 30 80 l S"));
        string xml = run.Xml().Single();
        Assert.AreEqual(isOutline, xml.Contains("<solidFill><srgbClr val=\"FF0000\" /></solidFill><ln><noFill /></ln>", System.StringComparison.Ordinal), xml);
        if (isOutline)
        {
            run.AssertLooksLikePage();
        }
    }

    [TestMethod]
    [Requirement("FR-IMP-293")]
    public void AShearedLine_BecomesItsOutline()
    {
        using var run = new EditableRun("1 0 1 1 0 0 cm 6 w 10 20 m 60 20 l 60 70 l S");
        Assert.AreEqual("Freeform", run.Kinds);
        run.AssertLooksLikePage();
    }
}
