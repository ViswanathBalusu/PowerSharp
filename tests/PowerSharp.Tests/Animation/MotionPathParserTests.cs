// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Animation;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

/// <summary>
/// Tests of <see cref="MotionPath"/>, <see cref="MotionPathSegment"/> and the path string parser (T20.07.01, chapter 20 sections 4.12
/// and 6.8, FR-ANI-230, FR-ANI-231, FR-ANI-450).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ANI-230")]
[Requirement("FR-ANI-231")]
[Requirement("FR-ANI-450")]
public sealed class MotionPathParserTests
{
    // Paths as PowerPoint writes them, and as other producers may.
    private static readonly string[] s_corpus =
    [
        "M 0 0 L 0.25 0 E",
        "M 0 0 L -0.25 0 E",
        "M 0 0 L 0 0.25 E",
        "M 0 0 L 0 -0.25 E",
        "M 0 0 L 0.1 0.2 L 0.2 0 Z E",
        "M 0 0 C 0.05 -0.02 0.1 -0.02 0.15 0 C 0.2 0.02 0.25 0.02 0.3 0 E",
        "M -0.0125 0.01667 L 0.40208 -0.01667 E",
        "M 0 0 C 0.00000 -0.05555 0.04167 -0.09259 0.08333 -0.09259 C 0.12500 -0.09259 0.16667 -0.05555 0.16667 0.00000 E",
        "M 0 0 L 1E-05 -2.5e3 E",
        "m 0 0 l 0.25 0 e",
        "M0,0L0.25,0E",
        "  M 0 0\tL 0.25 0\r\n  E  ",
        "M 0.0 0.0 L 0.2500 0.0000 E",
        "M 0 0 L .5 .5 E",
        "M 5. 5. E",
        "M +1 -1 E",
        "E",
        "Z",
        "M 0 0",
    ];

    // ---- Round trip (FR-ANI-231) ----

    [TestMethod]
    public void Corpus_ParsesAndFormatsBackToTheOriginalText()
    {
        foreach (string text in s_corpus)
        {
            var path = MotionPath.Parse(text);

            Assert.AreEqual(text, path.ToString(), text);
            Assert.AreEqual(text, path.RawText, text);
            Assert.IsGreaterThan(0, path.Segments.Count, text);
        }
    }

    [TestMethod]
    public void Corpus_CanonicalFormParsesBackToAnEqualPath()
    {
        foreach (string text in s_corpus)
        {
            var path = MotionPath.Parse(text);
            string canonical = path.ToCanonicalString();
            var again = MotionPath.Parse(canonical);

            Assert.AreEqual(path, again, text);
            Assert.AreEqual(canonical, again.ToString(), text);
            Assert.AreEqual(canonical, again.ToCanonicalString(), text);
            Assert.AreEqual(path.GetHashCode(), again.GetHashCode(), text);
            Assert.AreEqual(path.PointCount, again.PointCount, text);
        }
    }

    [TestMethod]
    [DataRow("M0,0L0.25,0E", "M 0 0 L 0.25 0 E")]
    [DataRow("M 0.0 0.0 L 0.2500 0.0000 E", "M 0 0 L 0.25 0 E")]
    [DataRow("  M 0 0\tL 0.25 0\r\n  E  ", "M 0 0 L 0.25 0 E")]
    [DataRow("m 0 0 l 1 1 e", "m 0 0 l 1 1 e")]
    [DataRow("M 0 0 L 1 1 2 2 E", "M 0 0 L 1 1 L 2 2 E")]
    [DataRow("M 0 0 L 1E-05 -2.5e3 E", "M 0 0 L 0.00001 -2500 E")]
    [DataRow("M 1E21 -1e-8 E", "M 1E21 -1E-8 E")]
    [DataRow("M .5 5. L +1 -0 Z", "M 0.5 5 L 1 0 Z")]
    public void CanonicalForm_UsesSingleSpacesAndShortestDigits(string text, string expected)
    {
        Assert.AreEqual(expected, MotionPath.Parse(text).ToCanonicalString());
    }

    [TestMethod]
    public void BuiltPath_FormatsToTheCanonicalForm()
    {
        var path = MotionPath.Create(
        [
            MotionPathSegment.MoveTo(new SlidePoint(0, 0)),
            MotionPathSegment.LineTo(new SlidePoint(0.25, 0)),
            MotionPathSegment.CurveTo(new SlidePoint(0.3, 0.1), new SlidePoint(0.4, 0.1), new SlidePoint(0.5, 0), relative: true),
            MotionPathSegment.Close(),
            MotionPathSegment.End(),
        ]);

        Assert.IsNull(path.RawText);
        Assert.AreEqual("M 0 0 L 0.25 0 c 0.3 0.1 0.4 0.1 0.5 0 Z E", path.ToString());
        Assert.AreEqual(path.ToString(), path.ToCanonicalString());
        Assert.AreEqual(5, path.Segments.Count);
        Assert.AreEqual(5, path.PointCount);
    }

    [TestMethod]
    public void BuiltPath_AndParsedPath_AreEqualWhenTheirSegmentsAre()
    {
        var built = MotionPath.Create([MotionPathSegment.MoveTo(new SlidePoint(0, 0)), MotionPathSegment.LineTo(new SlidePoint(0.25, 0)), MotionPathSegment.End()]);
        var parsed = MotionPath.Parse("M0 0   L 0.2500 0 E");

        Assert.AreEqual(built, parsed);
        Assert.AreEqual(built.GetHashCode(), parsed.GetHashCode());
        Assert.IsTrue(built.Equals((object)parsed));
        Assert.AreNotEqual("M 0 0 L 0.25 0 E", parsed.ToString(), "The parsed path keeps its own spelling.");
        Assert.AreNotEqual(built, MotionPath.Parse("M 0 0 l 0.25 0 E"));
        Assert.AreNotEqual(built, MotionPath.Parse("M 0 0 L 0.25 0.1 E"));
        Assert.IsFalse(built.Equals((MotionPath?)null));
    }

    [TestMethod]
    public void CanonicalForm_RoundTripsEveryDoubleItWrites()
    {
        var random = new Random(20_261_211);
        var segments = new List<MotionPathSegment> { MotionPathSegment.MoveTo(new SlidePoint(0, 0)) };
        for (int i = 0; i < 300; i++)
        {
            double x = (random.NextDouble() - 0.5) * Math.Pow(10, random.Next(-12, 13));
            double y = random.NextDouble() / 3;
            segments.Add(i % 3 == 0
                ? MotionPathSegment.LineTo(new SlidePoint(x, y))
                : MotionPathSegment.CurveTo(new SlidePoint(x, y), new SlidePoint(y, x), new SlidePoint(-x, -y), relative: i % 2 == 0));
        }

        var built = MotionPath.Create(segments);
        var parsed = MotionPath.Parse(built.ToString());

        Assert.AreEqual(built, parsed);
        Assert.AreEqual(built.ToString(), parsed.ToCanonicalString());
    }

    [TestMethod]
    public void Formatting_DoesNotDependOnTheCulture()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = TestGlobalization.IsInvariant ? CultureInfo.InvariantCulture : new CultureInfo("de-DE");
            var path = MotionPath.Parse("M 0 0 L 0.5 -1.25 E");

            Assert.AreEqual(new SlidePoint(0.5, -1.25), path.Segments[1].Points[0]);
            Assert.AreEqual("M 0 0 L 0.5 -1.25 E", path.ToCanonicalString());
            Assert.AreEqual("L 0.5 -1.25", path.Segments[1].ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    // ---- The model (FR-ANI-230) ----

    [TestMethod]
    public void Parse_GivesSegmentsWithCommandsRelativeFlagsAndPoints()
    {
        var path = MotionPath.Parse("M 1 2 l 3 4 C 5 6 7 8 9 10 z e");

        Assert.AreEqual(5, path.Segments.Count);
        Assert.AreEqual(MotionPathCommand.MoveTo, path.Segments[0].Command);
        Assert.IsFalse(path.Segments[0].IsRelative);
        CollectionAssert.AreEqual(new[] { new SlidePoint(1, 2) }, path.Segments[0].Points.ToArray());
        Assert.AreEqual(MotionPathCommand.LineTo, path.Segments[1].Command);
        Assert.IsTrue(path.Segments[1].IsRelative);
        CollectionAssert.AreEqual(new[] { new SlidePoint(3, 4) }, path.Segments[1].Points.ToArray());
        Assert.AreEqual(MotionPathCommand.CurveTo, path.Segments[2].Command);
        Assert.IsFalse(path.Segments[2].IsRelative);
        CollectionAssert.AreEqual(new[] { new SlidePoint(5, 6), new SlidePoint(7, 8), new SlidePoint(9, 10) }, path.Segments[2].Points.ToArray());
        Assert.AreEqual(MotionPathCommand.Close, path.Segments[3].Command);
        Assert.IsTrue(path.Segments[3].IsRelative);
        Assert.AreEqual(0, path.Segments[3].Points.Count);
        Assert.AreEqual(MotionPathCommand.End, path.Segments[4].Command);
        Assert.IsTrue(path.Segments[4].IsRelative);
        Assert.AreEqual(1 + 1 + 3, path.PointCount);
    }

    [TestMethod]
    public void ExtraCoordinatePairs_RepeatThePreviousCommand()
    {
        var lines = MotionPath.Parse("M 0 0 L 1 1 2 2 3 3 E");
        var curves = MotionPath.Parse("M 0 0 C 1 1 2 2 3 3 4 4 5 5 6 6 E");
        var moves = MotionPath.Parse("m 1 2 3 4");

        Assert.AreEqual(5, lines.Segments.Count);
        Assert.IsTrue(lines.Segments.Skip(1).Take(3).All(static s => s.Command == MotionPathCommand.LineTo));
        CollectionAssert.AreEqual(new[] { new SlidePoint(3, 3) }, lines.Segments[3].Points.ToArray());
        Assert.AreEqual(4, curves.Segments.Count);
        Assert.AreEqual(MotionPathCommand.CurveTo, curves.Segments[2].Command);
        CollectionAssert.AreEqual(new[] { new SlidePoint(4, 4), new SlidePoint(5, 5), new SlidePoint(6, 6) }, curves.Segments[2].Points.ToArray());
        Assert.AreEqual(2, moves.Segments.Count);
        Assert.IsTrue(moves.Segments.All(static s => s.Command == MotionPathCommand.MoveTo && s.IsRelative));
        Assert.AreEqual(MotionPathSegment.MoveTo(new SlidePoint(3, 4), relative: true), moves.Segments[1]);
    }

    [TestMethod]
    [DataRow("M 0 0 L 1,2 E")]
    [DataRow("M 0 0 L 1 , 2 E")]
    [DataRow("M 0 0 L 1 ,2 E")]
    [DataRow("M 0 0 L 1\t2\r\nE")]
    [DataRow("M0 0L1 2E")]
    [DataRow("M 0,0L 1,2 E")]
    public void SeparatorsAreWhitespaceOrOneComma_AndCommandsNeedNone(string text)
    {
        var path = MotionPath.Parse(text);

        Assert.AreEqual(new SlidePoint(1, 2), path.Segments[1].Points[0]);
        Assert.AreEqual(text, path.ToString());
    }

    [TestMethod]
    public void Numbers_AcceptSignsPointsAndExponents()
    {
        var path = MotionPath.Parse("M +1 -2 L .5 5. L 1E2 1e-2 L 1E+2 -1.5E-2");

        Assert.AreEqual(new SlidePoint(1, -2), path.Segments[0].Points[0]);
        Assert.AreEqual(new SlidePoint(0.5, 5), path.Segments[1].Points[0]);
        Assert.AreEqual(new SlidePoint(100, 0.01), path.Segments[2].Points[0]);
        Assert.AreEqual(new SlidePoint(100, -0.015), path.Segments[3].Points[0]);
    }

    [TestMethod]
    public void AnEWithoutDigits_IsTheRelativeEndCommand()
    {
        var path = MotionPath.Parse("M 0 0 L 1 1e");

        Assert.AreEqual(3, path.Segments.Count);
        Assert.AreEqual(MotionPathCommand.End, path.Segments[2].Command);
        Assert.IsTrue(path.Segments[2].IsRelative);
        Assert.AreEqual(MotionPathCommand.End, MotionPath.Parse("M 0 0 L 1 1E").Segments[2].Command);
    }

    [TestMethod]
    public void NegativeZero_IsWrittenAsZero()
    {
        var path = MotionPath.Parse("M -0 -0.0 E");

        Assert.AreEqual("M 0 0 E", path.ToCanonicalString());
        Assert.AreEqual(new SlidePoint(0, 0), path.Segments[0].Points[0]);
    }

    // ---- Segments ----

    [TestMethod]
    public void Segment_FactoriesCreateTheRightShapes()
    {
        Assert.AreEqual(1, MotionPathSegment.MoveTo(new SlidePoint(1, 2)).Points.Count);
        Assert.AreEqual(1, MotionPathSegment.LineTo(new SlidePoint(1, 2)).Points.Count);
        Assert.AreEqual(3, MotionPathSegment.CurveTo(new SlidePoint(1, 2), new SlidePoint(3, 4), new SlidePoint(5, 6)).Points.Count);
        Assert.AreEqual(0, MotionPathSegment.Close().Points.Count);
        Assert.AreEqual(0, MotionPathSegment.End().Points.Count);
        Assert.AreEqual("M 1 2", MotionPathSegment.MoveTo(new SlidePoint(1, 2)).ToString());
        Assert.AreEqual("c 1 2 3 4 5 6", MotionPathSegment.CurveTo(new SlidePoint(1, 2), new SlidePoint(3, 4), new SlidePoint(5, 6), relative: true).ToString());
        Assert.AreEqual("Z", MotionPathSegment.Close().ToString());
        Assert.AreEqual("e", MotionPathSegment.End(relative: true).ToString());
    }

    [TestMethod]
    public void Segment_ComparesByValue()
    {
        var line = MotionPathSegment.LineTo(new SlidePoint(1, 2));

        Assert.AreEqual(line, MotionPathSegment.LineTo(new SlidePoint(1, 2)));
        Assert.AreEqual(line.GetHashCode(), MotionPathSegment.LineTo(new SlidePoint(1, 2)).GetHashCode());
        Assert.AreNotEqual(line, MotionPathSegment.LineTo(new SlidePoint(1, 2), relative: true));
        Assert.AreNotEqual(line, MotionPathSegment.MoveTo(new SlidePoint(1, 2)));
        Assert.AreNotEqual(line, MotionPathSegment.LineTo(new SlidePoint(1, 3)));
        Assert.IsFalse(line.Equals(null));
        Assert.AreEqual(MotionPathSegment.Close(), MotionPathSegment.Close());
        Assert.AreNotEqual(MotionPathSegment.Close(), MotionPathSegment.End());
    }

    [TestMethod]
    public void Segment_RejectsNonFinitePoints()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPathSegment.MoveTo(new SlidePoint(double.NaN, 0)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPathSegment.LineTo(new SlidePoint(0, double.PositiveInfinity)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPathSegment.CurveTo(default, new SlidePoint(double.NegativeInfinity, 0), default));
    }

    [TestMethod]
    public void Segment_PointsCannotBeChanged()
    {
        var segment = MotionPathSegment.LineTo(new SlidePoint(1, 2));

        Assert.ThrowsExactly<NotSupportedException>(() => ((IList<SlidePoint>)segment.Points)[0] = default);
    }

    [TestMethod]
    public void Path_RejectsNoSegmentsAndNullSegments()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => MotionPath.Create(null!));
        Assert.ThrowsExactly<ArgumentException>(() => MotionPath.Create([]));
        Assert.ThrowsExactly<ArgumentNullException>(() => MotionPath.Create([MotionPathSegment.End(), null!]));
    }

    // ---- Malformed paths ----

    [TestMethod]
    [DataRow("", 0)]
    [DataRow("   ", 0)]
    [DataRow("X 0 0", 0)]
    [DataRow("M 0 0 Q 1 1", 6)]
    [DataRow("0 0 L 1 1", 0)]
    [DataRow("L", 0)]
    [DataRow("M 0 0 L", 6)]
    [DataRow("M 0", 2)]
    [DataRow("M 0 0 L 1", 8)]
    [DataRow("M 0 0 L 1 2 3", 12)]
    [DataRow("C 0 0 1 1", 2)]
    [DataRow("C 0 0 1 1 2 2 3 3", 14)]
    [DataRow("M 0 0 Z 1 1", 8)]
    [DataRow("M 0 0 E 1", 8)]
    [DataRow("M ,0 0", 2)]
    [DataRow("M 0,,0", 4)]
    [DataRow("M 0 0,", 6)]
    [DataRow("M 0 0, L 1 1", 7)]
    [DataRow("M 1.2.3 4", 5)]
    [DataRow("M 1-2 3", 3)]
    [DataRow("M 1 2x", 5)]
    [DataRow("M - 1", 2)]
    [DataRow("M . 1", 2)]
    [DataRow("M 1 .", 4)]
    [DataRow("M 1e999 0", 2)]
    [DataRow("M 0 -1e999", 4)]
    [DataRow("M NaN 0", 2)]
    [DataRow("M 0x10 0", 3)]
    [DataRow("M 0 0", 3)]
    [DataRow("M ٣ 0", 2)]
    public void MalformedPath_IsRejectedAtThePosition(string text, int position)
    {
        Assert.IsFalse(MotionPath.TryParse(text, MotionPath.DefaultMaxPoints, out MotionPath? path, out MotionPathParseError error), text);

        Assert.IsNull(path);
        Assert.AreEqual(position, error.Position, text + ": " + error.Message);
        Assert.IsFalse(error.IsLimitExceeded);
        Assert.IsFalse(string.IsNullOrEmpty(error.Message));
        Assert.IsFalse(MotionPath.TryParse(text, out MotionPath? simple));
        Assert.IsNull(simple);
        FormatException exception = Assert.ThrowsExactly<FormatException>(() => MotionPath.Parse(text));
        StringAssert.Contains(exception.Message, "position " + position.ToString(CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void NullText_IsRejected()
    {
        Assert.IsFalse(MotionPath.TryParse(null, out MotionPath? path));
        Assert.IsNull(path);
        Assert.IsFalse(MotionPath.TryParse(null, 10, out _, out MotionPathParseError error));
        Assert.AreEqual(0, error.Position);
        Assert.ThrowsExactly<ArgumentNullException>(() => MotionPath.Parse(null!));
    }

    [TestMethod]
    public void Error_Messages_DoNotEchoTheText()
    {
        MotionPath.TryParse("M 0 0 L 1 1 \u0001", 100, out _, out MotionPathParseError error);

        StringAssert.Contains(error.Message, "U+0001");
    }

    // ---- The point limit (FR-ANI-450) ----

    private static string LongPath(int lineCount)
    {
        var builder = new StringBuilder("M 0 0");
        for (int i = 0; i < lineCount; i++)
        {
            builder.Append(" L 0.5 0.5");
        }

        return builder.ToString();
    }

    [TestMethod]
    public void DefaultLimit_Is10000Points()
    {
        Assert.AreEqual(10_000, MotionPath.DefaultMaxPoints);

        var atLimit = MotionPath.Parse(LongPath(9_999));

        Assert.AreEqual(10_000, atLimit.PointCount);

        Assert.IsFalse(MotionPath.TryParse(LongPath(10_000), out _));
        Assert.IsFalse(MotionPath.TryParse(LongPath(10_000), MotionPath.DefaultMaxPoints, out _, out MotionPathParseError error));
        Assert.IsTrue(error.IsLimitExceeded);
        Assert.AreEqual(LongPath(9_999).Length + " L ".Length, error.Position, "The position is the x of the point that exceeds the limit.");
        FormatException exception = Assert.ThrowsExactly<FormatException>(() => MotionPath.Parse(LongPath(10_000)));
        StringAssert.Contains(exception.Message, "10000");
    }

    [TestMethod]
    public void Limit_CountsPointsOfCurvesAndOfRepeatedCommands()
    {
        string oneRun = "M 0 0 L" + string.Concat(Enumerable.Repeat(" 1 1", 50));
        string curves = "M 0 0 C" + string.Concat(Enumerable.Repeat(" 1 1", 3 * 20));

        Assert.IsTrue(MotionPath.TryParse(oneRun, 51, out MotionPath? path, out _));
        Assert.AreEqual(51, path.PointCount);
        Assert.IsFalse(MotionPath.TryParse(oneRun, 50, out _, out MotionPathParseError runError));
        Assert.IsTrue(runError.IsLimitExceeded);
        Assert.IsTrue(MotionPath.TryParse(curves, 61, out _, out _));
        Assert.IsFalse(MotionPath.TryParse(curves, 60, out _, out MotionPathParseError curveError));
        Assert.IsTrue(curveError.IsLimitExceeded);
        Assert.IsTrue(MotionPath.TryParse("E", 0, out _, out _));
        Assert.IsFalse(MotionPath.TryParse("M 0 0", 0, out _, out MotionPathParseError zero));
        Assert.IsTrue(zero.IsLimitExceeded);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MotionPath.TryParse("E", -1, out _, out _));
    }

    [TestMethod]
    public void LimitIsEnforcedWhileReading_SoHugeRunsAreNotBuffered()
    {
        // A path of a million points in one command stops at the first point beyond the limit instead of reading all of it.
        string huge = "M 0 0 L" + string.Concat(Enumerable.Repeat(" 1 1", 1_000_000));

        Assert.IsFalse(MotionPath.TryParse(huge, 100, out _, out MotionPathParseError error));
        Assert.IsTrue(error.IsLimitExceeded);
        Assert.IsLessThan(huge.Length / 100, error.Position);
    }

    [TestMethod]
    public void Parsing_IsLinear_ForLongCommandRunsAndCommaChains()
    {
        string longRun = "M 0 0" + string.Concat(Enumerable.Repeat(" L 1,1", 9_000)) + " E";
        string zs = string.Concat(Enumerable.Repeat("Z", 100_000));

        Assert.AreEqual(9_002, MotionPath.Parse(longRun).Segments.Count);
        Assert.AreEqual(100_000, MotionPath.TryParse(zs, 1, out MotionPath? closed, out _) ? closed.Segments.Count : 0);
        Assert.IsFalse(MotionPath.TryParse(new string('1', 100_000), out _));
        Assert.IsFalse(MotionPath.TryParse("M " + new string('1', 100_000) + " 0", out _));
    }
}
