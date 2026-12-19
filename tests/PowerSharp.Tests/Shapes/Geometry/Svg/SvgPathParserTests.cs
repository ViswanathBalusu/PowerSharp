// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Geometry.Svg;

/// <summary>
/// <see cref="SvgPathParser"/> (T09.22.01, FR-SHP-165, FR-SHP-306): every command of the SVG 1.1 path grammar in absolute and relative form,
/// implicit repetition, the compact number and arc-flag syntax, the resolution of the smooth commands and of a command after <c>Z</c>, the
/// errors with offsets, expected tokens and found tokens, an error part-way through, and the limits of 1 MiB and 100,000 commands. Every
/// expected coordinate is worked out by hand from the grammar of SVG 1.1 section 8.3, not computed by the parser.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-165")]
[Requirement("FR-SHP-306")]
public sealed class SvgPathParserTests
{
    private const double Tolerance = 1e-12;

    private static IReadOnlyList<SvgPathCommand> Read(string data)
    {
        Assert.IsTrue(SvgPathParser.TryParse(data, out SvgPath? path, out SvgPathError error), $"'{data}' should parse; error at {error.Offset}: expected {error.Expected}, found {error.Found}");
        return path.Commands;
    }

    private static SvgPathError Reject(string data)
    {
        Assert.IsFalse(SvgPathParser.TryParse(data, out SvgPath? path, out SvgPathError error), $"'{data}' should not parse");
        Assert.IsNull(path);
        return error;
    }

    private static void AssertMove(SvgPathCommand command, double x, double y)
    {
        Assert.AreEqual(SvgPathCommandKind.MoveTo, command.Kind);
        Assert.AreEqual(x, command.X, Tolerance, "x");
        Assert.AreEqual(y, command.Y, Tolerance, "y");
    }

    private static void AssertLine(SvgPathCommand command, double x, double y)
    {
        Assert.AreEqual(SvgPathCommandKind.LineTo, command.Kind);
        Assert.AreEqual(x, command.X, Tolerance, "x");
        Assert.AreEqual(y, command.Y, Tolerance, "y");
    }

    private static void AssertQuad(SvgPathCommand command, double cx, double cy, double x, double y)
    {
        Assert.AreEqual(SvgPathCommandKind.QuadTo, command.Kind);
        Assert.AreEqual(cx, command.X1, Tolerance, "control x");
        Assert.AreEqual(cy, command.Y1, Tolerance, "control y");
        Assert.AreEqual(x, command.X, Tolerance, "x");
        Assert.AreEqual(y, command.Y, Tolerance, "y");
    }

    private static void AssertCubic(SvgPathCommand command, double x1, double y1, double x2, double y2, double x, double y)
    {
        Assert.AreEqual(SvgPathCommandKind.CubicTo, command.Kind);
        Assert.AreEqual(x1, command.X1, Tolerance, "control 1 x");
        Assert.AreEqual(y1, command.Y1, Tolerance, "control 1 y");
        Assert.AreEqual(x2, command.X2, Tolerance, "control 2 x");
        Assert.AreEqual(y2, command.Y2, Tolerance, "control 2 y");
        Assert.AreEqual(x, command.X, Tolerance, "x");
        Assert.AreEqual(y, command.Y, Tolerance, "y");
    }

    private static void AssertArc(SvgPathCommand command, double rx, double ry, double rotation, bool large, bool sweep, double x, double y)
    {
        Assert.AreEqual(SvgPathCommandKind.ArcTo, command.Kind);
        Assert.AreEqual(rx, command.RadiusX, Tolerance, "rx");
        Assert.AreEqual(ry, command.RadiusY, Tolerance, "ry");
        Assert.AreEqual(rotation, command.RotationDegrees, Tolerance, "rotation");
        Assert.AreEqual(large, command.LargeArc, "large-arc flag");
        Assert.AreEqual(sweep, command.Sweep, "sweep flag");
        Assert.AreEqual(x, command.X, Tolerance, "x");
        Assert.AreEqual(y, command.Y, Tolerance, "y");
    }

    private static void AssertClose(SvgPathCommand command, double startX, double startY)
    {
        Assert.AreEqual(SvgPathCommandKind.Close, command.Kind);
        Assert.AreEqual(startX, command.X, Tolerance, "subpath start x");
        Assert.AreEqual(startY, command.Y, Tolerance, "subpath start y");
    }

    // ---- The grammar examples ----

    [TestMethod]
    public void Triangle_FromTheSpecificationExample_ReadsMoveLinesAndClose()
    {
        // SVG 1.1 section 8.3.2: the data of the first example path, a triangle closed with z.
        IReadOnlyList<SvgPathCommand> commands = Read("M 100 100 L 300 100 L 200 300 z");

        Assert.HasCount(4, commands);
        AssertMove(commands[0], 100, 100);
        AssertLine(commands[1], 300, 100);
        AssertLine(commands[2], 200, 300);
        AssertClose(commands[3], 100, 100);
    }

    [TestMethod]
    public void CompactForm_WithoutSpaces_ReadsTheSameAsTheSpacedForm()
    {
        IReadOnlyList<SvgPathCommand> compact = Read("M100,100L300,100L200,300z");
        IReadOnlyList<SvgPathCommand> spaced = Read("M 100 100 L 300 100 L 200 300 z");

        Assert.HasCount(spaced.Count, compact);
        for (int i = 0; i < spaced.Count; i++)
        {
            Assert.AreEqual(spaced[i].Kind, compact[i].Kind);
            Assert.AreEqual(spaced[i].X, compact[i].X);
            Assert.AreEqual(spaced[i].Y, compact[i].Y);
        }
    }

    [TestMethod]
    public void EmptyAndWhiteSpaceOnlyData_GiveAnEmptyPath()
    {
        Assert.IsEmpty(Read(string.Empty));
        Assert.IsEmpty(Read(" \t\r\n\f "));
    }

    [TestMethod]
    public void WhiteSpace_IsSpaceTabLineFeedCarriageReturnAndFormFeed_BeforeBetweenAndAfter()
    {
        IReadOnlyList<SvgPathCommand> commands = Read("\f\r\n M\t1\n2\r\n\fL 3\f4 \n");

        Assert.HasCount(2, commands);
        AssertMove(commands[0], 1, 2);
        AssertLine(commands[1], 3, 4);
    }

    // ---- Every command, absolute and relative ----

    [TestMethod]
    public void MoveTo_AbsoluteAndRelative_ArePlacedFromTheCurrentPoint()
    {
        // The first m is absolute (the current point starts at the origin); the later one is relative to the end of the line.
        IReadOnlyList<SvgPathCommand> commands = Read("m 10 20 l 5 5 m 1 1");

        Assert.HasCount(3, commands);
        AssertMove(commands[0], 10, 20);
        AssertLine(commands[1], 15, 25);
        AssertMove(commands[2], 16, 26);
    }

    [TestMethod]
    public void LineHorizontalVertical_AbsoluteAndRelative_BecomeLines()
    {
        // M 10 20, l +5 +5 -> (15,25), h 3 -> (18,25), v 4 -> (18,29), H 100 -> (100,29), V 7 -> (100,7), L 1 2 -> (1,2).
        IReadOnlyList<SvgPathCommand> commands = Read("M 10 20 l 5 5 h 3 v 4 H 100 V 7 L 1 2");

        Assert.HasCount(7, commands);
        AssertLine(commands[1], 15, 25);
        AssertLine(commands[2], 18, 25);
        AssertLine(commands[3], 18, 29);
        AssertLine(commands[4], 100, 29);
        AssertLine(commands[5], 100, 7);
        AssertLine(commands[6], 1, 2);
    }

    [TestMethod]
    public void Cubic_AbsoluteAndRelative_AreReadWithAllThreePoints()
    {
        // From (10,10): c 1 2 3 4 5 6 -> controls (11,12) (13,14), end (15,16); then absolute C.
        IReadOnlyList<SvgPathCommand> commands = Read("M 10 10 c 1 2 3 4 5 6 C 20 21 22 23 24 25");

        Assert.HasCount(3, commands);
        AssertCubic(commands[1], 11, 12, 13, 14, 15, 16);
        AssertCubic(commands[2], 20, 21, 22, 23, 24, 25);
        Assert.AreEqual(10, commands[1].StartX);
        Assert.AreEqual(10, commands[1].StartY);
        Assert.AreEqual(15, commands[2].StartX);
        Assert.AreEqual(16, commands[2].StartY);
    }

    [TestMethod]
    public void Quadratic_AbsoluteAndRelative_AreReadWithTheControlAndEndPoints()
    {
        IReadOnlyList<SvgPathCommand> commands = Read("M 0 0 q 1 2 3 4 Q 10 11 12 13");

        Assert.HasCount(3, commands);
        AssertQuad(commands[1], 1, 2, 3, 4);
        AssertQuad(commands[2], 10, 11, 12, 13);
    }

    [TestMethod]
    public void SmoothCubic_AfterACubic_ReflectsTheSecondControlPoint()
    {
        // The second control point (3,4) of the cubic ending at (5,6) reflects to 2*(5,6)-(3,4) = (7,8).
        IReadOnlyList<SvgPathCommand> commands = Read("M 0 0 C 1 2 3 4 5 6 S 8 9 10 11");

        AssertCubic(commands[2], 7, 8, 8, 9, 10, 11);
    }

    [TestMethod]
    public void SmoothCubic_Relative_ReflectsAndOffsetsFromTheCurrentPoint()
    {
        // s 1 1 2 2 from (5,6): the first control point (7,8) as above; the second (5+1,6+1) and the end (5+2,6+2).
        IReadOnlyList<SvgPathCommand> commands = Read("M 0 0 C 1 2 3 4 5 6 s 1 1 2 2");

        AssertCubic(commands[2], 7, 8, 6, 7, 7, 8);
    }

    [TestMethod]
    public void SmoothCubic_AfterAnythingButACubic_StartsAtTheCurrentPoint()
    {
        AssertCubic(Read("M 0 0 L 5 6 S 8 9 10 11")[2], 5, 6, 8, 9, 10, 11);
        AssertCubic(Read("M 5 6 S 8 9 10 11")[1], 5, 6, 8, 9, 10, 11);
        AssertCubic(Read("M 0 0 Q 1 2 5 6 S 8 9 10 11")[2], 5, 6, 8, 9, 10, 11);
    }

    [TestMethod]
    public void SmoothQuadratic_AfterAQuadratic_ReflectsTheControlPoint()
    {
        // Q control (1,2) ending at (3,4): T reflects to (5,6) and ends at (5,0); the next T reflects (5,6) about (5,0) to (5,-6).
        IReadOnlyList<SvgPathCommand> commands = Read("M 0 0 Q 1 2 3 4 T 5 0 T 7 8");

        Assert.HasCount(4, commands);
        AssertQuad(commands[2], 5, 6, 5, 0);
        AssertQuad(commands[3], 5, -6, 7, 8);
    }

    [TestMethod]
    public void SmoothQuadratic_AfterAnythingButAQuadratic_StartsAtTheCurrentPoint()
    {
        AssertQuad(Read("M 0 0 L 3 4 T 5 6")[2], 3, 4, 5, 6);
        AssertQuad(Read("M 0 0 C 1 2 3 4 5 6 T 7 8")[2], 5, 6, 7, 8);
    }

    [TestMethod]
    public void Arc_AbsoluteAndRelative_KeepTheRadiiRotationAndFlagsAsWritten()
    {
        // The end point of the relative arc is added to the current point (5,5); the radii are not changed, not even a sign.
        IReadOnlyList<SvgPathCommand> commands = Read("M 5 5 a 25 26 -30 0 1 50 -25 A -2 3 45 1 0 7 8");

        Assert.HasCount(3, commands);
        AssertArc(commands[1], 25, 26, -30, false, true, 55, -20);
        AssertArc(commands[2], -2, 3, 45, true, false, 7, 8);
        Assert.AreEqual(55, commands[2].StartX);
        Assert.AreEqual(-20, commands[2].StartY);
    }

    [TestMethod]
    public void ClosePath_ReturnsTheCurrentPointToTheStartOfTheSubpath()
    {
        // After z the current point is (10,20), so the relative l 1 1 ends at (11,21).
        IReadOnlyList<SvgPathCommand> commands = Read("M 10 20 L 50 60 z l 1 1");

        Assert.HasCount(5, commands);
        AssertClose(commands[2], 10, 20);
        AssertMove(commands[3], 10, 20);
        AssertLine(commands[4], 11, 21);
    }

    [TestMethod]
    public void DrawingCommandAfterClose_GetsAnExplicitMoveAtTheSubpathStart()
    {
        IReadOnlyList<SvgPathCommand> commands = Read("M 1 1 L 5 1 Z L 9 9");

        Assert.HasCount(5, commands);
        Assert.AreEqual(SvgPathCommandKind.Close, commands[2].Kind);
        AssertMove(commands[3], 1, 1);
        AssertLine(commands[4], 9, 9);
        Assert.AreEqual(commands[4].Offset, commands[3].Offset, "The implied move has the offset of the command that needed it.");
    }

    [TestMethod]
    public void ClosePathThenMoveTo_NeedsNoImpliedMove()
    {
        IReadOnlyList<SvgPathCommand> commands = Read("M 1 1 L 5 1 z M 20 20 L 30 30");

        Assert.HasCount(5, commands);
        AssertMove(commands[3], 20, 20);
    }

    [TestMethod]
    public void RepeatedClose_IsWrittenOnceButCounted()
    {
        Assert.IsTrue(SvgPathParser.TryParse("M 0 0 L 1 1 z Z z", out SvgPath? path, out _));

        Assert.HasCount(3, path.Commands);
        Assert.AreEqual(5, path.SourceCommandCount);
    }

    [TestMethod]
    public void MoveToThenClose_IsAZeroLengthClosedSubpath()
    {
        IReadOnlyList<SvgPathCommand> commands = Read("M 4 5 z");

        Assert.HasCount(2, commands);
        AssertMove(commands[0], 4, 5);
        AssertClose(commands[1], 4, 5);
    }

    // ---- Implicit repetition ----

    [TestMethod]
    public void MoveToWithFurtherPairs_RepeatsAsLineTo_AbsoluteAndRelative()
    {
        IReadOnlyList<SvgPathCommand> absolute = Read("M 0 0 10 10 20 5");
        IReadOnlyList<SvgPathCommand> relative = Read("m 1 1 2 2 3 3");

        Assert.HasCount(3, absolute);
        AssertMove(absolute[0], 0, 0);
        AssertLine(absolute[1], 10, 10);
        AssertLine(absolute[2], 20, 5);
        Assert.HasCount(3, relative);
        AssertMove(relative[0], 1, 1);
        AssertLine(relative[1], 3, 3);
        AssertLine(relative[2], 6, 6);
    }

    [TestMethod]
    public void Repetition_OfEveryDrawingCommand_ReadsEachSetAsOneCommand()
    {
        // l: (1,1) then (3,3); h: 1 then 2 more; v likewise; c: two sets; s, q and t: two sets each; a: two sets.
        Assert.HasCount(3, Read("M 0 0 l 1 1 2 2"));
        AssertLine(Read("M 0 0 l 1 1 2 2")[2], 3, 3);

        IReadOnlyList<SvgPathCommand> horizontal = Read("M 0 0 h 1 2 3");
        Assert.HasCount(4, horizontal);
        AssertLine(horizontal[3], 6, 0);

        IReadOnlyList<SvgPathCommand> vertical = Read("M 0 0 V 1 2 3");
        Assert.HasCount(4, vertical);
        AssertLine(vertical[3], 0, 3);

        IReadOnlyList<SvgPathCommand> cubics = Read("M 0 0 C 1 1 2 2 3 3 4 4 5 5 6 6");
        Assert.HasCount(3, cubics);
        AssertCubic(cubics[2], 4, 4, 5, 5, 6, 6);

        IReadOnlyList<SvgPathCommand> smooth = Read("M 0 0 S 1 1 2 2 3 3 4 4");
        Assert.HasCount(3, smooth);

        // The second S follows a cubic, so its first control point is the reflection of (1,1) about (2,2), which is (3,3).
        AssertCubic(smooth[1], 0, 0, 1, 1, 2, 2);
        AssertCubic(smooth[2], 3, 3, 3, 3, 4, 4);

        IReadOnlyList<SvgPathCommand> quads = Read("M 0 0 q 1 1 2 2 1 1 2 2");
        Assert.HasCount(3, quads);
        AssertQuad(quads[2], 3, 3, 4, 4);

        IReadOnlyList<SvgPathCommand> arcs = Read("M 0 0 A 1 1 0 0 0 5 5 1 1 0 1 1 6 6");
        Assert.HasCount(3, arcs);
        AssertArc(arcs[2], 1, 1, 0, true, true, 6, 6);
    }

    [TestMethod]
    public void Repetition_RecordsTheOffsetOfEachSet()
    {
        // "M 0 0 L 5 5 10 10": M at 0, L at 6, the repeated set starts at 12.
        IReadOnlyList<SvgPathCommand> commands = Read("M 0 0 L 5 5 10 10");

        Assert.AreEqual(0, commands[0].Offset);
        Assert.AreEqual(6, commands[1].Offset);
        Assert.AreEqual(12, commands[2].Offset);
    }

    [TestMethod]
    public void Repetition_WithCommasBetweenSets_IsAllowed()
    {
        IReadOnlyList<SvgPathCommand> commands = Read("M0,0 L1,2,3,4 , 5 6");

        Assert.HasCount(4, commands);
        AssertLine(commands[1], 1, 2);
        AssertLine(commands[2], 3, 4);
        AssertLine(commands[3], 5, 6);
    }

    // ---- Number syntax ----

    [TestMethod]
    [DataRow("M1-2", 1.0, -2.0)]
    [DataRow("M1+2", 1.0, 2.0)]
    [DataRow("M.5.5", 0.5, 0.5)]
    [DataRow("M1e3 2E-1", 1000.0, 0.2)]
    [DataRow("M1e+3,2e0", 1000.0, 2.0)]
    [DataRow("M+1.5 -.5", 1.5, -0.5)]
    [DataRow("M1. 2.", 1.0, 2.0)]
    [DataRow("M1.e1 2", 10.0, 2.0)]
    [DataRow("M1e-2.5", 0.01, 0.5)]
    [DataRow("M1.5.5", 1.5, 0.5)]
    [DataRow("M-1-2", -1.0, -2.0)]
    [DataRow("M007 -0", 7.0, 0.0)]
    public void Numbers_FollowTheGrammar(string data, double x, double y)
    {
        IReadOnlyList<SvgPathCommand> commands = Read(data);

        Assert.HasCount(1, commands);
        AssertMove(commands[0], x, y);
    }

    [TestMethod]
    public void Number_WithManyDigitsAndLargeExponent_ReadsTheNearestDouble()
    {
        IReadOnlyList<SvgPathCommand> commands = Read("M 123456789012345678901234567890 1.7976931348623157e308");

        Assert.AreEqual(1.2345678901234568e29, commands[0].X);
        Assert.AreEqual(double.MaxValue, commands[0].Y);
    }

    [TestMethod]
    public void Numbers_AreReadWithTheInvariantCulture()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = TestGlobalization.IsInvariant ? CultureInfo.InvariantCulture : new CultureInfo("de-DE");

            IReadOnlyList<SvgPathCommand> commands = Read("M 1.5 2.25 L 1e3 -0.5");

            AssertMove(commands[0], 1.5, 2.25);
            AssertLine(commands[1], 1000, -0.5);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    // ---- Arc flags ----

    [TestMethod]
    public void ArcFlags_WrittenWithoutSeparators_AreReadAsSingleCharacters()
    {
        // "a1,1 0 01.5.5": rx 1, ry 1, rotation 0, large-arc 0, sweep 1, then the end point .5 .5.
        IReadOnlyList<SvgPathCommand> commands = Read("M 0 0 a1,1 0 01.5.5");

        Assert.HasCount(2, commands);
        AssertArc(commands[1], 1, 1, 0, false, true, 0.5, 0.5);
    }

    [TestMethod]
    [DataRow("M 0 0 a1 1 0 0 1 2 3", false, true, 2.0, 3.0)]
    [DataRow("M 0 0 a1 1 0 0,1 2 3", false, true, 2.0, 3.0)]
    [DataRow("M 0 0 a1 1 0 0 , 1 2 3", false, true, 2.0, 3.0)]
    [DataRow("M 0 0 a1 1 0 01 2 3", false, true, 2.0, 3.0)]
    [DataRow("M 0 0 a1 1 0 012 3", false, true, 2.0, 3.0)]
    [DataRow("M 0 0 a1 1 0 11 2 3", true, true, 2.0, 3.0)]
    [DataRow("M 0 0 a1 1 0 10-2-3", true, false, -2.0, -3.0)]
    [DataRow("M 0 0 a1 1 0 00,2,3", false, false, 2.0, 3.0)]
    [DataRow("M 0 0 a1 1 0 1 1.5.5", true, true, 0.5, 0.5)]
    public void ArcFlags_InEverySeparatorForm_ReadTheSameWay(string data, bool large, bool sweep, double x, double y)
    {
        IReadOnlyList<SvgPathCommand> commands = Read(data);

        AssertArc(commands[1], 1, 1, 0, large, sweep, x, y);
    }

    [TestMethod]
    public void ArcRepetition_WithCompactFlags_ReadsEachSet()
    {
        IReadOnlyList<SvgPathCommand> commands = Read("M0 0a1 1 0 011 1 1 1 0 101 1");

        Assert.HasCount(3, commands);
        AssertArc(commands[1], 1, 1, 0, false, true, 1, 1);
        AssertArc(commands[2], 1, 1, 0, true, false, 2, 2);
    }

    // ---- Errors ----

    [TestMethod]
    [DataRow("L 10 10", 0, "'M'", "'L'")]
    [DataRow("10 10", 0, "'M'", "'1'")]
    [DataRow("z", 0, "'M'", "'z'")]
    [DataRow("M", 1, "a number", "end of data")]
    [DataRow("M 10", 4, "a number", "end of data")]
    [DataRow("M 10 20 L 30", 12, "a number", "end of data")]
    [DataRow("M,10 20", 1, "a number", "','")]
    [DataRow("M 10,,20", 5, "a number", "','")]
    [DataRow("M 10 20 L 30 40,", 16, "a number after ','", "end of data")]
    [DataRow("M 0 0 L 1 2, M 3 4", 13, "a number after ','", "'M'")]
    [DataRow("M 10 20 Z 5", 10, "a command letter", "'5'")]
    [DataRow("M 10 20 Z,", 9, "a command letter", "','")]
    [DataRow("M 0 0 X 1 2", 6, "a command letter", "'X'")]
    [DataRow("M 0 0 L 1 2 e", 12, "a command letter", "'e'")]
    [DataRow("M 0 0 L 1e", 10, "a digit of the exponent", "end of data")]
    [DataRow("M 0 0 L 1e+x", 11, "a digit of the exponent", "'x'")]
    [DataRow("M 0 0 L - 1", 9, "a digit after the sign", "' '")]
    [DataRow("M 0 0 L . 1", 9, "a digit after '.'", "' '")]
    [DataRow("M 0 0 L +.e1 1", 10, "a digit after '.'", "'e'")]
    [DataRow("M 0 0 L 1 2 3", 13, "a number", "end of data")]
    [DataRow("M 0 0 H x", 8, "a number", "'x'")]
    [DataRow("M 0 0 C 1 2 3 4 5", 17, "a number", "end of data")]
    [DataRow("M 0 0 A 1 1 0 2 0 5 5", 14, "the large-arc flag", "'2'")]
    [DataRow("M 0 0 A 1 1 0 0 2 5 5", 16, "the sweep flag", "'2'")]
    [DataRow("M 0 0 A 1 1 0 ,,0 0 5 5", 15, "the large-arc flag", "','")]
    [DataRow("M 0 0 A 1 1 0 0", 15, "the sweep flag", "end of data")]
    [DataRow("M 0 0 A 1 1 0 .5 0 1 1", 14, "the large-arc flag", "'.'")]
    [DataRow("M 0 0 A 1 1 0 0 0 5", 19, "a number", "end of data")]
    [DataRow("M 0 0 a 1 x", 10, "a number", "'x'")]
    [DataRow("M 1_0", 3, "a number", "'_'")]
    public void Errors_ReportTheOffsetTheExpectedTokenAndTheFoundToken(string data, int offset, string expected, string found)
    {
        SvgPathError error = Reject(data);

        Assert.AreEqual(offset, error.Offset, data);
        StringAssert.Contains(error.Expected, expected, data);
        Assert.AreEqual(found, error.Found, data);
        Assert.IsFalse(error.IsLimitExceeded);
    }

    [TestMethod]
    public void Error_PartWayThrough_RejectsTheWholePathAtTheOffendingCharacter()
    {
        const string Data = "M 0 0 L 10 10 L 20 foo";

        SvgPathError error = Reject(Data);

        Assert.AreEqual(Data.IndexOf('f', StringComparison.Ordinal), error.Offset);
        Assert.AreEqual("'f'", error.Found);
    }

    [TestMethod]
    public void Error_InTheMiddleOfASet_IsNotRecoveredByTheCommandThatFollows()
    {
        // "L 10 M 5 5": the set of L has one number then a letter; the error is where the second number was due.
        SvgPathError error = Reject("M 0 0 L 10 M 5 5");

        Assert.AreEqual(11, error.Offset);
        Assert.AreEqual("'M'", error.Found);
    }

    [TestMethod]
    public void Number_BeyondTheRangeOfADouble_IsRejectedAtItsStart()
    {
        SvgPathError error = Reject("M 1e999 0");

        Assert.AreEqual(2, error.Offset);
        StringAssert.Contains(error.Expected, "range of a double");
        Assert.AreEqual("'1e999'", error.Found);
    }

    [TestMethod]
    public void Coordinate_ThatOverflowsWhenARelativeOneIsAdded_IsRejectedAtItsCommand()
    {
        const string Data = "M 1.5e308 0 l 1.5e308 0";

        SvgPathError error = Reject(Data);

        Assert.AreEqual(Data.IndexOf('l', StringComparison.Ordinal), error.Offset);
        StringAssert.Contains(error.Expected, "range of a double");
    }

    [TestMethod]
    public void Coordinate_ThatOverflowsInAReflectedControlPoint_IsRejected()
    {
        // The reflection 2 * 1e308 - (-1e308) is beyond the range of a double although every number written is within it.
        Assert.IsFalse(SvgPathParser.TryParse("M 1e308 0 C 0 0 -1e308 0 1e308 0 S 1 1 2 2", out _, out SvgPathError error));
        StringAssert.Contains(error.Expected, "range of a double");
    }

    [TestMethod]
    public void Found_QuotesAndEscapesAControlCharacterAndALoneSurrogate()
    {
        SvgPathError control = Reject("M 0 0 \u0001");
        SvgPathError surrogate = Reject("M 0 0 \uD800");

        Assert.IsFalse(control.Found.Contains('\u0001', StringComparison.Ordinal));
        Assert.IsFalse(surrogate.Found.Contains('\uD800', StringComparison.Ordinal));
        Assert.AreEqual(6, control.Offset);
        Assert.AreEqual(6, surrogate.Offset);
    }

    // ---- The exception and the diagnostic ----

    [TestMethod]
    public void Parse_OfInvalidData_ThrowsPsa0916WithTheOffsetAndReportsIt()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        SvgPathException error = Assert.Throws<SvgPathException>(() => SvgPathParser.Parse("M 0 0\nL 1 x", reporter));

        Assert.AreEqual("PSA0916", error.Code.ToString());
        Assert.AreEqual(10, error.Offset);
        Assert.AreEqual("'x'", error.Found);
        Assert.AreEqual("a number", error.Expected);
        Assert.IsFalse(error.IsLimitExceeded);
        Assert.IsNotNull(error.Location);
        Assert.AreEqual(2, error.Location.Line);
        Assert.AreEqual(5, error.Location.Column);
        StringAssert.Contains(error.Message, "offset 10");
        StringAssert.Contains(error.Message, "expected a number but found 'x'");
        Diagnostic diagnostic = sink.Diagnostics.Single();
        Assert.AreEqual("PSA0916", diagnostic.Code.ToString());
        Assert.AreEqual(error.Message, diagnostic.Message);
        Assert.AreEqual(DiagnosticCategory.UnexpectedContent, diagnostic.Category);
    }

    [TestMethod]
    public void Parse_OfValidData_ReturnsThePathAndReportsNothing()
    {
        var sink = new CollectingDiagnosticsSink();

        SvgPath path = SvgPathParser.Parse("M 0 0 L 1 1", new DiagnosticsReporter(sink));

        Assert.HasCount(2, path.Commands);
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void Parse_WithoutAReporter_StillThrows()
    {
        Assert.Throws<SvgPathException>(() => SvgPathParser.Parse("L"));
    }

    [TestMethod]
    public void NullData_IsRejected()
    {
        Assert.Throws<ArgumentNullException>(() => SvgPathParser.Parse(null!));
        Assert.Throws<ArgumentNullException>(() => SvgPathParser.TryParse(null!, out _, out _));
    }

    // ---- Limits (FR-SHP-306) ----

    [TestMethod]
    public void Data_OfExactlyOneMebibyte_IsAccepted()
    {
        string data = "M 0 0" + new string(' ', SvgPathParser.MaxLength - 5);

        Assert.AreEqual(1_048_576, data.Length);
        Assert.HasCount(1, Read(data));
    }

    [TestMethod]
    public void Data_OneCharacterOverOneMebibyte_FailsWithTheLimitBeforeItIsRead()
    {
        // The content is invalid from its first character: the limit is reported, not the grammar error, so nothing was read.
        string data = "X" + new string(' ', SvgPathParser.MaxLength);

        SvgPathError error = Reject(data);

        Assert.IsTrue(error.IsLimitExceeded);
        Assert.AreEqual(SvgPathParser.MaxLength, error.Offset);
        StringAssert.Contains(error.Reason, "1048577");
    }

    [TestMethod]
    public void Data_OverTheLimit_ThrowsPsa0916AsALimit()
    {
        var sink = new CollectingDiagnosticsSink();
        string data = new('M', SvgPathParser.MaxLength + 1);

        SvgPathException error = Assert.Throws<SvgPathException>(() => SvgPathParser.Parse(data, new DiagnosticsReporter(sink)));

        Assert.AreEqual("PSA0916", error.Code.ToString());
        Assert.IsTrue(error.IsLimitExceeded);
        Assert.AreEqual(SvgPathParser.MaxLength, error.Offset);
        Assert.AreEqual(DiagnosticCategory.Limits, sink.Diagnostics.Single().Category);
        Assert.IsLessThan(300, error.Message.Length, "The message does not quote the data.");
    }

    [TestMethod]
    public void Commands_OfExactlyTheLimit_AreAccepted()
    {
        // One m and 99,999 relative lines by implicit repetition: 100,000 commands, the last line ending at x = 99,999.
        var data = new StringBuilder("m 0 0");
        for (int i = 0; i < SvgPathParser.MaxCommands - 1; i++)
        {
            data.Append(" 1 1");
        }

        Assert.IsTrue(SvgPathParser.TryParse(data.ToString(), out SvgPath? path, out _));

        Assert.AreEqual(100_000, path.SourceCommandCount);
        Assert.HasCount(100_000, path.Commands);
        Assert.AreEqual(99_999, path.Commands[^1].X);
    }

    [TestMethod]
    public void Commands_OneOverTheLimit_FailAtTheFirstCommandOverIt()
    {
        var data = new StringBuilder("m 0 0");
        for (int i = 0; i < SvgPathParser.MaxCommands - 1; i++)
        {
            data.Append(" 1 1");
        }

        int overOffset = data.Length + 1;
        data.Append(" 1 1");

        SvgPathError error = Reject(data.ToString());

        Assert.IsTrue(error.IsLimitExceeded);
        Assert.AreEqual(overOffset, error.Offset);
        StringAssert.Contains(error.Reason, "100000");
    }

    [TestMethod]
    public void Commands_WrittenAsClosePaths_CountAgainstTheLimit()
    {
        string data = "M 0 0" + string.Concat(Enumerable.Repeat("z", SvgPathParser.MaxCommands));

        SvgPathError error = Reject(data);

        Assert.IsTrue(error.IsLimitExceeded);
        Assert.AreEqual(data.Length - 1, error.Offset);
    }

    [TestMethod]
    public void Commands_WithAnImpliedMoveAfterEveryClose_AreCountedAsWrittenAndBoundedByTwiceTheLimit()
    {
        // M, then 49,999 pairs "L z" and a last L: 100,000 commands as written. The first L follows the M and brings no move; each of the
        // other 49,998 L after a z brings an implied move, and so does the last one: 1 + 2 + (49,998 * 3) + 2 = 149,999 commands held.
        string data = "M 0 0" + string.Concat(Enumerable.Repeat(" L 1 1 z", 49_999)) + " L 2 2";

        Assert.IsTrue(SvgPathParser.TryParse(data, out SvgPath? path, out _));

        Assert.AreEqual(100_000, path.SourceCommandCount);
        Assert.HasCount(149_999, path.Commands);
        Assert.IsLessThanOrEqualTo(2 * SvgPathParser.MaxCommands, path.Commands.Count);
    }

    [TestMethod]
    public void Number_OfAboutAMillionDigits_IsReadWithoutRunningAway()
    {
        string data = "M " + new string('0', 1_000_000) + "5 0";

        Assert.IsLessThan(SvgPathParser.MaxLength, data.Length);
        Assert.IsTrue(SvgPathParser.TryParse(data, out SvgPath? path, out SvgPathError error), $"{error.Expected}");
        Assert.AreEqual(5, path.Commands[0].X);
    }
}
