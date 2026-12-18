// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Graphics.Paths;
using PowerSharp.Testing;

namespace PowerSharp.Export.Xps.Tests.Writer;

/// <summary>
/// Tests of the stroke attributes of a XPS <c>Path</c> (T28.03.04, FR-XPS-024 to FR-XPS-028, SR-XPS-020): thickness, joins, miter limit, caps, dash arrays and offsets in
/// multiples of the thickness, the dash cap that follows <c>CapsOnDashes</c>, and the 0.75 pt hairline.
/// </summary>
/// <remarks>
/// The expected values are worked out on paper from the rules of the spec: dash lengths and the offset divided by the written thickness (a stroke 2 wide with the dashes 6 and
/// 2 gives <c>3 1</c>), a hairline of 0.75 as the dash unit (the dashes 3 and 1.5 give <c>4 2</c>), numbers rounded to 1/10,000. The attributes are read back with
/// <see cref="XDocument"/>, so the test does not share the formatting of the writer.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class XpsStrokeWriterTests
{
    private static string Attributes(StrokeStyle style)
    {
        var text = new StringBuilder();
        using (var xml = XmlWriter.Create(text, new XmlWriterSettings { ConformanceLevel = ConformanceLevel.Fragment, OmitXmlDeclaration = true }))
        {
            xml.WriteStartElement("Path");
            XpsStrokeWriter.WriteAttributes(xml, style);
            xml.WriteEndElement();
        }

        return string.Join(';', XElement.Parse(text.ToString()).Attributes().Select(static a => a.Name.LocalName + "=" + a.Value));
    }

    private static string Value(StrokeStyle style, string name)
    {
        return Attributes(style).Split(';').Single(a => a.StartsWith(name + "=", StringComparison.Ordinal))[(name.Length + 1)..];
    }

    [TestMethod]
    [Requirement("FR-XPS-024")]
    [Requirement("SR-XPS-020")]
    public void ASolidStroke_CarriesAllAttributesButTheDashOnes()
    {
        var style = new StrokeStyle(2f, StrokeCap.Round, StrokeJoin.Bevel, 4f);

        Assert.AreEqual(
            "StrokeEndLineCap=Round;StrokeStartLineCap=Round;StrokeLineJoin=Bevel;StrokeMiterLimit=4;StrokeThickness=2",
            Attributes(style));
    }

    [TestMethod]
    [Requirement("FR-XPS-024")]
    public void ADefaultStroke_StillNamesItsDefaults()
    {
        // The XPS defaults are written too, so that no consumer depends on a default (FR-XPS-024 lists the attributes without an exception).
        Assert.AreEqual(
            "StrokeEndLineCap=Flat;StrokeStartLineCap=Flat;StrokeLineJoin=Miter;StrokeMiterLimit=10;StrokeThickness=1",
            Attributes(new StrokeStyle(1f)));
    }

    [TestMethod]
    [Requirement("FR-XPS-024")]
    [Requirement("FR-XPS-025")]
    [Requirement("SR-XPS-020")]
    public void ADashedStroke_DividesDashesAndOffsetByTheWidth()
    {
        // Width 2: the dashes 6 and 2 are 3 and 1 thicknesses; the offset 3 is 1.5 thicknesses.
        var style = new StrokeStyle(2f, StrokeCap.Round, StrokeJoin.Round, 10f, [6f, 2f], 3f, capsOnDashes: true);

        Assert.AreEqual(
            "StrokeDashArray=3 1;StrokeDashCap=Round;StrokeDashOffset=1.5;StrokeEndLineCap=Round;StrokeStartLineCap=Round;StrokeLineJoin=Round;StrokeMiterLimit=10;StrokeThickness=2",
            Attributes(style));
    }

    [TestMethod]
    [Requirement("FR-XPS-025")]
    public void ALongPattern_KeepsEveryEntryInOrder()
    {
        // Width 0.5: 1, 0.25, 0.125 and 2 are 2, 0.5, 0.25 and 4 thicknesses.
        var style = new StrokeStyle(0.5f, dashArray: [1f, 0.25f, 0.125f, 2f], dashOffset: 0.125f);

        Assert.AreEqual("2 0.5 0.25 4", Value(style, "StrokeDashArray"));
        Assert.AreEqual("0.25", Value(style, "StrokeDashOffset"));
    }

    [TestMethod]
    [Requirement("FR-XPS-025")]
    public void ANegativeOffset_KeepsItsSign()
    {
        var style = new StrokeStyle(2f, dashArray: [4f, 2f], dashOffset: -1f);

        Assert.AreEqual("-0.5", Value(style, "StrokeDashOffset"));
        Assert.AreEqual("0", Value(new StrokeStyle(2f, dashArray: [4f, 2f]), "StrokeDashOffset"));
    }

    [TestMethod]
    [Requirement("FR-XPS-025")]
    public void ASingleFloatWidth_GivesExactDashRatios()
    {
        // 0.3f and 0.1f are not exact in binary; the ratios are 3 and 1 once rounded to 1/10,000.
        var style = new StrokeStyle(0.1f, dashArray: [0.3f, 0.1f]);

        Assert.AreEqual("3 1", Value(style, "StrokeDashArray"));
        Assert.AreEqual("0.1", Value(style, "StrokeThickness"));
    }

    [TestMethod]
    [Requirement("FR-XPS-025")]
    public void TheDashesAreDividedByTheWidthThatIsWritten()
    {
        // Width 1.23456 is written as 1.2346; the dash 2.4692 is exactly 2 of those thicknesses, so a consumer measures the dash that the style has.
        var style = new StrokeStyle(1.23456f, dashArray: [2.4692f, 1.2346f]);

        Assert.AreEqual("1.2346", Value(style, "StrokeThickness"));
        Assert.AreEqual("2 1", Value(style, "StrokeDashArray"));
    }

    [TestMethod]
    [Requirement("FR-XPS-025")]
    public void ADashThatRoundsToZero_IsWrittenAsTheSmallestLength()
    {
        // Width 100: the dash 0.001 is 0.00001 thicknesses, below the precision of the markup; a dash of length 0 has no defined meaning. The gap 1 is 0.01.
        var style = new StrokeStyle(100f, dashArray: [0.001f, 1f]);

        Assert.AreEqual("0.0001 0.01", Value(style, "StrokeDashArray"));
    }

    [TestMethod]
    [Requirement("FR-XPS-026")]
    public void TheDashCap_FollowsCapsOnDashes()
    {
        foreach ((StrokeCap cap, string name) in new[] { (StrokeCap.Flat, "Flat"), (StrokeCap.Square, "Square"), (StrokeCap.Round, "Round") })
        {
            var capped = new StrokeStyle(2f, cap, dashArray: [4f, 4f], capsOnDashes: true);
            Assert.AreEqual(name, Value(capped, "StrokeDashCap"), "CapsOnDashes true: the dashes get the cap of the line (" + name + ").");
            Assert.AreEqual(name, Value(capped, "StrokeStartLineCap"));
            Assert.AreEqual(name, Value(capped, "StrokeEndLineCap"));

            var uncapped = new StrokeStyle(2f, cap, dashArray: [4f, 4f], capsOnDashes: false);
            Assert.AreEqual("Flat", Value(uncapped, "StrokeDashCap"), "CapsOnDashes false: the dashes are flat (" + name + ").");
            Assert.AreEqual(name, Value(uncapped, "StrokeStartLineCap"), "The ends of the path keep the cap of the line.");
            Assert.AreEqual(name, Value(uncapped, "StrokeEndLineCap"));
        }
    }

    [TestMethod]
    [Requirement("SR-XPS-020")]
    public void TheJoins_MapToTheirNames()
    {
        Assert.AreEqual("Miter", XpsStrokeWriter.JoinValue(StrokeJoin.Miter));
        Assert.AreEqual("Round", XpsStrokeWriter.JoinValue(StrokeJoin.Round));
        Assert.AreEqual("Bevel", XpsStrokeWriter.JoinValue(StrokeJoin.Bevel));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => XpsStrokeWriter.JoinValue((StrokeJoin)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => XpsStrokeWriter.CapValue((StrokeCap)99));
    }

    [TestMethod]
    [Requirement("FR-XPS-028")]
    public void TheMiterLimit_IsWrittenAsItIs_AndNeverBelowOne()
    {
        Assert.AreEqual("10", Value(new StrokeStyle(1f), "StrokeMiterLimit"));
        Assert.AreEqual("2.5", Value(new StrokeStyle(1f, miterLimit: 2.5f), "StrokeMiterLimit"));
        Assert.AreEqual("4.1", Value(new StrokeStyle(1f, miterLimit: 4.1f), "StrokeMiterLimit"));
        Assert.AreEqual("1", Value(new StrokeStyle(1f, miterLimit: 1f), "StrokeMiterLimit"), "The smallest limit that a style can hold.");
        Assert.AreEqual(1d, XpsStrokeWriter.MiterLimit(new StrokeStyle(1f, miterLimit: 1f)));
    }

    [TestMethod]
    [Requirement("FR-XPS-027")]
    public void AHairline_IsThreeQuartersOfAPoint()
    {
        Assert.AreEqual("0.75", Value(StrokeStyle.Hairline, "StrokeThickness"));
        Assert.AreEqual(0.75m, XpsStrokeWriter.Thickness(StrokeStyle.Hairline));
        Assert.AreEqual(0.75, XpsStrokeWriter.HairlineThickness);
    }

    [TestMethod]
    [Requirement("FR-XPS-027")]
    [Requirement("FR-XPS-025")]
    public void ADashedHairline_UsesTheHairlineWidthAsTheDashUnit()
    {
        // 3 / 0.75 = 4, 1.5 / 0.75 = 2, offset 0.75 / 0.75 = 1.
        var style = new StrokeStyle(0f, StrokeCap.Round, dashArray: [3f, 1.5f], dashOffset: 0.75f);

        Assert.AreEqual(
            "StrokeDashArray=4 2;StrokeDashCap=Round;StrokeDashOffset=1;StrokeEndLineCap=Round;StrokeStartLineCap=Round;StrokeLineJoin=Miter;StrokeMiterLimit=10;StrokeThickness=0.75",
            Attributes(style));
    }

    [TestMethod]
    [Requirement("FR-XPS-024")]
    public void AWidth_IsRoundedToTenThousandths_AndNeverWrittenAsZero()
    {
        Assert.AreEqual("1.2346", Value(new StrokeStyle(1.23456f), "StrokeThickness"));
        Assert.AreEqual("0.5", Value(new StrokeStyle(0.5f), "StrokeThickness"));
        Assert.AreEqual("0.0001", Value(new StrokeStyle(0.00001f), "StrokeThickness"), "A positive width is not turned into a zero thickness, which is no stroke.");
        Assert.AreEqual("1000", Value(new StrokeStyle(1000f), "StrokeThickness"));
    }

    [TestMethod]
    [Requirement("FR-XPS-024")]
    public void AWidthThatCannotBeWritten_IsRejectedBeforeAnythingIsStarted()
    {
        var style = new StrokeStyle(2e9f);

        _ = Assert.ThrowsExactly<ArgumentException>(() => XpsStrokeWriter.Resolve(style));
        _ = Assert.ThrowsExactly<ArgumentException>(() => XpsStrokeWriter.Thickness(style));
    }

    [TestMethod]
    [Requirement("FR-XPS-031")]
    public void TheAttributes_DoNotDependOnTheCulture()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            var style = new StrokeStyle(1.5f, dashArray: [3f, 1.5f], dashOffset: -0.75f, miterLimit: 2.5f);
            // The test host runs in invariant globalization mode, so a culture is built here: comma as the decimal separator and a typographic minus sign.
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.NumberFormat.NumberDecimalSeparator = ",";
            culture.NumberFormat.NegativeSign = "\u2212";
            CultureInfo.CurrentCulture = culture;
            string german = Attributes(style);
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

            Assert.AreEqual(Attributes(style), german);
            Assert.AreEqual("2 1", Value(style, "StrokeDashArray"));
            Assert.AreEqual("-0.5", Value(style, "StrokeDashOffset"));
            Assert.AreEqual("2.5", Value(style, "StrokeMiterLimit"));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [TestMethod]
    public void NullArguments_AreRejected()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => XpsStrokeWriter.Thickness(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => XpsStrokeWriter.DashArray(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => XpsStrokeWriter.Resolve(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => XpsStrokeWriter.WriteAttributes(null!, new StrokeStyle(1f)));
    }
}
