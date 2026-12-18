// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Formats.InkML;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.InkML;

/// <summary>
/// Tests of <see cref="TraceDataDecoder"/> (T15.12.03, FR-MED-182): explicit, first-difference and second-difference values, wildcards, unspecified
/// values, booleans, hexadecimal, values written without separators, intermittent channels, per-trace state, the limits and the failure modes. The
/// expected tables are worked out by hand from the grammar and the example of the W3C InkML Recommendation (section 3.2.1), not taken from the decoder.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-182")]
public sealed class TraceDataDecoderTests
{
    private const string Ns = "http://www.w3.org/2003/InkML";
    private const string Part = "/ppt/ink/ink1.xml";

    private static InkChannel Channel(string name, InkChannelType type = InkChannelType.Decimal, bool intermittent = false, double? defaultValue = null)
    {
        return new InkChannel(null, name, type, defaultValue, null, null, InkChannelOrientation.Positive, null, null, intermittent, null);
    }

    private static InkTraceFormat Format(params InkChannel[] channels)
    {
        return new InkTraceFormat { Channels = channels };
    }

    private static InkTraceFormat XY { get; } = Format(Channel("X"), Channel("Y"));

    // Compares the table with the expected rows, each written as numbers separated by spaces, with "?" for an unspecified value.
    private static void AssertRows(InkTraceData data, params string[] expected)
    {
        Assert.AreEqual(expected.Length, data.PointCount, "point count");
        for (int point = 0; point < expected.Length; point++)
        {
            string[] want = expected[point].Split(' ');
            Assert.HasCount(data.ChannelCount, want, "row " + point);
            for (int channel = 0; channel < want.Length; channel++)
            {
                double actual = data[point, channel];
                if (want[channel] == "?")
                {
                    Assert.IsTrue(double.IsNaN(actual), $"point {point} channel {channel} is unspecified");
                }
                else
                {
                    Assert.AreEqual(double.Parse(want[channel], CultureInfo.InvariantCulture), actual, 1e-9, $"point {point} channel {channel}");
                }
            }
        }
    }

    private static InkTraceData Complete(string text, InkTraceFormat format)
    {
        InkTraceData data = TraceDataDecoder.Decode(text, format);
        Assert.AreEqual(InkTraceDataStatus.Complete, data.Status, "fault " + data.Fault + " at " + data.ErrorPosition);
        Assert.AreEqual(InkTraceDataFault.None, data.Fault);
        Assert.AreEqual(-1, data.ErrorPosition);
        return data;
    }

    private static InkTraceData Faulty(string text, InkTraceFormat format, InkTraceDataFault fault, int position)
    {
        InkTraceData data = TraceDataDecoder.Decode(text, format);
        Assert.AreEqual(InkTraceDataStatus.Malformed, data.Status);
        Assert.AreEqual(fault, data.Fault);
        Assert.AreEqual(position, data.ErrorPosition, "error position");
        return data;
    }

    // ---- the example of the Recommendation

    private static InkTraceFormat ButtonFormat { get; } = Format(
        Channel("X"),
        Channel("Y"),
        Channel("B1", InkChannelType.Boolean, intermittent: true, defaultValue: 0),
        Channel("B2", InkChannelType.Boolean, intermittent: true, defaultValue: 0));

    // X, Y: the sums of the differences worked out by hand; B1 and B2: T at points 8 to 10 and 9 to 10, F elsewhere.
    private static readonly string[] s_recommendationRows =
    [
        "1125 18432 0 0",
        "1148 18475 0 0",
        "1178 18510 0 0",
        "1211 18540 0 0",
        "1251 18567 0 0",
        "1297 18596 0 0",
        "1349 18633 0 0",
        "1404 18676 1 0",
        "1461 18723 1 1",
        "1521 18776 1 1",
        "1584 18823 0 0",
    ];

    [TestMethod]
    public void RecommendationExample_DecodesToTheTableOfTheRecommendation()
    {
        InkTraceData data = Complete("1125 18432,'23'43,\"7\"-8,3-5,7 -3,6 2,6 8,3 6 T,2 4*T,3 6,3-6 F F", ButtonFormat);

        AssertRows(data, s_recommendationRows);
    }

    [TestMethod]
    public void RecommendationExample_WithWhiteSpaceBetweenEveryToken_DecodesTheSame()
    {
        const string Spread = "  1125  18432 ,\r\n\t' 23 ' 43 ,\n\" 7 \" - 8 ,\n 3 - 5 , 7 - 3 ,\n 6 2 , 6 8 ,\n 3 6 T ,\n 2 4 * T ,\n 3 6 ,\n 3 - 6 F F ,\n";

        InkTraceData data = Complete(Spread, ButtonFormat);

        AssertRows(data, s_recommendationRows);
    }

    [TestMethod]
    public void RecommendationFragment_UnspecifiedValueOfAnIntermittentChannel()
    {
        // The fragment of the Recommendation, with a format of two regular and two intermittent channels (the last a number, defaulting to 7).
        InkTraceFormat format = Format(Channel("X"), Channel("Y"), Channel("A", intermittent: true, defaultValue: 7), Channel("B", InkChannelType.Boolean, intermittent: true, defaultValue: 0));

        InkTraceData data = Complete("11 12 9, 21 22 ? T, 31 32, 41 42 5, 51 52 ? F", format);

        // Row 2 reports nothing: A keeps its last value 9 (the ? of row 1 did not touch it), B keeps T.
        AssertRows(data, "11 12 9 0", "21 22 ? 1", "31 32 9 1", "41 42 5 1", "51 52 ? 0");
    }

    // ---- encodings

    [TestMethod]
    public void Explicit_Values_AreTakenAsWritten()
    {
        InkTraceData data = Complete("10 20, 11 21,12 22, -5 -6", XY);

        AssertRows(data, "10 20", "11 21", "12 22", "-5 -6");
    }

    [TestMethod]
    public void Marks_PersistPerChannelUntilChanged()
    {
        // 10 20 explicit; ' switches to first differences, which then persist; ! returns to explicit values, which persist.
        InkTraceData data = Complete("10 20, '1 '2, 3 4, !100 !200, 5 6", XY);

        AssertRows(data, "10 20", "11 22", "14 26", "100 200", "5 6");
    }

    [TestMethod]
    public void Marks_AreKeptPerChannel()
    {
        // X goes to first differences at point 2, Y stays explicit.
        InkTraceData data = Complete("10 20, '1 21, 2 22, 3 23", XY);

        AssertRows(data, "10 20", "11 21", "13 22", "16 23");
    }

    [TestMethod]
    public void SecondDifferences_AddToTheVelocityThenTheVelocityToTheValue()
    {
        InkTraceData data = Complete("0 0, '2 '3, \"1 \"1, 1 1, 0 0", XY);

        // X: v 2 -> 3 -> 4 -> 4, x 0 2 5 9 13. Y: v 3 -> 4 -> 5 -> 5, y 0 3 7 12 17.
        AssertRows(data, "0 0", "2 3", "5 7", "9 12", "13 17");
    }

    [TestMethod]
    public void SecondDifferences_MayFollowAnExplicitValueAfterANewFirstDifference()
    {
        // An explicit value forgets the velocity; a first difference sets it again so that a second difference may follow.
        InkTraceData data = Complete("0 0, '5 '5, !100 !100, '1 '1, \"1 \"1", XY);

        AssertRows(data, "0 0", "5 5", "100 100", "101 101", "103 103");
    }

    [TestMethod]
    public void Wildcard_KeepsExplicitValuesAndKeepsIntegratingDifferences()
    {
        InkTraceData data = Complete("5 5, * *, '2 '3, * *, \"1 \"1, * *", XY);

        // Row 1 keeps (5,5). Row 2 first difference (2,3) gives (7,8). Row 3 keeps adding (2,3): (9,11). Row 4 second difference (1,1): v (3,4), (12,15).
        // Row 5 adds the acceleration again: v (4,5), (16,20).
        AssertRows(data, "5 5", "5 5", "7 8", "9 11", "12 15", "16 20");
    }

    [TestMethod]
    public void Wildcard_BeforeAnyValue_IsTheDefaultOfAnIntermittentChannelAndZeroOtherwise()
    {
        InkTraceFormat format = Format(Channel("X"), Channel("Y"), Channel("P", intermittent: true, defaultValue: 7), Channel("Q", intermittent: true));

        InkTraceData data = Complete("* *, 1 2", format);

        AssertRows(data, "0 0 7 0", "1 2 7 0");
    }

    [TestMethod]
    public void UnreportedIntermittentChannels_AreWildcards()
    {
        InkTraceFormat format = Format(Channel("X"), Channel("Y"), Channel("P", intermittent: true, defaultValue: 3), Channel("Q", intermittent: true, defaultValue: 4));

        // Row 0 reports the first intermittent channel only; row 1 reports both; row 2 neither, and in first-difference mode Q keeps adding its velocity.
        InkTraceData data = Complete("1 2 10, 3 4 11 20, 5 6, '1 '1 '1 '1, 1 1", format);

        // Row 3: P is in first-difference mode now (the mark persists), 11 + 1 = 12, Q 20 + 1 = 21. Row 4: P 12 + 1, Q 21 + 1.
        AssertRows(data, "1 2 10 4", "3 4 11 20", "5 6 11 20", "6 7 12 21", "7 8 13 22");
    }

    [TestMethod]
    public void Unspecified_IsNotANumberAndLeavesTheStateAlone()
    {
        InkTraceFormat format = Format(Channel("X"), Channel("Y"), Channel("P", intermittent: true, defaultValue: 7));

        InkTraceData data = Complete("1 2 4, 3 4 ?, 5 6, 7 8 '1, 9 10 ?, 11 12 '1", format);

        // The ? points leave P's state as it was: 4, then the wildcard keeps 4; ' makes 4+1; ? again; then another first difference 5+1.
        AssertRows(data, "1 2 4", "3 4 ?", "5 6 4", "7 8 5", "9 10 ?", "11 12 6");
        Assert.IsTrue(data.IsMissing(1, 2));
        Assert.IsFalse(data.IsMissing(2, 2));
    }

    [TestMethod]
    public void Unspecified_AtThePointBeforeAnyValue_KeepsTheDefaultForTheNextWildcard()
    {
        InkTraceFormat format = Format(Channel("X"), Channel("Y"), Channel("P", intermittent: true, defaultValue: 7));

        InkTraceData data = Complete("1 2 ?, 3 4", format);

        AssertRows(data, "1 2 ?", "3 4 7");
    }

    [TestMethod]
    public void Booleans_ReadAsOneAndZero()
    {
        InkTraceFormat format = Format(Channel("X"), Channel("S", InkChannelType.Boolean));

        InkTraceData data = Complete("1 T, 2 F, 3 *, 4 T", format);

        AssertRows(data, "1 1", "2 0", "3 0", "4 1");
    }

    [TestMethod]
    public void Hexadecimal_ReadsWithSignAndMarks()
    {
        InkTraceData data = Complete("#10 #FF, '#A '-#a, \"#1 \"#0, -#10 !#1f", XY);

        // Row 1: first differences (10, -10): (26, 245). Row 2: second differences (1, 0): v (11, -10), (37, 235).
        Assert.AreEqual(4, data.PointCount);
        Assert.AreEqual(16, data[0, 0]);
        Assert.AreEqual(255, data[0, 1]);
        Assert.AreEqual(26, data[1, 0]);
        Assert.AreEqual(245, data[1, 1]);
        Assert.AreEqual(37, data[2, 0]);
        Assert.AreEqual(235, data[2, 1]);
        // X is in second-difference mode: v = 11 - 16 = -5, x = 37 - 5 = 32. Y is explicit 0x1F = 31.
        Assert.AreEqual(32, data[3, 0]);
        Assert.AreEqual(31, data[3, 1]);
    }

    [TestMethod]
    public void Numbers_DecimalAndExponentForms()
    {
        InkTraceData data = Complete("1.5e2 -.5, 5. 2E-1, 0.25 1e+3, 007 -0.0", XY);

        AssertRows(data, "150 -0.5", "5 0.2", "0.25 1000", "7 0");
    }

    [TestMethod]
    public void Numbers_AreReadAsLongAsPossible_WithoutSeparators()
    {
        // 0.923.45 is 0.923 and .45; 3-5 is 3 and -5; a mark, a sign and a digit run together.
        InkTraceData data = Complete("0.923.45,3-5,'1'-2,1.5.5", XY);

        AssertRows(data, "0.923 0.45", "3 -5", "4 -7", "5.5 -6.5");
    }

    [TestMethod]
    public void Numbers_ManyDigits_AreExactForIntegersAndRoundedAsADoubleOtherwise()
    {
        InkTraceData data = Complete("123456789012345 1234567890123456789, 9007199254740993 0.1234567890123456789", XY);

        Assert.AreEqual(123456789012345d, data[0, 0]);
        Assert.AreEqual(1234567890123456789d, data[0, 1]);
        Assert.AreEqual(9007199254740993d, data[1, 0]);
        Assert.AreEqual(0.1234567890123456789d, data[1, 1]);
    }

    [TestMethod]
    public void TrailingComma_AndWhiteSpaceOnlyData_Decode()
    {
        AssertRows(Complete("1 2,", XY), "1 2");
        AssertRows(Complete("1 2 , \n ", XY), "1 2");
        AssertRows(Complete(string.Empty, XY));
        AssertRows(Complete(" \t\r\n", XY));
    }

    [TestMethod]
    public void IntermittentChannelsWrittenFirst_StandAfterTheRegularChannels()
    {
        InkTraceFormat format = Format(Channel("B", InkChannelType.Boolean, intermittent: true, defaultValue: 0), Channel("X"), Channel("Y"));

        InkTraceData data = Complete("1 2 T, 3 4", format);

        AssertRows(data, "1 2 1", "3 4 1");
        Assert.AreEqual("X", data.Channels[0].Name);
        Assert.AreEqual("Y", data.Channels[1].Name);
        Assert.AreEqual("B", data.Channels[2].Name);
        Assert.AreEqual(2, data.IndexOf("B"));
        Assert.AreEqual(-1, data.IndexOf("Z"));
        Assert.AreEqual(2, data.Layout.RegularCount);
    }

    [TestMethod]
    public void AccessorsAndCopy_ReturnTheTable()
    {
        InkTraceFormat format = Format(Channel("X"), Channel("Y"), Channel("F"));
        InkTraceData data = Complete("1 2 3, 4 5 6, 7 8 9", format);

        Assert.AreEqual(9, data.Values.Length);
        Assert.AreEqual("4 5 6", string.Join(' ', data.GetPoint(1).ToArray()));
        double[] y = new double[3];
        data.CopyChannel(1, y);
        Assert.AreEqual("2 5 8", string.Join(' ', y));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => data.GetPoint(3));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = data[0, 3]);
        Assert.ThrowsExactly<ArgumentException>(() => data.CopyChannel(0, new double[2]));
    }

    // ---- failures

    [TestMethod]
    public void TooFewValues_AreMalformed_AndEarlierPointsAreKept()
    {
        InkTraceData data = Faulty("1 2, 3", XY, InkTraceDataFault.TooFewValues, 6);

        AssertRows(data, "1 2");
    }

    [TestMethod]
    public void TooManyValues_AreMalformed()
    {
        InkTraceData data = Faulty("1 2, 3 4 5", XY, InkTraceDataFault.TooManyValues, 9);

        AssertRows(data, "1 2");
    }

    [TestMethod]
    public void EmptyPoints_AreMalformed()
    {
        AssertRows(Faulty(",1 2", XY, InkTraceDataFault.EmptyPoint, 0));
        AssertRows(Faulty("1 2,,3 4", XY, InkTraceDataFault.EmptyPoint, 4), "1 2");
        AssertRows(Faulty("1 2,,", XY, InkTraceDataFault.EmptyPoint, 4), "1 2");
    }

    [TestMethod]
    public void TraceMustBeginWithExplicitValues()
    {
        AssertRows(Faulty("'1 2", XY, InkTraceDataFault.DifferenceWithoutValue, 0));
        AssertRows(Faulty("1 '2", XY, InkTraceDataFault.DifferenceWithoutValue, 2));
    }

    [TestMethod]
    public void SecondDifference_NeedsAFirstDifferenceBeforeIt()
    {
        AssertRows(Faulty("1 2, \"1 3", XY, InkTraceDataFault.SecondDifferenceWithoutVelocity, 5), "1 2");
        AssertRows(Faulty("1 2, '1 '1, !5 !5, \"1 \"1", XY, InkTraceDataFault.SecondDifferenceWithoutVelocity, 19), "1 2", "2 3", "5 5");
    }

    [TestMethod]
    public void UnknownCharacters_AndBrokenNumbers_AreMalformed()
    {
        AssertRows(Faulty("1 x", XY, InkTraceDataFault.InvalidValue, 2));
        AssertRows(Faulty("1 +2", XY, InkTraceDataFault.InvalidValue, 2));
        AssertRows(Faulty("1e 2", XY, InkTraceDataFault.InvalidValue, 0));
        AssertRows(Faulty("1 .", XY, InkTraceDataFault.InvalidValue, 2));
        AssertRows(Faulty("1 #", XY, InkTraceDataFault.InvalidValue, 2));
        AssertRows(Faulty("1 !", XY, InkTraceDataFault.InvalidValue, 2));
        AssertRows(Faulty("1 '*", XY, InkTraceDataFault.InvalidValue, 2));
        AssertRows(Faulty("1 1e999", XY, InkTraceDataFault.InvalidValue, 2));
        AssertRows(Faulty("1 --2", XY, InkTraceDataFault.InvalidValue, 2));
    }

    [TestMethod]
    public void UnspecifiedValue_OfARegularChannel_IsMalformed()
    {
        AssertRows(Faulty("1 ?", XY, InkTraceDataFault.UnspecifiedRegularChannel, 2));
    }

    [TestMethod]
    public void Booleans_AndNumbers_MustMatchTheChannelType()
    {
        InkTraceFormat format = Format(Channel("X"), Channel("S", InkChannelType.Boolean));

        AssertRows(Faulty("T 1", format, InkTraceDataFault.BooleanInNumericChannel, 0));
        AssertRows(Faulty("1 1", format, InkTraceDataFault.NumberInBooleanChannel, 2));
    }

    [TestMethod]
    public void Sums_ThatOverflow_AreMalformed()
    {
        InkTraceData data = Faulty("1e308 0, '1e308 '0", XY, InkTraceDataFault.ValueOutOfRange, 9);

        Assert.AreEqual(1, data.PointCount);
    }

    [TestMethod]
    public void FormatWithoutChannels_TakesNoValues()
    {
        AssertRows(Complete(" ", Format()));
        Faulty("1", Format(), InkTraceDataFault.TooManyValues, 0);
    }

    [TestMethod]
    public void NoSurrogateOrControlCharacterReadsPastTheBuffer()
    {
        // Every prefix of a valid trace, and every single character, decode without throwing; a truncated trace keeps what was complete.
        const string Text = "1125 18432,'23'43,\"7\"-8,3-5,7 -3,#1F -.5e+1 T,2 4*T,3 6,3-6 F F,";
        for (int length = 0; length <= Text.Length; length++)
        {
            InkTraceData data = TraceDataDecoder.Decode(Text.AsSpan(0, length), ButtonFormat);
            Assert.IsLessThanOrEqualTo(11, data.PointCount);
        }

        foreach (char c in "\u0000\u0001\ud800\u00a0\uffff!'\"-+*?#.eETF,;")
        {
            _ = TraceDataDecoder.Decode(new string(c, 3), XY);
            _ = TraceDataDecoder.Decode("1 " + c, XY);
        }
    }

    // ---- per-trace state and documents

    private static (InkDocument Document, OperationScope Scope, CollectingDiagnosticsSink Sink) Read(string body)
    {
        string xml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<ink xmlns=\"" + Ns + "\">" + body + "</ink>";
        var sink = new CollectingDiagnosticsSink();
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        InkDocument? document = InkMLReader.Read(stream, scope, Part);
        Assert.IsNotNull(document);
        Assert.AreEqual(0, sink.Count);
        return (document, scope, sink);
    }

    private const string OfficeContext =
        "<definitions><context xml:id=\"ctx0\"><inkSource xml:id=\"src0\"><traceFormat>"
        + "<channel name=\"X\" type=\"integer\"/><channel name=\"Y\" type=\"integer\"/><channel name=\"F\" type=\"integer\"/>"
        + "</traceFormat></inkSource></context></definitions>";

    [TestMethod]
    public void DecodeAll_UsesTheTraceFormatOfEachTracesContext_InDocumentOrder()
    {
        (InkDocument document, OperationScope scope, CollectingDiagnosticsSink sink) = Read(
            OfficeContext
            + "<traceGroup>"
            + "<trace xml:id=\"t1\" contextRef=\"#ctx0\">10 20 300, '1 '1 '10, 1 1 1</trace>"
            + "<trace xml:id=\"t2\">5 6, 7 8</trace>"
            + "</traceGroup>");
        using (scope)
        {
            IReadOnlyList<InkTraceData>? all = TraceDataDecoder.DecodeAll(document, scope, Part);

            Assert.IsNotNull(all);
            Assert.HasCount(2, all);
            Assert.AreEqual("t1", all[0].Trace!.Id);
            Assert.AreEqual("t2", all[1].Trace!.Id);
            AssertRows(all[0], "10 20 300", "11 21 310", "12 22 311");
            Assert.AreEqual("X Y F", string.Join(' ', all[0].Channels.Select(c => c.Name)));
            AssertRows(all[1], "5 6", "7 8");
            Assert.AreEqual("X Y", string.Join(' ', all[1].Channels.Select(c => c.Name)));
            Assert.AreEqual(0, sink.Count);
        }
    }

    [TestMethod]
    public void DecodeAll_StartsEveryTraceAfresh_AndSkipsTracesInDefinitions()
    {
        (InkDocument document, OperationScope scope, _) = Read(
            "<definitions><trace xml:id=\"d\">1 1</trace></definitions>"
            + "<trace xml:id=\"a\">0 0, '1 '1</trace>"
            + "<trace xml:id=\"b\" continuation=\"end\" priorRef=\"#a\">5 5, 1 1</trace>");
        using (scope)
        {
            IReadOnlyList<InkTraceData>? all = TraceDataDecoder.DecodeAll(document, scope);

            Assert.IsNotNull(all);
            Assert.HasCount(2, all);
            AssertRows(all[0], "0 0", "1 1");
            // The second trace does not inherit the first-difference mode of the first.
            AssertRows(all[1], "5 5", "1 1");
        }
    }

    [TestMethod]
    public void DecodeAll_ReportsTheFirstMalformedTraceOnce_AndKeepsDecoding()
    {
        (InkDocument document, OperationScope scope, CollectingDiagnosticsSink sink) = Read(
            "<trace xml:id=\"a\">1 2, 3 4</trace>"
            + "<trace xml:id=\"b\">1 2, 3</trace>"
            + "<trace>1 2, x</trace>"
            + "<trace xml:id=\"d\">9 9</trace>");
        using (scope)
        {
            IReadOnlyList<InkTraceData>? all = TraceDataDecoder.DecodeAll(document, scope, Part);

            Assert.IsNotNull(all);
            Assert.HasCount(4, all);
            Assert.AreEqual(InkTraceDataStatus.Complete, all[0].Status);
            Assert.AreEqual(InkTraceDataStatus.Malformed, all[1].Status);
            Assert.AreEqual(InkTraceDataStatus.Malformed, all[2].Status);
            Assert.AreEqual(InkTraceDataStatus.Complete, all[3].Status);
            AssertRows(all[1], "1 2");
            AssertRows(all[2], "1 2");
            AssertRows(all[3], "9 9");
            Diagnostic diagnostic = sink.Diagnostics.Single();
            Assert.AreEqual("PS1509", diagnostic.Code.Value);
            Assert.AreEqual(Part, diagnostic.Location!.PartName);
            Assert.AreEqual("/ink//trace[@xml:id='b']", diagnostic.Location.XmlPath);
        }
    }

    [TestMethod]
    public void DecodeAll_OverThePointLimitOfAPart_ReportsPs1509AndReturnsNull()
    {
        (InkDocument document, OperationScope scope, CollectingDiagnosticsSink sink) = Read(
            "<trace>1 2, 3 4, 5 6</trace><trace>1 2, 3 4</trace><trace>1 2</trace>");
        using (scope)
        {
            IReadOnlyList<InkTraceData>? all = TraceDataDecoder.DecodeAll(document, scope, Part, new InkTraceDataLimits { MaxPoints = 6 });
            Assert.IsNotNull(all);
            Assert.AreEqual(0, sink.Count);

            IReadOnlyList<InkTraceData>? over = TraceDataDecoder.DecodeAll(document, scope, Part, new InkTraceDataLimits { MaxPoints = 5 });

            Assert.IsNull(over);
            Diagnostic diagnostic = sink.Diagnostics.Single();
            Assert.AreEqual("PS1509", diagnostic.Code.Value);
            Assert.AreEqual("/ink//trace[3]", diagnostic.Location!.XmlPath);
        }
    }

    [TestMethod]
    public void DecodeAll_Cancelled_Throws()
    {
        (InkDocument document, _, _) = Read("<trace>1 2</trace>");
        using var source = new CancellationTokenSource();
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink), cancellation: source.Token);
        source.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() =>
        {
            _ = TraceDataDecoder.DecodeAll(document, scope);
        });
    }

    // ---- limits

    [TestMethod]
    public void MaxPointsPerTrace_StopsTheTrace_AndKeepsThePointsBeforeIt()
    {
        InkTraceData data = TraceDataDecoder.Decode("1 2, 3 4, 5 6, 7 8, 9 10", XY, new InkTraceDataLimits { MaxPointsPerTrace = 3 });

        Assert.AreEqual(InkTraceDataStatus.OverLimit, data.Status);
        Assert.AreEqual(InkTraceDataFault.PointLimit, data.Fault);
        AssertRows(data, "1 2", "3 4", "5 6");
    }

    [TestMethod]
    public void MaxPointsPerTrace_AtExactlyTheLimit_IsComplete()
    {
        InkTraceData data = TraceDataDecoder.Decode("1 2, 3 4, 5 6,", XY, new InkTraceDataLimits { MaxPointsPerTrace = 3 });

        Assert.AreEqual(InkTraceDataStatus.Complete, data.Status);
        Assert.AreEqual(3, data.PointCount);
    }

    [TestMethod]
    public void MaxValues_BoundsWhatChannelsThePointsLeaveOutCost()
    {
        // 300 intermittent channels cost 302 values a point however short the point is written.
        var channels = new List<InkChannel> { Channel("X"), Channel("Y") };
        for (int i = 0; i < 300; i++)
        {
            channels.Add(Channel("C" + i.ToString(CultureInfo.InvariantCulture), intermittent: true));
        }

        InkTraceFormat format = Format([.. channels]);
        string text = string.Join(',', Enumerable.Repeat("1 2", 1000));

        InkTraceData data = TraceDataDecoder.Decode(text, format, new InkTraceDataLimits { MaxValues = 302 * 10 });

        Assert.AreEqual(InkTraceDataStatus.OverLimit, data.Status);
        Assert.AreEqual(InkTraceDataFault.ValueLimit, data.Fault);
        Assert.AreEqual(10, data.PointCount);
        Assert.AreEqual(3020, data.Values.Length);
    }

    [TestMethod]
    public void DefaultLimits_AreThoseOfChapter15()
    {
        Assert.AreEqual(1_000_000, InkTraceDataLimits.Default.MaxPointsPerTrace);
        Assert.AreEqual(10_000_000, InkTraceDataLimits.Default.MaxPoints);
    }

    [TestMethod]
    public void ManyCommas_AreNotAnAllocationOfTheirCount()
    {
        // A megabyte of commas has no point to decode; the fault is found at the first, and what is allocated does not depend on the count of commas.
        string text = new(',', 1 << 20);
        long before = GC.GetAllocatedBytesForCurrentThread();

        InkTraceData data = TraceDataDecoder.Decode(text, XY);

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.AreEqual(InkTraceDataFault.EmptyPoint, data.Fault);
        Assert.AreEqual(0, data.PointCount);
        Assert.IsLessThan(200_000, allocated);
    }

    // ---- size and linearity

    [TestMethod]
    public void LargeTrace_FirstDifferences_SumToTheClosedForm()
    {
        const int Points = 200_000;
        var builder = new StringBuilder(Points * 8);
        _ = builder.Append("0 0");
        for (int i = 1; i < Points; i++)
        {
            // dx = i % 7, dy = -(i % 5)
            _ = builder.Append(CultureInfo.InvariantCulture, $",'{i % 7} '{-(i % 5)}");
        }

        InkTraceData data = Complete(builder.ToString(), XY);

        long x = 0;
        long y = 0;
        for (int i = 1; i < Points; i++)
        {
            x += i % 7;
            y -= i % 5;
        }

        Assert.AreEqual(Points, data.PointCount);
        Assert.AreEqual((double)x, data[Points - 1, 0]);
        Assert.AreEqual((double)y, data[Points - 1, 1]);
        Assert.AreEqual(Points * 2, data.Values.Length);
    }

    [TestMethod]
    public void LargeTrace_ExplicitValues_AreExactAndCompleteInTimeForTheBudgetOfTheSpec()
    {
        // NFR-MED-003 gives 50 ms for 100,000 points of a whole part; this only guards against a quadratic decoder, with a generous bound.
        const int Points = 100_000;
        var builder = new StringBuilder(Points * 16);
        for (int i = 0; i < Points; i++)
        {
            if (i > 0)
            {
                _ = builder.Append(", ");
            }

            _ = builder.Append(CultureInfo.InvariantCulture, $"{i} {Points - i} {i % 1024}");
        }

        InkTraceFormat format = Format(Channel("X"), Channel("Y"), Channel("F"));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        InkTraceData data = Complete(builder.ToString(), format);
        watch.Stop();

        Assert.AreEqual(Points, data.PointCount);
        Assert.AreEqual((double)(Points - 1), data[Points - 1, 0]);
        Assert.AreEqual(1d, data[Points - 1, 1]);
        Assert.AreEqual((double)((Points - 1) % 1024), data[Points - 1, 2]);
        Assert.IsLessThan(5000, watch.ElapsedMilliseconds);
    }
}
