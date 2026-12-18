// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Graphics.Paths;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Xps.Tests.Writer;

/// <summary>
/// Tests of the abbreviated geometry writer (T28.03.02, FR-XPS-022, FR-XPS-023): the fill-rule command, each verb, absolute coordinates rounded
/// to 1/10,000 without exponents, the subpath structure and the culture independence of the text.
/// </summary>
/// <remarks>
/// The expected texts are written by hand from the abbreviated syntax of ECMA-388 (<c>F0</c>/<c>F1</c>, <c>M</c>, <c>L</c>, <c>Q</c>, <c>C</c>,
/// <c>Z</c>; points as <c>x,y</c>); rounding is worked out on paper. The grammar check parses the text with a tokenizer of its own and compares
/// the numbers with the path, so it does not share code with the writer.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class XpsGeometryWriterTests
{
    private static readonly Regex s_grammar = new(
        @"^F[01]( M \S+,\S+( (L \S+,\S+|Q \S+,\S+ \S+,\S+|C \S+,\S+ \S+,\S+ \S+,\S+))*( Z)?)+$",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture,
        TimeSpan.FromSeconds(5));

    private static Path Polyline(params (float X, float Y)[] points)
    {
        PathBuilder builder = new PathBuilder().MoveTo(new Vector2(points[0].X, points[0].Y));
        for (int i = 1; i < points.Length; i++)
        {
            _ = builder.LineTo(new Vector2(points[i].X, points[i].Y));
        }

        return builder.ToPath();
    }

    private static Path Square()
    {
        return new PathBuilder()
            .MoveTo(new Vector2(0, 0))
            .LineTo(new Vector2(10, 0))
            .LineTo(new Vector2(10, 10))
            .LineTo(new Vector2(0, 10))
            .Close()
            .ToPath();
    }

    [TestMethod]
    [Requirement("FR-XPS-023")]
    public void Write_MoveLineClose_AbsoluteVerbs()
    {
        Assert.AreEqual("F1 M 0,0 L 10,0 L 10,10 L 0,10 Z", XpsGeometryWriter.Write(Square(), FillRule.NonZero));
    }

    [TestMethod]
    [Requirement("FR-XPS-023")]
    public void Write_Quadratic_UsesQWithControlThenEnd()
    {
        var path = new PathBuilder().MoveTo(new Vector2(1, 2)).QuadTo(new Vector2(5, 6), new Vector2(9, 2)).ToPath();

        Assert.AreEqual("F1 M 1,2 Q 5,6 9,2", XpsGeometryWriter.Write(path, FillRule.NonZero), "The quadratic keeps its own verb; it is not raised to a cubic.");
    }

    [TestMethod]
    [Requirement("FR-XPS-023")]
    public void Write_Cubic_UsesCWithTwoControlsThenEnd()
    {
        var path = new PathBuilder().MoveTo(new Vector2(0, 0)).CubicTo(new Vector2(1, 2), new Vector2(3, 4), new Vector2(5, 0)).Close().ToPath();

        Assert.AreEqual("F1 M 0,0 C 1,2 3,4 5,0 Z", XpsGeometryWriter.Write(path, FillRule.NonZero));
    }

    [TestMethod]
    [Requirement("FR-XPS-023")]
    public void Write_EveryVerbInOnePath_InDrawingOrder()
    {
        var path = new PathBuilder()
            .MoveTo(new Vector2(0, 0))
            .LineTo(new Vector2(10, 0))
            .QuadTo(new Vector2(15, 5), new Vector2(10, 10))
            .CubicTo(new Vector2(8, 12), new Vector2(2, 12), new Vector2(0, 10))
            .Close()
            .ToPath();

        Assert.AreEqual("F1 M 0,0 L 10,0 Q 15,5 10,10 C 8,12 2,12 0,10 Z", XpsGeometryWriter.Write(path, FillRule.NonZero));
    }

    [TestMethod]
    [Requirement("FR-XPS-022")]
    public void Write_FillRule_PrefixIsF0ForEvenOddAndF1ForNonZero()
    {
        Path path = Square();

        Assert.IsTrue(XpsGeometryWriter.Write(path, FillRule.EvenOdd).StartsWith("F0 M ", StringComparison.Ordinal), "EvenOdd is F0.");
        Assert.IsTrue(XpsGeometryWriter.Write(path, FillRule.NonZero).StartsWith("F1 M ", StringComparison.Ordinal), "NonZero is F1.");
        Assert.AreEqual("F0", XpsGeometryWriter.EvenOddPrefix);
        Assert.AreEqual("F1", XpsGeometryWriter.NonZeroPrefix);
        Assert.AreEqual("F0", XpsGeometryWriter.FillRuleCommand(FillRule.EvenOdd));
        Assert.AreEqual("F1", XpsGeometryWriter.FillRuleCommand(FillRule.NonZero));
    }

    [TestMethod]
    [Requirement("FR-XPS-022")]
    public void Write_StrokeOnlyPath_StillCarriesTheRule()
    {
        // The rule is irrelevant to a stroke, but the text is the same shape for every path, so that the output does not depend on how it is used.
        string text = XpsGeometryWriter.Write(Polyline((0, 0), (5, 5)), FillRule.EvenOdd);

        Assert.AreEqual("F0 M 0,0 L 5,5", text);
    }

    [TestMethod]
    [Requirement("FR-XPS-023")]
    public void Write_OpenSubpath_HasNoClose()
    {
        string text = XpsGeometryWriter.Write(Polyline((0, 0), (4, 0), (4, 3)), FillRule.NonZero);

        Assert.AreEqual("F1 M 0,0 L 4,0 L 4,3", text);
    }

    [TestMethod]
    [Requirement("FR-XPS-023")]
    public void Write_SeveralSubpaths_EachStartsWithM()
    {
        var path = new PathBuilder()
            .MoveTo(new Vector2(0, 0)).LineTo(new Vector2(1, 0)).LineTo(new Vector2(1, 1)).Close()
            .MoveTo(new Vector2(5, 5)).LineTo(new Vector2(6, 5))
            .MoveTo(new Vector2(8, 8)).LineTo(new Vector2(9, 9)).Close()
            .ToPath();

        Assert.AreEqual("F0 M 0,0 L 1,0 L 1,1 Z M 5,5 L 6,5 M 8,8 L 9,9 Z", XpsGeometryWriter.Write(path, FillRule.EvenOdd));
    }

    [TestMethod]
    [Requirement("FR-XPS-023")]
    public void Write_SegmentAfterClose_RestartsWithM()
    {
        // The canonical path puts the implicit move back to the start point that XPS needs: a figure cannot continue after Z.
        var path = new PathBuilder().MoveTo(new Vector2(2, 3)).LineTo(new Vector2(7, 3)).LineTo(new Vector2(7, 9)).Close().LineTo(new Vector2(4, 4)).ToPath();

        Assert.AreEqual("F1 M 2,3 L 7,3 L 7,9 Z M 2,3 L 4,4", XpsGeometryWriter.Write(path, FillRule.NonZero));
    }

    [TestMethod]
    [Requirement("FR-XPS-023")]
    public void Write_ZeroLengthSubpath_IsKept()
    {
        // A closed zero-length subpath draws a cap in a stroke (FR-DLS-022), so it stays.
        var path = new PathBuilder().MoveTo(new Vector2(3, 3)).Close().ToPath();

        Assert.AreEqual("F1 M 3,3 Z", XpsGeometryWriter.Write(path, FillRule.NonZero));
    }

    [TestMethod]
    [Requirement("FR-XPS-023")]
    public void Write_Rounding_ToOneTenThousandth()
    {
        // Values worked out on paper: 0.12344 -> 0.1234 (below the tie), 0.12346 -> 0.1235, 1.00004 -> 1, 2.50006 -> 2.5001.
        Path path = Polyline((0.12344f, 0.12346f), (1.00004f, 2.50006f));

        Assert.AreEqual("F1 M 0.1234,0.1235 L 1,2.5001", XpsGeometryWriter.Write(path, FillRule.NonZero));
    }

    [TestMethod]
    [Requirement("FR-XPS-023")]
    public void Write_Rounding_TieGoesAwayFromZero()
    {
        // 1/32 = 0.03125 and 5/32 = 0.15625 are exact in binary, so they are true ties at the fourth digit.
        Path path = Polyline((0.03125f, -0.03125f), (0.15625f, -0.15625f));

        Assert.AreEqual("F1 M 0.0313,-0.0313 L 0.1563,-0.1563", XpsGeometryWriter.Write(path, FillRule.NonZero));
    }

    [TestMethod]
    [Requirement("FR-XPS-023")]
    public void Write_Rounding_FloatNoiseDoesNotShowUp()
    {
        // 0.1f is 0.100000001490116... in binary; the text is 0.1, and 100.7f is 100.69999694..., written 100.7.
        Path path = Polyline((0.1f, 100.7f), (0.3f, 12.34f));

        Assert.AreEqual("F1 M 0.1,100.7 L 0.3,12.34", XpsGeometryWriter.Write(path, FillRule.NonZero));
    }

    [TestMethod]
    [Requirement("FR-XPS-023")]
    public void Write_NoNegativeZeroAndNoExponent()
    {
        // -0.00004 rounds to zero and has no sign; 1e-5 and 3e-7 round to 0; 1e-4 is 0.0001, never 1E-04; 1234567.5 has no exponent.
        Path path = Polyline((-0.00004f, -0f), (0.00001f, 3e-7f), (0.0001f, -0.0001f), (1234567.5f, -98765.25f));

        Assert.AreEqual("F1 M 0,0 L 0,0 L 0.0001,-0.0001 L 1234567.5,-98765.25", XpsGeometryWriter.Write(path, FillRule.NonZero));
    }

    [TestMethod]
    [Requirement("FR-XPS-023")]
    public void Write_NoTrailingZerosAndNoPlusSign()
    {
        Path path = Polyline((10.5f, 20.0f), (3.25f, 7.1f));

        string text = XpsGeometryWriter.Write(path, FillRule.NonZero);

        Assert.AreEqual("F1 M 10.5,20 L 3.25,7.1", text);
        Assert.IsFalse(text.Contains('+', StringComparison.Ordinal), "No plus sign.");
        Assert.IsFalse(text.Contains('E', StringComparison.OrdinalIgnoreCase), "No exponent.");
    }

    [TestMethod]
    [Requirement("FR-XPS-023")]
    public void Write_AnyCulture_SameText()
    {
        var path = new PathBuilder().MoveTo(new Vector2(1.5f, 2.25f)).CubicTo(new Vector2(3.5f, 4.5f), new Vector2(5.5f, 6.5f), new Vector2(7.5f, 8.5f)).LineTo(new Vector2(-1234567.5f, -0.25f)).ToPath();
        // The test host runs in invariant globalization mode, so a culture is built here: comma as the decimal separator, a typographic minus
        // sign, a dot as the group separator and a digit grouping that would break a long number.
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NumberGroupSeparator = ".";
        culture.NumberFormat.NegativeSign = "\u2212";
        culture.NumberFormat.PositiveSign = "plus";
        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = culture;
            Assert.AreEqual("F1 M 1.5,2.25 C 3.5,4.5 5.5,6.5 7.5,8.5 L -1234567.5,-0.25", XpsGeometryWriter.Write(path, FillRule.NonZero));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }
    [TestMethod]
    [Requirement("FR-XPS-023")]
    public void Write_SamePathTwice_SameText()
    {
        Path path = Square();

        Assert.AreEqual(XpsGeometryWriter.Write(path, FillRule.NonZero), XpsGeometryWriter.Write(Square(), FillRule.NonZero));
    }

    [TestMethod]
    [Requirement("FR-XPS-023")]
    public void Write_EmptyPath_GivesEmptyText()
    {
        Assert.AreEqual(string.Empty, XpsGeometryWriter.Write(Path.Empty, FillRule.NonZero));
        Assert.AreEqual(string.Empty, XpsGeometryWriter.Write(Path.Empty, FillRule.EvenOdd));
    }

    [TestMethod]
    [Requirement("FR-XPS-023")]
    public void Write_OutputMatchesTheGrammarAndTheNumbersOfThePath()
    {
        var path = new PathBuilder()
            .MoveTo(new Vector2(12.3456f, -7.891f))
            .LineTo(new Vector2(100.25f, 0.5f))
            .QuadTo(new Vector2(110.125f, 20.0625f), new Vector2(90.5f, 33.333f))
            .CubicTo(new Vector2(80f, 40f), new Vector2(-5.5f, 41.75f), new Vector2(-9.0625f, 3.1416f))
            .Close()
            .MoveTo(new Vector2(200f, 200f))
            .LineTo(new Vector2(201.5f, 202.5f))
            .ToPath();

        string text = XpsGeometryWriter.Write(path, FillRule.EvenOdd);

        Assert.IsTrue(s_grammar.IsMatch(text), text);

        // Parse the numbers back with an independent tokenizer: the verbs and the numbers, in order, equal those of the path to 5e-5.
        string[] tokens = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Assert.AreEqual("F0", tokens[0]);
        var verbs = new List<char>();
        var numbers = new List<double>();
        foreach (string token in tokens.Skip(1))
        {
            if (token.Length == 1 && char.IsAsciiLetter(token[0]))
            {
                verbs.Add(token[0]);
                continue;
            }

            foreach (string number in token.Split(','))
            {
                numbers.Add(double.Parse(number, NumberStyles.Float, CultureInfo.InvariantCulture));
            }
        }

        Assert.AreEqual("MLQCZML", new string([.. verbs]));
        float[] expected = [.. path.Points.ToArray().SelectMany(p => new[] { p.X, p.Y })];
        Assert.HasCount(expected.Length, numbers);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], numbers[i], 5.0000001e-5, "number " + i.ToString(CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    [Requirement("FR-XPS-022")]
    public void Write_AsClip_FeedsTheCanvasAttribute()
    {
        // SR-XPS-011: the clip text goes into the Clip attribute of a Canvas through the page writer, and survives an XML round trip unchanged.
        string clip = XpsGeometryWriter.Write(Square(), FillRule.EvenOdd);
        using var stream = new MemoryStream();
        using (var page = FixedPageWriter.Begin(XpsVariant.MsXps, 100, 100, "en", null, stream))
        {
            page.StartCanvas(clip: clip);
            page.EndCanvas();
            page.Complete();
        }

        var document = XDocument.Parse(new UTF8Encoding(false).GetString(stream.ToArray()));
        XElement inner = document.Root!.Elements().Single().Elements().Single();

        Assert.AreEqual("Canvas", inner.Name.LocalName);
        Assert.AreEqual("F0 M 0,0 L 10,0 L 10,10 L 0,10 Z", (string?)inner.Attribute("Clip"));
    }

    [TestMethod]
    [Requirement("FR-XPS-023")]
    public void Append_AddsCommandsWithoutTheRule_EachAfterOneSpace()
    {
        var text = new StringBuilder("F1");

        XpsGeometryWriter.Append(text, Polyline((1, 2), (3, 4)));

        Assert.AreEqual("F1 M 1,2 L 3,4", text.ToString());
    }

    [TestMethod]
    [Requirement("FR-XPS-023")]
    public void Write_CoordinateBeyondOneBillion_IsRejected()
    {
        Path path = Polyline((0, 0), (3e9f, 1));

        _ = Assert.ThrowsExactly<ArgumentException>(() => XpsGeometryWriter.Write(path, FillRule.NonZero));
    }

    [TestMethod]
    [Requirement("FR-XPS-022")]
    public void Write_InvalidArguments_Throw()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => XpsGeometryWriter.Write(null!, FillRule.NonZero));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => XpsGeometryWriter.Write(Square(), (FillRule)7));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => XpsGeometryWriter.Write(Path.Empty, (FillRule)7), "The rule is checked before the path is looked at.");
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => XpsGeometryWriter.FillRuleCommand((FillRule)(-1)));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => XpsGeometryWriter.Append(null!, Square()));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => XpsGeometryWriter.Append(new StringBuilder(), null!));
    }
}
