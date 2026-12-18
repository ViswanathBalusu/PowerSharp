// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests that the value helpers of the PPTX mappers (<see cref="PptxValueReader"/>, T21.06.03, FR-PPTX-027) decode the percentages, the measures and the booleans
/// of the 2016 schemas in both lexical forms whatever the conformance class, and that the syntax of the class only decides which form is canonical, and so which note
/// (PS0412) is reported. The expected values are worked out from the ECMA-376 definitions: 1% is 1,000 units of 1/100,000; 1 inch is 914,400 EMU, 72 points or 7,200
/// units of 1/100 point; 1 point is 12,700 EMU.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-027")]
public sealed class LexicalFormTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";

    private const ConformanceClass Transitional = ConformanceClass.Transitional;
    private const ConformanceClass Strict = ConformanceClass.Strict;

    // One load over one part whose first element is <a:t1 xmlns:a="..." ATTRIBUTES/>, with the reader positioned on that element.
    private sealed class Harness : IDisposable
    {
        private readonly OperationScope _scope;
        private readonly PptxPartReader _reader;

        public Harness(string attributes, ConformanceClass conformance)
        {
            Sink = new RecordingDiagnosticsSink();
            _scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            var context = new PptxReadContext(_scope, conformance: conformance);
            string xml = "<a:root xmlns:a=\"" + A + "\"><a:t1 " + attributes + "/></a:root>";
            _reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
            while (_reader.Read() && !(_reader.NodeType == XmlNodeType.Element && _reader.LocalName == "t1"))
            {
            }

            Values = new PptxValueReader(context, _reader);
        }

        public RecordingDiagnosticsSink Sink { get; }

        public PptxValueReader Values { get; }

        public void Dispose()
        {
            _reader.Dispose();
            _scope.Dispose();
        }
    }

    private static Harness Open(string text, ConformanceClass conformance)
    {
        return new Harness("val=\"" + text + "\"", conformance);
    }

    // Says that the sink holds nothing for a null code and exactly one diagnostic of the code otherwise.
    private static void AssertNote(RecordingDiagnosticsSink sink, string? code, string text)
    {
        if (code is null)
        {
            sink.AssertNone();
        }
        else
        {
            sink.AssertCodes(code);
        }

        Assert.IsTrue(code is null || sink.Only(code).Severity == DiagnosticSeverity.Info, text);
    }

    // ---- percentages ------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow(Transitional, "75000", 75000, null)]
    [DataRow(Strict, "75000", 75000, "PS0412")]
    [DataRow(Transitional, "75%", 75000, null)]
    [DataRow(Strict, "75%", 75000, null)]
    [DataRow(Transitional, "-12.5%", -12500, null)]
    [DataRow(Strict, "-12.5%", -12500, null)]
    [DataRow(Transitional, "0.001%", 1, null)]
    [DataRow(Strict, "0.001%", 1, null)]
    [DataRow(Transitional, ".5%", 500, "PS0412")]
    [DataRow(Strict, ".5%", 500, "PS0412")]
    [DataRow(Transitional, "33.3335%", 33334, "PS0413")]
    [DataRow(Strict, "33.3335%", 33334, "PS0413")]
    public void Percentage_HasTheSameValueInBothClasses_AndTheSyntaxDecidesTheNote(ConformanceClass conformance, string text, int expectedUnits, string? expectedCode)
    {
        using Harness h = Open(text, conformance);
        Assert.IsTrue(h.Values.TryReadPercentage("val", PercentageType.Percentage, out Ratio value));
        Assert.AreEqual(expectedUnits, value.Units);
        AssertNote(h.Sink, expectedCode, text);
    }

    [TestMethod]
    [DataRow(Transitional, "100000", 100_000, null)]
    [DataRow(Strict, "100000", 100_000, "PS0412")]
    [DataRow(Transitional, "100%", 100_000, null)]
    [DataRow(Strict, "100%", 100_000, null)]
    [DataRow(Transitional, "132%", 132_000, null)]
    [DataRow(Strict, "13200000", 13_200_000, "PS0412")]
    [DataRow(Transitional, "0", 0, null)]
    [DataRow(Strict, "0%", 0, null)]
    public void TextSpacingPercentage_IsAnIntegerOrAPercentStringInBothClasses(ConformanceClass conformance, string text, int expectedUnits, string? expectedCode)
    {
        using Harness h = Open(text, conformance);
        Assert.IsTrue(h.Values.TryReadPercentage("val", PptxValueReader.PercentageRange.TextSpacing, out Ratio value));
        Assert.AreEqual(expectedUnits, value.Units);
        AssertNote(h.Sink, expectedCode, text);
    }

    [TestMethod]
    [DataRow(Transitional, "62500", 62_500, null)]
    [DataRow(Strict, "62500", 62_500, "PS0412")]
    [DataRow(Transitional, "62.5%", 62_500, null)]
    [DataRow(Strict, "62.5%", 62_500, null)]
    [DataRow(Transitional, "1%", 1_000, null)]
    [DataRow(Strict, "100%", 100_000, null)]
    public void TextFontScalePercentage_IsAnIntegerOrAPercentStringInBothClasses(ConformanceClass conformance, string text, int expectedUnits, string? expectedCode)
    {
        using Harness h = Open(text, conformance);
        Assert.IsTrue(h.Values.TryReadPercentage("val", PptxValueReader.PercentageRange.TextFontScale, out Ratio value));
        Assert.AreEqual(expectedUnits, value.Units);
        AssertNote(h.Sink, expectedCode, text);
    }

    [TestMethod]
    [DataRow(Transitional, "25000", 25_000, null)]
    [DataRow(Strict, "25000", 25_000, "PS0412")]
    [DataRow(Transitional, "92.5%", 92_500, null)]
    [DataRow(Strict, "92.5%", 92_500, null)]
    [DataRow(Transitional, "400%", 400_000, null)]
    [DataRow(Strict, "400000", 400_000, "PS0412")]
    public void TextBulletSizePercentage_IsAnIntegerOrAPercentStringInBothClasses(ConformanceClass conformance, string text, int expectedUnits, string? expectedCode)
    {
        using Harness h = Open(text, conformance);
        Assert.IsTrue(h.Values.TryReadPercentage("val", PptxValueReader.PercentageRange.TextBulletSize, out Ratio value));
        Assert.AreEqual(expectedUnits, value.Units);
        AssertNote(h.Sink, expectedCode, text);
    }

    [TestMethod]
    [DataRow("TextSpacing", "14000000", 13_200_000, "ST_TextSpacingPercentOrPercentString")]
    [DataRow("TextSpacing", "-1%", 0, "ST_TextSpacingPercentOrPercentString")]
    [DataRow("TextSpacing", "13201%", 13_200_000, "ST_TextSpacingPercentOrPercentString")]
    [DataRow("TextFontScale", "999", 1_000, "ST_TextFontScalePercentOrPercentString")]
    [DataRow("TextFontScale", "0%", 1_000, "ST_TextFontScalePercentOrPercentString")]
    [DataRow("TextFontScale", "101%", 100_000, "ST_TextFontScalePercentOrPercentString")]
    [DataRow("TextBulletSize", "24%", 25_000, "ST_TextBulletSizePercent")]
    [DataRow("TextBulletSize", "400001", 400_000, "ST_TextBulletSizePercent")]
    [DataRow("TextBulletSize", "3000000%", 400_000, "ST_TextBulletSizePercent")]
    public void RangedPercentage_OutOfRange_IsClampedToTheBoundAndReportedInBothClasses(string rangeName, string text, int expectedUnits, string typeName)
    {
        PptxValueReader.PercentageRange range = rangeName switch
        {
            "TextSpacing" => PptxValueReader.PercentageRange.TextSpacing,
            "TextFontScale" => PptxValueReader.PercentageRange.TextFontScale,
            _ => PptxValueReader.PercentageRange.TextBulletSize,
        };
        foreach (ConformanceClass conformance in new[] { Transitional, Strict })
        {
            using Harness h = Open(text, conformance);
            Assert.IsTrue(h.Values.TryReadPercentage("val", range, out Ratio value), text);
            Assert.AreEqual(expectedUnits, value.Units, text);
            h.Sink.AssertCodes("PS0411");
            Assert.AreEqual(DiagnosticSeverity.Info, h.Sink.Only("PS0411").Severity);
            h.Sink.AssertArgument("PS0411", "value", text);
            h.Sink.AssertArgument("PS0411", "attribute", "val");
            h.Sink.AssertArgument("PS0411", "type", typeName);
            h.Sink.AssertArgument("PS0411", "clamped", expectedUnits.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    public void RangedPercentage_NotAPercentageOrMissing_HasNoValueAndIsReportedOnlyWhenInvalidOrRequired()
    {
        foreach (ConformanceClass conformance in new[] { Transitional, Strict })
        {
            using Harness invalid = Open("abc", conformance);
            Assert.IsFalse(invalid.Values.TryReadPercentage("val", PptxValueReader.PercentageRange.TextSpacing, out Ratio none));
            Assert.AreEqual(0, none.Units);
            invalid.Sink.Only("PS0410");

            using Harness missing = new("other=\"1\"", conformance);
            Assert.IsFalse(missing.Values.TryReadPercentage("val", PptxValueReader.PercentageRange.TextSpacing, out Ratio absent));
            Assert.AreEqual(0, absent.Units);
            missing.Sink.AssertNone();

            using Harness required = new("other=\"1\"", conformance);
            Assert.IsFalse(required.Values.TryReadPercentage("val", PptxValueReader.PercentageRange.TextSpacing, out _, required: true));
            required.Sink.Only("PS0410");
        }
    }

    // ---- measures ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("914400")]
    [DataRow("1in")]
    [DataRow("2.54cm")]
    [DataRow("25.4mm")]
    [DataRow("72pt")]
    [DataRow("6pc")]
    [DataRow("6pi")]
    public void Coordinate_IntegerAndMeasureForms_GiveOneInchInBothClassesWithoutNote(string text)
    {
        foreach (ConformanceClass conformance in new[] { Transitional, Strict })
        {
            using Harness h = Open(text, conformance);
            Assert.IsTrue(h.Values.TryReadCoordinate("val", CoordinateType.Coordinate, out Length value), text);
            Assert.AreEqual(914_400, value.Emu, text);
            h.Sink.AssertNone();
        }
    }

    [TestMethod]
    public void Coordinate_OfATypeThatIsOnlyAnInteger_AcceptsTheMeasureFormWithTheSameNoteInBothClasses()
    {
        foreach (CoordinateType type in new[] { CoordinateType.CoordinateUnqualified, CoordinateType.Coordinate32Unqualified, CoordinateType.PositiveCoordinate, CoordinateType.PositiveCoordinate32 })
        {
            foreach (ConformanceClass conformance in new[] { Transitional, Strict })
            {
                using Harness h = Open("1in", conformance);
                Assert.IsTrue(h.Values.TryReadCoordinate("val", type, out Length value), type.ToString());
                Assert.AreEqual(914_400, value.Emu, type.ToString());
                h.Sink.Only("PS0412");
            }
        }
    }

    [TestMethod]
    [DataRow("1in", 914_400)]
    [DataRow("72pt", 914_400)]
    [DataRow("-0.5in", -457_200)]
    public void UniversalMeasure_IsDecodedWithoutNoteInBothClasses(string text, long expectedEmu)
    {
        foreach (ConformanceClass conformance in new[] { Transitional, Strict })
        {
            using Harness h = Open(text, conformance);
            Assert.IsTrue(h.Values.TryReadUniversalMeasure("val", positiveOnly: false, out Length value), text);
            Assert.AreEqual(expectedEmu, value.Emu, text);
            h.Sink.AssertNone();
        }
    }

    [TestMethod]
    [DataRow("1200", 1_200, null)]
    [DataRow("12pt", 1_200, null)]
    [DataRow("1in", 7_200, null)]
    [DataRow("2.54cm", 7_200, null)]
    [DataRow("0.5in", 3_600, null)]
    [DataRow("1pc", 1_200, null)]
    [DataRow("-12pt", -1_200, null)]
    [DataRow("0", 0, null)]
    [DataRow("+1in", 7_200, "PS0412")]
    [DataRow(".5in", 3_600, "PS0412")]
    [DataRow("1cm", 2_835, null)]
    [DataRow("-1cm", -2_835, null)]
    [DataRow("1mm", 283, null)]
    public void TextPoint_IsAnIntegerInHundredthsOfAPointOrAMeasureInBothClasses(string text, int expectedUnits, string? expectedCode)
    {
        // 1 cm is 360,000 EMU = 2,834.6 units of 127 EMU, which rounds to 2,835; 1 mm is 36,000 EMU = 283.46 units, which rounds to 283.
        foreach (ConformanceClass conformance in new[] { Transitional, Strict })
        {
            using Harness h = Open(text, conformance);
            Assert.IsTrue(h.Values.TryReadTextPoint("val", out int value), text);
            Assert.AreEqual(expectedUnits, value, text);
            AssertNote(h.Sink, expectedCode, text);
        }
    }

    [TestMethod]
    [DataRow("400001", 400_000)]
    [DataRow("-400001", -400_000)]
    [DataRow("100in", 400_000)]
    [DataRow("-100in", -400_000)]
    [DataRow("99999999999999999999in", 400_000)]
    public void TextPoint_OutOfRange_IsClampedToTheBoundAndReportedInBothClasses(string text, int expectedUnits)
    {
        foreach (ConformanceClass conformance in new[] { Transitional, Strict })
        {
            using Harness h = Open(text, conformance);
            Assert.IsTrue(h.Values.TryReadTextPoint("val", out int value), text);
            Assert.AreEqual(expectedUnits, value, text);
            h.Sink.AssertCodes("PS0411");
            h.Sink.AssertArgument("PS0411", "type", "ST_TextPoint");
            h.Sink.AssertArgument("PS0411", "clamped", expectedUnits.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    [DataRow("1 in", "PS0418")]
    [DataRow("1IN", "PS0418")]
    [DataRow("12xx", "PS0418")]
    [DataRow("true", "PS0418")]
    [DataRow("1e2", "PS0410")]
    [DataRow("12.5", "PS0412")]
    public void TextPoint_NotAValue_IsReportedWithTheCodeOfItsShapeInBothClasses(string text, string code)
    {
        // "12.5" is an integer with a decimal point: it is rounded (to 13, ties away from zero) and noted, so it is a value.
        foreach (ConformanceClass conformance in new[] { Transitional, Strict })
        {
            using Harness h = Open(text, conformance);
            bool has = h.Values.TryReadTextPoint("val", out int value);
            Assert.AreEqual(code == "PS0412", has, text);
            Assert.AreEqual(code == "PS0412" ? 13 : 0, value, text);
            h.Sink.Only(code);
        }
    }

    [TestMethod]
    public void TextPoint_MissingOrEmpty_IsNotAValueAndIsReportedOnlyWhenRequired()
    {
        using Harness optional = new("other=\"1\"", Transitional);
        Assert.IsFalse(optional.Values.TryReadTextPoint("val", out int value));
        Assert.AreEqual(0, value);
        optional.Sink.AssertNone();

        using Harness required = new("val=\"\"", Strict);
        Assert.IsFalse(required.Values.TryReadTextPoint("val", out _, required: true));
        required.Sink.Only("PS0410");
    }

    // ---- booleans ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("true", true)]
    [DataRow("1", true)]
    [DataRow("false", false)]
    [DataRow("0", false)]
    public void Boolean_BothLexicalFormsAreCanonicalInBothClasses(string text, bool expected)
    {
        foreach (ConformanceClass conformance in new[] { Transitional, Strict })
        {
            using Harness plain = Open(text, conformance);
            Assert.IsTrue(plain.Values.TryReadBoolean("val", out bool asBoolean), text);
            Assert.AreEqual(expected, asBoolean, text);
            plain.Sink.AssertNone();

            using Harness onOff = Open(text, conformance);
            Assert.IsTrue(onOff.Values.TryReadOnOff("val", out bool asOnOff), text);
            Assert.AreEqual(expected, asOnOff, text);
            onOff.Sink.AssertNone();
        }
    }

    [TestMethod]
    [DataRow(Transitional, "on", true, null)]
    [DataRow(Strict, "on", true, "PS0412")]
    [DataRow(Transitional, "off", false, null)]
    [DataRow(Strict, "off", false, "PS0412")]
    public void OnOff_OnAndOffAreAcceptedInBothClasses_AndOnlyTheSyntaxDecidesTheNote(ConformanceClass conformance, string text, bool expected, string? expectedCode)
    {
        using Harness h = Open(text, conformance);
        Assert.IsTrue(h.Values.TryReadOnOff("val", out bool value));
        Assert.AreEqual(expected, value);
        AssertNote(h.Sink, expectedCode, text);
    }

    [TestMethod]
    [DataRow("on")]
    [DataRow("off")]
    [DataRow("yes")]
    public void Boolean_OfAnXsdBooleanAttribute_DoesNotTakeOnAndOff(string text)
    {
        foreach (ConformanceClass conformance in new[] { Transitional, Strict })
        {
            using Harness h = Open(text, conformance);
            Assert.IsFalse(h.Values.TryReadBoolean("val", out bool value), text);
            Assert.IsFalse(value, text);
            h.Sink.Only("PS0414");
        }
    }

    // ---- syntax as the default --------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void TheSyntaxOfTheClass_IsTheDefaultForEveryFormOfEveryType()
    {
        // The same texts in a Strict and a Transitional package: the values are equal, and the notes are those of the class.
        (string Text, string? InTransitional, string? InStrict)[] forms =
        [
            ("50000", null, "PS0412"),
            ("50%", null, null),
        ];
        foreach ((string text, string? inTransitional, string? inStrict) in forms)
        {
            using Harness t = Open(text, Transitional);
            using Harness s = Open(text, Strict);
            Assert.IsTrue(t.Values.TryReadPercentage("val", PptxValueReader.PercentageRange.TextSpacing, out Ratio fromTransitional));
            Assert.IsTrue(s.Values.TryReadPercentage("val", PptxValueReader.PercentageRange.TextSpacing, out Ratio fromStrict));
            Assert.AreEqual(50_000, fromTransitional.Units);
            Assert.AreEqual(fromTransitional, fromStrict);
            AssertNote(t.Sink, inTransitional, text);
            AssertNote(s.Sink, inStrict, text);
        }
    }
}
