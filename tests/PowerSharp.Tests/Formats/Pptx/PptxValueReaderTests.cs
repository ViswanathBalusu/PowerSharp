// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the value helpers of the PPTX mappers (<see cref="PptxValueReader"/>, T21.01.05, FR-PPTX-027): percentages, universal measures and coordinates,
/// booleans, angles and the other chapter 04 types in the Transitional and the Strict value syntax, with the diagnostic that each outcome asks for. The
/// documents are written by hand and the expected values (EMU counts, 1/100,000 units, codes) are worked out from the ECMA-376 definitions of the types,
/// not taken from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-027")]
public sealed class PptxValueReaderTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";

    // 1 inch = 914,400 EMU; 1 percent = 1,000 units of 1/100,000.
    private const long EmuPerInch = 914_400;

    // The range of ST_Coordinate, ECMA-376 Part 1 section 20.1.10.16 (the bounds are not symmetric).
    private const long MaxCoordinateEmu = 27_273_042_316_900;
    private const long MinCoordinateEmu = -27_273_042_329_600;

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    // One load over one part whose first element is <a:t1 xmlns:a="..." ATTRIBUTES/>, with the reader positioned on that element.
    private sealed class Harness : IDisposable
    {
        private readonly OperationScope _scope;
        private readonly PptxPartReader _reader;

        public Harness(string attributes, ConformanceClass conformance, string? more = null)
        {
            Sink = new RecordingDiagnosticsSink();
            _scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            var context = new PptxReadContext(_scope, conformance: conformance);
            string xml = "<a:root xmlns:a=\"" + A + "\"><a:t1 " + attributes + "/>" + more + "</a:root>";
            _reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
            while (_reader.Read() && !(_reader.NodeType == XmlNodeType.Element && _reader.LocalName == "t1"))
            {
            }

            Values = new PptxValueReader(context, _reader);
        }

        public RecordingDiagnosticsSink Sink { get; }

        public PptxValueReader Values { get; }

        public PptxPartReader Reader => _reader;

        // Moves to the next element of the part, which is the one of the second attribute list.
        public void NextElement()
        {
            while (_reader.Read() && _reader.NodeType != XmlNodeType.Element)
            {
            }
        }

        public void Dispose()
        {
            _reader.Dispose();
            _scope.Dispose();
        }
    }

    private static Harness Open(string attributes, ConformanceClass conformance = ConformanceClass.Transitional, string? more = null)
    {
        return new Harness(attributes, conformance, more);
    }

    // The conformance classes of the tests that must give the same result in both syntaxes.
    private static readonly ConformanceClass[] s_bothClasses = [ConformanceClass.Transitional, ConformanceClass.Strict];

    // ---- syntax -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void SyntaxFor_FollowsTheConformanceClass()
    {
        Assert.AreEqual(OoxmlValueSyntax.Transitional, PptxValueReader.SyntaxFor(ConformanceClass.Transitional));
        Assert.AreEqual(OoxmlValueSyntax.Strict, PptxValueReader.SyntaxFor(ConformanceClass.Strict));
        using Harness strict = Open("v=\"1\"", ConformanceClass.Strict);
        using Harness transitional = Open("v=\"1\"", ConformanceClass.Transitional);
        Assert.AreEqual(OoxmlValueSyntax.Strict, strict.Values.Syntax);
        Assert.AreEqual(OoxmlValueSyntax.Transitional, transitional.Values.Syntax);
    }

    // ---- percentages ------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("75000", 75000)]
    [DataRow("75%", 75000)]
    [DataRow("12.5%", 12500)]
    [DataRow("-12.5%", -12500)]
    [DataRow(" 100% ", 100000)]
    public void Percentage_BothLexicalFormsAreAcceptedInTheTransitionalSyntax(string text, int expectedUnits)
    {
        using Harness h = Open("val=\"" + text + "\"");
        Assert.IsTrue(h.Values.TryReadPercentage("val", PercentageType.Percentage, out Ratio value));
        Assert.AreEqual(expectedUnits, value.Units);
        h.Sink.AssertNone();
    }

    [TestMethod]
    public void Percentage_StrictSyntax_PercentFormIsCanonicalAndIntegerFormIsNoted()
    {
        using (Harness canonical = Open("val=\"75%\"", ConformanceClass.Strict))
        {
            Assert.IsTrue(canonical.Values.TryReadPercentage("val", PercentageType.Percentage, out Ratio value));
            Assert.AreEqual(75000, value.Units);
            canonical.Sink.AssertNone();
        }

        using (Harness integer = Open("val=\"75000\"", ConformanceClass.Strict))
        {
            Assert.IsTrue(integer.Values.TryReadPercentage("val", PercentageType.Percentage, out Ratio value));
            Assert.AreEqual(75000, value.Units);
            Diagnostic note = integer.Sink.Only("PS0412");
            Assert.AreEqual(DiagnosticSeverity.Info, note.Severity);
        }
    }

    [TestMethod]
    public void Percentage_MoreThanThreeDecimals_IsRoundedToNearestAwayFromZeroAndNoted()
    {
        // 33.3335 percent is 33,333.5 units: the tie goes away from zero.
        using Harness h = Open("val=\"33.3335%\"");
        Assert.IsTrue(h.Values.TryReadPercentage("val", PercentageType.Percentage, out Ratio value));
        Assert.AreEqual(33334, value.Units);
        h.Sink.Only("PS0413");
    }

    [TestMethod]
    [DataRow(ConformanceClass.Transitional, "150%", 100000, "150%")]
    [DataRow(ConformanceClass.Strict, "150%", 100000, "150%")]
    [DataRow(ConformanceClass.Transitional, "-5%", 0, "-5%")]
    [DataRow(ConformanceClass.Strict, "-5%", 0, "-5%")]
    [DataRow(ConformanceClass.Transitional, "250000", 100000, "250000")]
    [DataRow(ConformanceClass.Transitional, "-1", 0, "-1")]
    public void Percentage_OutOfRangeIsClampedAndReported(ConformanceClass conformance, string text, int expectedUnits, string expectedValueInMessage)
    {
        using Harness h = Open("val=\"" + text + "\"", conformance);
        Assert.IsTrue(h.Values.TryReadPercentage("val", PercentageType.PositiveFixedPercentage, out Ratio value));
        Assert.AreEqual(expectedUnits, value.Units);
        Diagnostic diagnostic = h.Sink.Only("PS0411");
        Assert.AreEqual(DiagnosticSeverity.Info, diagnostic.Severity);
        Assert.Contains("The value " + expectedValueInMessage + " of val is outside the range of ST_PositiveFixedPercentage and was clamped to "
            + expectedUnits.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".", diagnostic.Message);
    }

    [TestMethod]
    public void Percentage_BeyondTheRangeOfTheModel_IsClampedToTheLargestUnitCount()
    {
        // 3,000,000% is 3,000,000,000 units, above 2,147,483,647 (int.MaxValue) of ST_Percentage.
        using Harness h = Open("val=\"3000000%\"");
        Assert.IsTrue(h.Values.TryReadPercentage("val", PercentageType.Percentage, out Ratio value));
        Assert.AreEqual(2_147_483_647, value.Units);
        h.Sink.Only("PS0411");
    }

    [TestMethod]
    [DataRow(ConformanceClass.Transitional)]
    [DataRow(ConformanceClass.Strict)]
    public void Percentage_NotAPercentage_IsInvalidAndHasNoValue(ConformanceClass conformance)
    {
        foreach (string text in new[] { "abc", "5 %", "5%%", "1e3", "%" })
        {
            using Harness h = Open("val=\"" + text + "\"", conformance);
            Assert.IsFalse(h.Values.TryReadPercentage("val", PercentageType.Percentage, out Ratio value), text);
            Assert.AreEqual(0, value.Units, text);
            h.Sink.Only("PS0410");
        }
    }

    // ---- universal measures and coordinates -------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("1in", 914400)]
    [DataRow("2.54cm", 914400)]
    [DataRow("25.4mm", 914400)]
    [DataRow("72pt", 914400)]
    [DataRow("1pc", 152400)]
    [DataRow("1pi", 152400)]
    [DataRow("0.5in", 457200)]
    [DataRow("-1in", -914400)]
    public void UniversalMeasure_IsConvertedExactlyToEmu(string text, long expectedEmu)
    {
        using Harness h = Open("w=\"" + text + "\"");
        Assert.IsTrue(h.Values.TryReadUniversalMeasure("w", positiveOnly: false, out Length value));
        Assert.AreEqual(expectedEmu, value.Emu);
        h.Sink.AssertNone();
    }

    [TestMethod]
    [DataRow("+1in", 914400)]
    [DataRow(".5in", 457200)]
    public void UniversalMeasure_NonCanonicalNumberForm_IsAcceptedAndNoted(string text, long expectedEmu)
    {
        using Harness h = Open("w=\"" + text + "\"");
        Assert.IsTrue(h.Values.TryReadUniversalMeasure("w", positiveOnly: false, out Length value));
        Assert.AreEqual(expectedEmu, value.Emu);
        h.Sink.Only("PS0412");
    }

    [TestMethod]
    [DataRow("1 in", false)]
    [DataRow("1IN", false)]
    [DataRow("1", false)]
    [DataRow("1xx", false)]
    [DataRow("1e2in", false)]
    [DataRow("-1in", true)]
    public void UniversalMeasure_Invalid_IsReportedWithItsOwnCode(string text, bool positiveOnly)
    {
        using Harness h = Open("w=\"" + text + "\"");
        Assert.IsFalse(h.Values.TryReadUniversalMeasure("w", positiveOnly, out Length value));
        Assert.AreEqual(0, value.Emu);
        Diagnostic diagnostic = h.Sink.Only("PS0418");
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
    }

    [TestMethod]
    public void Coordinate_IsAnIntegerOrAUniversalMeasureInBothSyntaxes()
    {
        foreach (ConformanceClass conformance in s_bothClasses)
        {
            using Harness integer = Open("x=\"914400\"", conformance);
            Assert.IsTrue(integer.Values.TryReadCoordinate("x", CoordinateType.Coordinate, out Length asInteger));
            Assert.AreEqual(EmuPerInch, asInteger.Emu);
            integer.Sink.AssertNone();

            using Harness measure = Open("x=\"1in\"", conformance);
            Assert.IsTrue(measure.Values.TryReadCoordinate("x", CoordinateType.Coordinate, out Length asMeasure));
            Assert.AreEqual(EmuPerInch, asMeasure.Emu);
            measure.Sink.AssertNone();
        }
    }

    [TestMethod]
    public void Coordinate_MeasureInATypeThatAllowsOnlyIntegers_IsAcceptedAndNoted()
    {
        using Harness h = Open("x=\"1in\"", ConformanceClass.Transitional);
        Assert.IsTrue(h.Values.TryReadCoordinate("x", CoordinateType.CoordinateUnqualified, out Length value));
        Assert.AreEqual(EmuPerInch, value.Emu);
        h.Sink.Only("PS0412");
    }

    [TestMethod]
    public void Coordinate_FractionalInteger_IsRoundedAwayFromZeroAndNoted()
    {
        using Harness h = Open("x=\"12.5\"");
        Assert.IsTrue(h.Values.TryReadCoordinate("x", CoordinateType.CoordinateUnqualified, out Length value));
        Assert.AreEqual(13, value.Emu);
        h.Sink.Only("PS0412");
    }

    [TestMethod]
    [DataRow(ConformanceClass.Transitional, CoordinateType.Coordinate, "27273042316901", MaxCoordinateEmu, "ST_Coordinate")]
    [DataRow(ConformanceClass.Strict, CoordinateType.Coordinate, "27273042316901", MaxCoordinateEmu, "ST_Coordinate")]
    [DataRow(ConformanceClass.Transitional, CoordinateType.Coordinate, "-27273042329601", MinCoordinateEmu, "ST_Coordinate")]
    [DataRow(ConformanceClass.Strict, CoordinateType.Coordinate32, "3000000000", 2_147_483_647L, "ST_Coordinate32")]
    [DataRow(ConformanceClass.Transitional, CoordinateType.Coordinate32, "-3000000000", -2_147_483_648L, "ST_Coordinate32")]
    [DataRow(ConformanceClass.Transitional, CoordinateType.PositiveCoordinate, "-1", 0L, "ST_PositiveCoordinate")]
    [DataRow(ConformanceClass.Strict, CoordinateType.PositiveCoordinate, "-1in", 0L, "ST_PositiveCoordinate")]
    public void Coordinate_OutOfRange_IsClampedToTheBoundAndReported(ConformanceClass conformance, CoordinateType type, string text, long expectedEmu, string typeName)
    {
        using Harness h = Open("x=\"" + text + "\"", conformance);
        Assert.IsTrue(h.Values.TryReadCoordinate("x", type, out Length value));
        Assert.AreEqual(expectedEmu, value.Emu);
        Diagnostic diagnostic = h.Sink.Only("PS0411");
        Assert.Contains("outside the range of " + typeName + " and was clamped to "
            + expectedEmu.ToString(System.Globalization.CultureInfo.InvariantCulture), diagnostic.Message);
    }

    [TestMethod]
    public void Coordinate_NotANumber_IsInvalid()
    {
        foreach (string text in new[] { "abc", "1 in", "0x10", "1,5" })
        {
            using Harness h = Open("x=\"" + text + "\"");
            Assert.IsFalse(h.Values.TryReadCoordinate("x", CoordinateType.Coordinate, out Length value), text);
            Assert.AreEqual(0, value.Emu, text);
            Assert.AreEqual(1, h.Sink.Count, text);
            Assert.AreEqual(DiagnosticSeverity.Warning, h.Sink.Diagnostics[0].Severity, text);
        }
    }

    // ---- booleans ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("true", true)]
    [DataRow("1", true)]
    [DataRow("false", false)]
    [DataRow("0", false)]
    [DataRow(" true ", true)]
    public void Boolean_AcceptsTheFourXsdForms(string text, bool expected)
    {
        foreach (ConformanceClass conformance in s_bothClasses)
        {
            using Harness h = Open("b=\"" + text + "\"", conformance);
            Assert.IsTrue(h.Values.TryReadBoolean("b", out bool value));
            Assert.AreEqual(expected, value);
            h.Sink.AssertNone();
        }
    }

    [TestMethod]
    [DataRow("on")]
    [DataRow("TRUE")]
    [DataRow("True")]
    [DataRow("yes")]
    [DataRow("2")]
    public void Boolean_AnythingElse_IsInvalidInBothSyntaxes(string text)
    {
        foreach (ConformanceClass conformance in s_bothClasses)
        {
            using Harness h = Open("b=\"" + text + "\"", conformance);
            Assert.IsFalse(h.Values.TryReadBoolean("b", out bool value));
            Assert.IsFalse(value);
            h.Sink.Only("PS0414");
        }
    }

    [TestMethod]
    [DataRow("on", true)]
    [DataRow("off", false)]
    public void OnOff_Transitional_AcceptsOnAndOffAsCanonical(string text, bool expected)
    {
        using Harness h = Open("b=\"" + text + "\"", ConformanceClass.Transitional);
        Assert.IsTrue(h.Values.TryReadOnOff("b", out bool value));
        Assert.AreEqual(expected, value);
        h.Sink.AssertNone();
    }

    [TestMethod]
    [DataRow("on", true)]
    [DataRow("off", false)]
    public void OnOff_Strict_AcceptsOnAndOffAsNonCanonical(string text, bool expected)
    {
        using Harness h = Open("b=\"" + text + "\"", ConformanceClass.Strict);
        Assert.IsTrue(h.Values.TryReadOnOff("b", out bool value));
        Assert.AreEqual(expected, value);
        h.Sink.Only("PS0412");
    }

    [TestMethod]
    public void OnOff_TheXsdFormsAreCanonicalInBothSyntaxesAndOtherTextIsInvalid()
    {
        foreach (ConformanceClass conformance in s_bothClasses)
        {
            using (Harness h = Open("b=\"1\"", conformance))
            {
                Assert.IsTrue(h.Values.TryReadOnOff("b", out bool value));
                Assert.IsTrue(value);
                h.Sink.AssertNone();
            }

            using (Harness h = Open("b=\"On\"", conformance))
            {
                Assert.IsFalse(h.Values.TryReadOnOff("b", out bool value));
                Assert.IsFalse(value);
                h.Sink.Only("PS0414");
            }
        }
    }

    // ---- angles and integers ----------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Angle_InRange_IsReadInSixtyThousandthsOfADegree()
    {
        using Harness h = Open("rot=\"5400000\"");
        Assert.IsTrue(h.Values.TryReadAngle("rot", AngleType.Angle, out Angle value));
        Assert.AreEqual(5_400_000, value.Units);
        h.Sink.AssertNone();
    }

    [TestMethod]
    [DataRow(AngleType.PositiveFixedAngle, "21600000", 0, "ST_PositiveFixedAngle")]
    [DataRow(AngleType.PositiveFixedAngle, "-1", 21_599_999, "ST_PositiveFixedAngle")]
    [DataRow(AngleType.FixedAngle, "5400000", 5_399_999, "ST_FixedAngle")]
    [DataRow(AngleType.FixedAngle, "-9000000", -5_399_999, "ST_FixedAngle")]
    public void Angle_OutOfRange_IsClampedOrNormalizedAndReported(AngleType type, string text, int expectedUnits, string typeName)
    {
        using Harness h = Open("rot=\"" + text + "\"");
        Assert.IsTrue(h.Values.TryReadAngle("rot", type, out Angle value));
        Assert.AreEqual(expectedUnits, value.Units);
        Diagnostic diagnostic = h.Sink.Only("PS0411");
        Assert.Contains("outside the range of " + typeName + " and was clamped to "
            + expectedUnits.ToString(System.Globalization.CultureInfo.InvariantCulture), diagnostic.Message);
    }

    [TestMethod]
    public void Integer_InRange_IsReadAndOutOfRangeIsClamped()
    {
        using (Harness h = Open("n=\"+7\""))
        {
            Assert.IsTrue(h.Values.TryReadInteger("n", 0, 255, out long value));
            Assert.AreEqual(7, value);
            h.Sink.AssertNone();
        }

        using (Harness h = Open("n=\"300\""))
        {
            Assert.IsTrue(h.Values.TryReadInteger("n", 0, 255, out long value));
            Assert.AreEqual(255, value);
            h.Sink.Only("PS0411");
        }

        using (Harness h = Open("n=\"-1\""))
        {
            Assert.IsTrue(h.Values.TryReadInteger("n", 0, 255, out long value));
            Assert.AreEqual(0, value);
            h.Sink.Only("PS0411");
        }
    }

    [TestMethod]
    public void Integer_FractionalOrMalformed_IsRoundedOrInvalid()
    {
        using (Harness h = Open("n=\"12.5\""))
        {
            Assert.IsTrue(h.Values.TryReadInteger("n", 0, 255, out long value));
            Assert.AreEqual(13, value);
            h.Sink.Only("PS0412");
        }

        foreach (string text in new[] { "1e3", "0x10", "1,000", "\u0661\u0662" })
        {
            using Harness h = Open("n=\"" + text + "\"");
            Assert.IsFalse(h.Values.TryReadInteger("n", 0, 255, out long value), text);
            Assert.AreEqual(0, value, text);
            h.Sink.Only("PS0410");
        }
    }

    [TestMethod]
    public void Double_ReadsTheXsdLexicalSpace()
    {
        using (Harness h = Open("d=\"1.5e2\""))
        {
            Assert.IsTrue(h.Values.TryReadDouble("d", out double value));
            Assert.AreEqual(150.0, value);
            h.Sink.AssertNone();
        }

        using (Harness h = Open("d=\"-INF\""))
        {
            Assert.IsTrue(h.Values.TryReadDouble("d", out double value));
            Assert.IsTrue(double.IsNegativeInfinity(value));
        }

        using (Harness h = Open("d=\"one\""))
        {
            Assert.IsFalse(h.Values.TryReadDouble("d", out double value));
            Assert.AreEqual(0.0, value);
            h.Sink.Only("PS0410");
        }
    }

    // ---- missing and empty values -----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void MissingOrEmpty_IsNotAValueAndIsReportedOnlyWhenRequired()
    {
        using (Harness h = Open("other=\"1\""))
        {
            Assert.IsFalse(h.Values.TryReadPercentage("val", PercentageType.Percentage, out Ratio value));
            Assert.AreEqual(0, value.Units);
            Assert.IsFalse(h.Values.TryReadBoolean("val", out _));
            Assert.IsFalse(h.Values.TryReadCoordinate("val", CoordinateType.Coordinate, out _));
            Assert.IsFalse(h.Values.TryReadAngle("val", AngleType.Angle, out _));
            h.Sink.AssertNone();
        }

        using (Harness h = Open("val=\"\" w=\"  \""))
        {
            Assert.IsFalse(h.Values.TryReadPercentage("val", PercentageType.Percentage, out _));
            Assert.IsFalse(h.Values.TryReadCoordinate("w", CoordinateType.Coordinate, out _));
            h.Sink.AssertNone();
        }

        using (Harness h = Open("other=\"1\""))
        {
            Assert.IsFalse(h.Values.TryReadPercentage("val", PercentageType.Percentage, out _, required: true));
            Diagnostic diagnostic = h.Sink.Only("PS0410");
            Assert.AreEqual("a:root/a:t1/@val", diagnostic.Location?.XmlPath);
        }

        using (Harness h = Open("val=\"\""))
        {
            Assert.IsFalse(h.Values.TryReadBoolean("val", out _, required: true));
            h.Sink.Only("PS0410");
        }
    }

    // ---- strings, identifiers and dates -----------------------------------------------------------------------------------------------

    [TestMethod]
    public void String_ResolvesXstringEscapesAndKeepsAnEmptyValue()
    {
        using (Harness h = Open("s=\"_x0041_BC\""))
        {
            Assert.IsTrue(h.Values.TryReadString("s", out string? value));
            Assert.AreEqual("ABC", value);
        }

        using (Harness h = Open("s=\"\""))
        {
            Assert.IsTrue(h.Values.TryReadString("s", out string? value));
            Assert.AreEqual(string.Empty, value);
        }

        using (Harness h = Open("o=\"x\""))
        {
            Assert.IsFalse(h.Values.TryReadString("s", out string? value));
            Assert.IsNull(value);
            h.Sink.AssertNone();
        }

        using (Harness h = Open("o=\"x\""))
        {
            Assert.IsFalse(h.Values.TryReadString("s", out _, required: true));
            h.Sink.Only("PS0410");
        }
    }

    [TestMethod]
    public void Language_WellFormedIsOkAndOtherTextIsKeptAndNoted()
    {
        using (Harness h = Open("lang=\"en-US\""))
        {
            Assert.IsTrue(h.Values.TryReadLanguage("lang", out string? value));
            Assert.AreEqual("en-US", value);
            h.Sink.AssertNone();
        }

        using (Harness h = Open("lang=\"en_US\""))
        {
            Assert.IsTrue(h.Values.TryReadLanguage("lang", out string? value));
            Assert.AreEqual("en_US", value);
            h.Sink.Only("PS0412");
        }

        using (Harness h = Open("lang=\"\""))
        {
            Assert.IsFalse(h.Values.TryReadLanguage("lang", out string? value));
            Assert.IsNull(value);
            h.Sink.AssertNone();
        }
    }

    [TestMethod]
    public void Guid_BracedIsOkUnbracedIsNotedAndOtherTextIsInvalid()
    {
        var expected = new Guid("01234567-89ab-cdef-0123-456789abcdef");
        using (Harness h = Open("id=\"{01234567-89AB-CDEF-0123-456789ABCDEF}\""))
        {
            Assert.IsTrue(h.Values.TryReadGuid("id", out Guid value));
            Assert.AreEqual(expected, value);
            h.Sink.AssertNone();
        }

        using (Harness h = Open("id=\"01234567-89AB-CDEF-0123-456789ABCDEF\""))
        {
            Assert.IsTrue(h.Values.TryReadGuid("id", out Guid value));
            Assert.AreEqual(expected, value);
            h.Sink.Only("PS0412");
        }

        using (Harness h = Open("id=\"not-a-guid\""))
        {
            Assert.IsFalse(h.Values.TryReadGuid("id", out Guid value));
            Assert.AreEqual(Guid.Empty, value);
            h.Sink.Only("PS0415");
        }
    }

    [TestMethod]
    public void HexColor_SixDigitsAreReadAndOtherTextIsInvalid()
    {
        using (Harness h = Open("c=\"FF8000\""))
        {
            Assert.IsTrue(h.Values.TryReadHexColor("c", out Rgb24 value));
            Assert.AreEqual(255, value.R);
            Assert.AreEqual(128, value.G);
            Assert.AreEqual(0, value.B);
            h.Sink.AssertNone();
        }

        foreach (string text in new[] { "GG0000", "FF80", "#FF8000" })
        {
            using Harness h = Open("c=\"" + text + "\"");
            Assert.IsFalse(h.Values.TryReadHexColor("c", out _), text);
            h.Sink.Only("PS0417");
        }
    }

    [TestMethod]
    public void DateTime_W3cdtfIsReadAndOtherTextIsInvalid()
    {
        using (Harness h = Open("created=\"2024-05-06T07:08:09Z\""))
        {
            Assert.IsTrue(h.Values.TryReadDateTime("created", out W3cDateTime value));
            Assert.AreEqual(new DateTimeOffset(2024, 5, 6, 7, 8, 9, TimeSpan.Zero), value.Value);
            h.Sink.AssertNone();
        }

        using (Harness h = Open("created=\"yesterday\""))
        {
            Assert.IsFalse(h.Values.TryReadDateTime("created", out _));
            h.Sink.Only("PS0416");
        }
    }

    // ---- attribute groups -------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Point2D_ReadsTwoCoordinatesInEitherForm()
    {
        using Harness h = Open("x=\"914400\" y=\"1in\"");
        Assert.IsTrue(h.Values.TryReadPoint2D("x", "y", out Point2D value));
        Assert.AreEqual(EmuPerInch, value.X.Emu);
        Assert.AreEqual(EmuPerInch, value.Y.Emu);
        h.Sink.AssertNone();
    }

    [TestMethod]
    public void Point2D_BothMissing_IsNotAValueAndIsReportedOnlyWhenRequired()
    {
        using (Harness h = Open("o=\"1\""))
        {
            Assert.IsFalse(h.Values.TryReadPoint2D("x", "y", out _));
            h.Sink.AssertNone();
        }

        using (Harness h = Open("o=\"1\""))
        {
            Assert.IsFalse(h.Values.TryReadPoint2D("x", "y", out _, required: true));
            h.Sink.Only("PS0410");
        }

        using (Harness h = Open("x=\"5\""))
        {
            Assert.IsFalse(h.Values.TryReadPoint2D("x", "y", out Point2D value));
            Assert.AreEqual(default(Point2D), value);
            h.Sink.Only("PS0410");
        }
    }

    [TestMethod]
    public void PositiveSize2D_NegativeExtent_IsClampedToZeroAndReportedWithBothAttributes()
    {
        using Harness h = Open("cx=\"-5\" cy=\"10\"");
        Assert.IsTrue(h.Values.TryReadPositiveSize2D("cx", "cy", out Size2D value));
        Assert.AreEqual(0, value.Width.Emu);
        Assert.AreEqual(10, value.Height.Emu);
        Diagnostic diagnostic = h.Sink.Only("PS0411");
        Assert.Contains("The value -5,10 of cx,cy is outside the range of CT_PositiveSize2D and was clamped to 0,10.", diagnostic.Message);
        Assert.AreEqual("a:root/a:t1/@cx", diagnostic.Location?.XmlPath);
    }

    [TestMethod]
    public void RelativeRect_ReadsPercentagesInBothFormsAndDefaultsToZero()
    {
        using Harness h = Open("l=\"10000\" t=\"25%\" r=\"-5%\"");
        Assert.IsTrue(h.Values.TryReadRelativeRect(out RelativeRect value));
        Assert.AreEqual(10000, value.Left.Units);
        Assert.AreEqual(25000, value.Top.Units);
        Assert.AreEqual(-5000, value.Right.Units);
        Assert.AreEqual(0, value.Bottom.Units);
        h.Sink.AssertNone();
    }

    [TestMethod]
    public void RelativeRect_WithoutAttributes_IsNoneWithoutDiagnostics()
    {
        foreach (ConformanceClass conformance in s_bothClasses)
        {
            using Harness h = Open(string.Empty, conformance);
            Assert.IsTrue(h.Values.TryReadRelativeRect(out RelativeRect value));
            Assert.AreEqual(RelativeRect.None, value);
            h.Sink.AssertNone();
        }
    }

    [TestMethod]
    public void RelativeRect_StrictSyntax_NotesTheIntegerForm_AndInvalidTextIsNotAValue()
    {
        using (Harness h = Open("l=\"10000\" t=\"25%\"", ConformanceClass.Strict))
        {
            Assert.IsTrue(h.Values.TryReadRelativeRect(out RelativeRect value));
            Assert.AreEqual(10000, value.Left.Units);
            Assert.AreEqual(25000, value.Top.Units);
            h.Sink.Only("PS0412");
        }

        using (Harness h = Open("l=\"x\""))
        {
            Assert.IsFalse(h.Values.TryReadRelativeRect(out RelativeRect value));
            Assert.AreEqual(default(RelativeRect), value);
            h.Sink.Only("PS0410");
        }
    }

    // ---- diagnostics: location and de-duplication -------------------------------------------------------------------------------------

    [TestMethod]
    public void Diagnostic_NamesThePartTheElementPathTheAttributeAndTheLine()
    {
        using Harness h = Open("val=\"bad\"");
        Assert.IsFalse(h.Values.TryReadPercentage("val", PercentageType.Percentage, out _));
        Diagnostic diagnostic = h.Sink.Only("PS0410");
        Assert.IsNotNull(diagnostic.Location);
        Assert.AreEqual(SlidePart, diagnostic.Location.PartName);
        Assert.AreEqual("a:root/a:t1/@val", diagnostic.Location.XmlPath);
        Assert.AreEqual(1, diagnostic.Location.Line);
    }

    [TestMethod]
    public void Diagnostic_OfTextThatTheMapperHas_NamesTheElementAndOnlyAnAttributeWhenAsked()
    {
        using Harness h = Open("o=\"1\"");
        Assert.IsFalse(h.Values.TryParseBoolean("maybe", "val", out _));
        Assert.IsFalse(h.Values.TryParseBoolean("maybe", "flag", out _, isAttribute: true));
        Assert.HasCount(2, h.Sink.Diagnostics);
        Assert.AreEqual("a:root/a:t1", h.Sink.Diagnostics[0].Location?.XmlPath);
        Assert.AreEqual("a:root/a:t1/@flag", h.Sink.Diagnostics[1].Location?.XmlPath);
    }

    [TestMethod]
    public void TryParse_DecodesTextWithTheSameCodecsAsTheAttributeForm()
    {
        using Harness h = Open("o=\"1\"", ConformanceClass.Strict);
        Assert.IsTrue(h.Values.TryParsePercentage("50%", "val", PercentageType.Percentage, out Ratio percentage));
        Assert.AreEqual(50000, percentage.Units);
        Assert.IsTrue(h.Values.TryParseCoordinate("2in", "val", CoordinateType.Coordinate, out Length coordinate));
        Assert.AreEqual(2 * EmuPerInch, coordinate.Emu);
        Assert.IsTrue(h.Values.TryParseOnOff("off", "val", out bool flag));
        Assert.IsFalse(flag);
        Assert.IsTrue(h.Values.TryParseUniversalMeasure("1cm", "val", positiveOnly: true, out Length measure));
        Assert.AreEqual(360_000, measure.Emu);
        Assert.IsTrue(h.Values.TryParseAngle("90", "val", AngleType.Angle, out Angle angle));
        Assert.AreEqual(90, angle.Units);

        // Only the Strict "off" is noted.
        h.Sink.Only("PS0412");
    }

    [TestMethod]
    public void Diagnostic_IsDeliveredOncePerPartAndAttributeName()
    {
        // FR-DIA-042: the key is the attribute name, so a part with the same fault on thousands of elements gives one diagnostic.
        using Harness h = Open("val=\"bad\"", more: "<a:t2 val=\"worse\"/>");
        Assert.IsFalse(h.Values.TryReadPercentage("val", PercentageType.Percentage, out _));
        h.NextElement();
        Assert.IsFalse(h.Values.TryReadPercentage("val", PercentageType.Percentage, out _));
        Assert.IsFalse(h.Values.TryReadPercentage("other", PercentageType.Percentage, out _, required: true));
        Assert.AreEqual(2, h.Sink.Count);
        Assert.AreEqual("a:root/a:t1/@val", h.Sink.Diagnostics[0].Location?.XmlPath);
        Assert.AreEqual("a:root/a:t2/@other", h.Sink.Diagnostics[1].Location?.XmlPath);
    }

    [TestMethod]
    public void Constructor_NullArguments_Throw()
    {
        using Harness h = Open("o=\"1\"");
        Assert.ThrowsExactly<ArgumentNullException>(() => new PptxValueReader(null!, h.Reader));
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        Assert.ThrowsExactly<ArgumentNullException>(() => new PptxValueReader(new PptxReadContext(scope), null!));
    }
}
