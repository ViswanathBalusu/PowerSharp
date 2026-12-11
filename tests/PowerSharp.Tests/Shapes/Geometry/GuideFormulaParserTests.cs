// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Xml.Linq;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.Shapes.Geometry;

/// <summary>
/// Tests of <see cref="GuideFormula"/> and <see cref="GeometryValue"/> (T09.03.02, FR-SHP-100, FR-SHP-101, FR-SHP-122, TR-SHP-003): all
/// 17 operators parse, formulas are written in canonical single-space form and keep their text until edited, every rejection names
/// the token and its position, and every formula of the two ECMA-376 definition files reads and round-trips.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-100")]
[Requirement("FR-SHP-101")]
[Requirement("FR-SHP-122")]
[Requirement("TR-SHP-003")]
public sealed class GuideFormulaParserTests
{
    // The wording of the attachment's four-operand erratum (tools/GeometryGen GeometryVocabulary.Errata).
    private static readonly string[] s_fourOperandErrata =
    [
        "+- xH 0 dxB 0", "+- yH 0 dyB 0", "+- xI 0 dxJ 0", "+- yI 0 dyJ 0",
    ];

    // ---- The operators ----

    [TestMethod]
    [DataRow("*/ w 1 2", GuideOperator.MultiplyDivide, 3)]
    [DataRow("+- ss 0 adj", GuideOperator.AddSubtract, 3)]
    [DataRow("+/ a b 2", GuideOperator.AddDivide, 3)]
    [DataRow("?: x 1 0", GuideOperator.IfElse, 3)]
    [DataRow("abs x", GuideOperator.Absolute, 1)]
    [DataRow("at2 dx dy", GuideOperator.ArcTan2, 2)]
    [DataRow("cat2 wd2 c1 c2", GuideOperator.CosArcTan2, 3)]
    [DataRow("cos wd2 stAng", GuideOperator.Cosine, 2)]
    [DataRow("max a 100", GuideOperator.Maximum, 2)]
    [DataRow("min a 100", GuideOperator.Minimum, 2)]
    [DataRow("mod dx dy 0", GuideOperator.Modulus, 3)]
    [DataRow("pin 0 adj1 50000", GuideOperator.Pin, 3)]
    [DataRow("sat2 hd2 c1 c2", GuideOperator.SinArcTan2, 3)]
    [DataRow("sin hd2 stAng", GuideOperator.Sine, 2)]
    [DataRow("sqrt x", GuideOperator.SquareRoot, 1)]
    [DataRow("tan ss ang", GuideOperator.Tangent, 2)]
    [DataRow("val 21600", GuideOperator.Value, 1)]
    public void Parse_AcceptsEachOperator(string text, GuideOperator expected, int operands)
    {
        var formula = GuideFormula.Parse(text);

        Assert.AreEqual(expected, formula.Operator);
        Assert.AreEqual(operands, formula.OperandCount);
        Assert.AreEqual(operands >= 2, formula.B.HasValue);
        Assert.AreEqual(operands == 3, formula.C.HasValue);
        Assert.AreEqual(text, formula.ToString());
        Assert.AreEqual(text, formula.OriginalText);
    }

    [TestMethod]
    public void Parse_CoversAllSeventeenOperatorsOnce()
    {
        // The operators of ECMA-376 Part 1 section 20.1.9.11 in the order of the preset tables (tools/GeometryGen GeometryVocabulary.Operators).
        string[] tokens = ["*/", "+-", "+/", "?:", "abs", "at2", "cat2", "cos", "max", "min", "mod", "pin", "sat2", "sin", "sqrt", "tan", "val"];
        int[] arity = [3, 3, 3, 3, 1, 2, 3, 2, 2, 2, 3, 3, 3, 2, 1, 2, 1];
        GuideOperator[] members = Enum.GetValues<GuideOperator>();

        Assert.HasCount(17, members);
        for (int i = 0; i < tokens.Length; i++)
        {
            Assert.AreEqual((GuideOperator)i, members[i], tokens[i]);
            Assert.AreEqual(tokens[i], GuideFormula.TokenOf((GuideOperator)i));
            Assert.AreEqual(arity[i], GuideFormula.OperandCountOf((GuideOperator)i), tokens[i]);
            string text = tokens[i] + string.Concat(Enumerable.Repeat(" 1", arity[i]));
            Assert.AreEqual((GuideOperator)i, GuideFormula.Parse(text).Operator, text);
        }
    }

    [TestMethod]
    public void Parse_ReadsOperandsAsLiteralsOrNames()
    {
        var formula = GuideFormula.Parse("*/ -5400000 3cd4 +7");

        Assert.IsTrue(formula.A.IsLiteral);
        Assert.AreEqual(-5_400_000, formula.A.Literal);
        Assert.IsTrue(formula.B!.Value.IsGuide);
        Assert.AreEqual("3cd4", formula.B.Value.GuideName);
        Assert.AreEqual(7, formula.C!.Value.Literal);
        Assert.AreEqual("*/ -5400000 3cd4 7", formula.ToString());
        Assert.AreEqual("*/ -5400000 3cd4 +7", formula.Text);
    }

    [TestMethod]
    public void Parse_AcceptsNegativeAndLimitLiterals()
    {
        Assert.AreEqual(-1, GuideFormula.Parse("val -1").A.Literal);
        Assert.AreEqual(0, GuideFormula.Parse("val -0").A.Literal);
        Assert.AreEqual(GeometryValue.MaxLiteralMagnitude, GuideFormula.Parse("val 1099511627776").A.Literal);
        Assert.AreEqual(-GeometryValue.MaxLiteralMagnitude, GuideFormula.Parse("val -1099511627776").A.Literal);
        Assert.AreEqual("val -3", GuideFormula.Parse("val -0003").ToString());
        Assert.AreEqual("val 5", GuideFormula.Parse("val +5").ToString());
    }

    [TestMethod]
    public void Parse_AcceptsAnyNumberOfSpacesBetweenAndAroundTokens()
    {
        var formula = GuideFormula.Parse("   +-    xH   0    dxB  ");

        Assert.AreEqual("+- xH 0 dxB", formula.ToString());
        Assert.AreEqual("   +-    xH   0    dxB  ", formula.OriginalText);
        Assert.AreEqual(GuideFormula.Parse("+- xH 0 dxB"), formula);
    }

    // ---- Canonical writer and verbatim text (FR-SHP-122) ----

    [TestMethod]
    public void Text_IsVerbatimWhileUnchangedAndCanonicalWhenEdited()
    {
        var parsed = GuideFormula.Parse("*/   w  1 2 ");
        Assert.AreEqual("*/   w  1 2 ", parsed.Text);

        GuideFormula edited = parsed with { A = GeometryValue.Guide("h") };
        Assert.IsNull(edited.OriginalText);
        Assert.AreEqual("*/ h 1 2", edited.Text);

        GuideFormula restored = edited with { A = GeometryValue.Guide("w") };
        Assert.AreEqual(parsed, restored);
        Assert.AreEqual("*/   w  1 2 ", restored.Text, "A copy whose value is unchanged is still the parsed formula.");

        var constructed = new GuideFormula(GuideOperator.MultiplyDivide, GeometryValue.Guide("w"), GeometryValue.Of(1), GeometryValue.Of(2));
        Assert.IsNull(constructed.OriginalText);
        Assert.AreEqual("*/ w 1 2", constructed.Text);
        Assert.AreEqual(parsed, constructed);
        Assert.AreEqual(parsed.GetHashCode(), constructed.GetHashCode());
    }

    [TestMethod]
    public void ToString_DoesNotDependOnTheCulture()
    {
        TestGlobalization.RequireCultureData();
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            // Swedish writes the minus sign as U+2212 with ICU data.
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("sv-SE");
            Assert.AreEqual("val -5400000", GuideFormula.Parse("val -5400000").ToString());
            Assert.AreEqual("-12", GeometryValue.Of(-12).ToString());
            Assert.AreEqual(GuideFormula.Parse("pin -1 x 1"), GuideFormula.Parse("pin  -1 x 1"));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    // ---- Rejections (FR-SHP-101, TR-SHP-003) ----

    [TestMethod]
    [DataRow("", "empty", 1, 0)]
    [DataRow("    ", "empty", 1, 4)]
    [DataRow("foo 1 2 3", "unknown operator 'foo'", 1, 0)]
    [DataRow("  ABS 1", "unknown operator 'ABS'", 1, 2)]
    [DataRow("*/* 1 2 3", "unknown operator '*/*'", 1, 0)]
    [DataRow("val", "takes 1 operand(s) but the formula has 0", 2, 3)]
    [DataRow("+- a b", "takes 3 operand(s) but the formula has 2", 4, 6)]
    [DataRow("+- a b   ", "takes 3 operand(s) but the formula has 2", 4, 9)]
    [DataRow("max 1", "takes 2 operand(s) but the formula has 1", 3, 5)]
    [DataRow("val 1 2", "more; unexpected '2'", 3, 6)]
    [DataRow("sqrt x y", "more; unexpected 'y'", 3, 7)]
    [DataRow("+- xH 0 dxB 0", "more; unexpected '0'", 5, 12)]
    [DataRow("*/ a b c d", "more; unexpected 'd'", 5, 9)]
    [DataRow("val 1099511627777", "out of range", 2, 4)]
    [DataRow("val -1099511627777", "out of range", 2, 4)]
    [DataRow("val 99999999999999999999", "out of range", 2, 4)]
    [DataRow("val -9223372036854775808", "out of range", 2, 4)]
    [DataRow("pin 0 5 +99999999999999999999", "out of range", 4, 8)]
    [DataRow("val a\tb", "printable ASCII", 2, 4)]
    [DataRow("\tval 1", "unknown operator", 1, 0)]
    [DataRow("val café", "printable ASCII", 2, 4)]
    [DataRow("val a b", "printable ASCII", 2, 4)]
    public void Parse_RejectsWithTheTokenAndItsPosition(string text, string reason, int token, int position)
    {
        FormatException exception = Assert.ThrowsExactly<FormatException>(() => GuideFormula.Parse(text));

        StringAssert.Contains(exception.Message, reason);
        StringAssert.Contains(exception.Message, $"token {token}, position {position}");
        Assert.IsFalse(GuideFormula.TryParse(text, out GuideFormula? formula));
        Assert.IsNull(formula);
        Assert.IsFalse(GuideFormula.TryParseCore(text, out _, out GuideFormula.ParseError error));
        Assert.AreEqual(token, error.Token);
        Assert.AreEqual(position, error.Position);
    }

    [TestMethod]
    public void Parse_NamesTheGuideWhenGiven()
    {
        FormatException exception = Assert.ThrowsExactly<FormatException>(() => GuideFormula.Parse("pow x 2", "xB"));
        StringAssert.Contains(exception.Message, "'xB'");
        StringAssert.Contains(exception.Message, "unknown operator 'pow'");

        exception = Assert.ThrowsExactly<FormatException>(() => GuideFormula.Parse("pow x 2"));
        Assert.DoesNotContain("guide '", exception.Message);
    }

    [TestMethod]
    public void Parse_ClipsLongTokensInTheMessage()
    {
        string name = new('z', 500);

        FormatException exception = Assert.ThrowsExactly<FormatException>(() => GuideFormula.Parse(name + " 1"));

        Assert.IsLessThan(200, exception.Message.Length);
        Assert.Contains("...", exception.Message);
    }

    [TestMethod]
    public void Parse_RejectsNullAndTryParseReportsIt()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => GuideFormula.Parse(null!));
        Assert.IsFalse(GuideFormula.TryParse(null, out GuideFormula? formula));
        Assert.IsNull(formula);
        Assert.IsTrue(GuideFormula.TryParse("val 1", out formula));
        Assert.AreEqual(GuideOperator.Value, formula.Operator);
    }

    // ---- Construction ----

    [TestMethod]
    public void Constructor_ChecksTheOperandsAgainstTheOperator()
    {
        var one = GeometryValue.Of(1);

        Assert.ThrowsExactly<ArgumentException>(() => new GuideFormula(GuideOperator.Value, one, one));
        Assert.ThrowsExactly<ArgumentException>(() => new GuideFormula(GuideOperator.Value, one, null, one));
        Assert.ThrowsExactly<ArgumentException>(() => new GuideFormula(GuideOperator.Maximum, one));
        Assert.ThrowsExactly<ArgumentException>(() => new GuideFormula(GuideOperator.Maximum, one, one, one));
        Assert.ThrowsExactly<ArgumentException>(() => new GuideFormula(GuideOperator.Pin, one, one));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new GuideFormula((GuideOperator)99, one));
        Assert.AreEqual("abs 1", new GuideFormula(GuideOperator.Absolute, one).ToString());
        Assert.AreEqual("max 1 1", new GuideFormula(GuideOperator.Maximum, one, one).ToString());
    }

    // ---- GeometryValue ----

    [TestMethod]
    public void GeometryValue_IsALiteralOrAGuideAndDefaultsToZero()
    {
        var literal = GeometryValue.Of(-21_600);
        var guide = GeometryValue.Guide("wd2");

        Assert.IsTrue(literal.IsLiteral);
        Assert.IsFalse(literal.IsGuide);
        Assert.IsNull(literal.GuideName);
        Assert.AreEqual("-21600", literal.ToString());
        Assert.IsTrue(guide.IsGuide);
        Assert.IsFalse(guide.IsLiteral);
        Assert.AreEqual(0, guide.Literal);
        Assert.AreEqual("wd2", guide.ToString());
        Assert.AreEqual(GeometryValue.Of(0), default(GeometryValue));
        Assert.AreEqual(GeometryValue.Guide("wd2"), guide);
        Assert.AreNotEqual(GeometryValue.Of(3), GeometryValue.Guide("3"));
        Assert.AreEqual(long.MinValue.ToString(CultureInfo.InvariantCulture), GeometryValue.Of(long.MinValue).ToString());
    }

    [TestMethod]
    public void GeometryValueGuide_RejectsEmptyAndUnwritableNames()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => GeometryValue.Guide(null!));
        Assert.ThrowsExactly<ArgumentException>(() => GeometryValue.Guide(string.Empty));
        Assert.ThrowsExactly<ArgumentException>(() => GeometryValue.Guide("a b"));
        Assert.ThrowsExactly<ArgumentException>(() => GeometryValue.Guide("a\tb"));
        Assert.ThrowsExactly<ArgumentException>(() => GeometryValue.Guide("café"));
        Assert.AreEqual("3cd4", GeometryValue.Guide("3cd4").GuideName);
        Assert.IsTrue(GeometryValue.TryParseOperand("12", out GeometryValue value, out _));
        Assert.AreEqual(12, value.Literal);
        Assert.IsFalse(GeometryValue.TryParseOperand(string.Empty, out _, out string? reason));
        StringAssert.Contains(reason, "empty");
    }

    // ---- The ECMA-376 definition files ----

    [TestMethod]
    public void EveryFormulaOfTheDefinitionFiles_ParsesAndRoundTripsThroughTheCanonicalWriter()
    {
        List<(string File, string Preset, string Guide, string Formula)> formulas = ReadFormulas();
        Assert.IsGreaterThan(3000, formulas.Count);

        int rejected = 0;
        int irregular = 0;
        var operators = new HashSet<GuideOperator>();
        foreach ((string file, string preset, string guide, string text) in formulas)
        {
            string where = $"{file} {preset} {guide}: '{text}'";
            if (!GuideFormula.TryParse(text, out GuideFormula? formula))
            {
                // Only the four-operand erratum of the attachment is rejected, as FR-SHP-101 asks; the generator reads it with its extra 0 dropped.
                Assert.Contains(text, s_fourOperandErrata, where);
                FormatException exception = Assert.ThrowsExactly<FormatException>(() => GuideFormula.Parse(text, guide), where);
                StringAssert.Contains(exception.Message, $"'{guide}'", where);
                StringAssert.Contains(exception.Message, "token 5", where);
                string[] parts = text.Split(' ');
                Assert.AreEqual("0", parts[^1], where);
                Assert.IsTrue(GuideFormula.TryParse(string.Join(' ', parts[..^1]), out _), where);
                rejected++;
                continue;
            }

            operators.Add(formula.Operator);
            Assert.AreEqual(text, formula.OriginalText, where);
            Assert.AreEqual(text, formula.Text, where);

            // The attachment is in canonical form except for stray extra spaces (heptagon has "*/ vc  vf 100000"): the canonical writer
            // collapses them and the formula itself still writes verbatim (above).
            string canonical = formula.ToString();
            Assert.AreEqual(string.Join(' ', text.Split(' ', StringSplitOptions.RemoveEmptyEntries)), canonical, where);
            irregular += text == canonical ? 0 : 1;
            var reread = GuideFormula.Parse(canonical);
            Assert.AreEqual(formula, reread, where);
            Assert.AreEqual(canonical, reread.ToString(), where);
        }

        Assert.AreEqual(8, rejected, "The five-edition attachment has eight four-operand '+-' formulas (circularArrow, leftCircularArrow, leftRightCircularArrow).");
        Assert.HasCount(17, operators, "Every operator is used by a definition.");
        Assert.IsGreaterThan(0, irregular, "The attachment has formulas with extra spaces, which only the verbatim text keeps.");
    }

    [TestMethod]
    public void EveryFormulaOfTheDefinitionFiles_RoundTripsWhenWrittenWithExtraSpaces()
    {
        foreach ((string file, string preset, string guide, string text) in ReadFormulas())
        {
            if (!GuideFormula.TryParse(text, out GuideFormula? formula))
            {
                continue;
            }

            string spaced = " " + text.Replace(" ", "   ", StringComparison.Ordinal) + "  ";
            var reread = GuideFormula.Parse(spaced);
            Assert.AreEqual(formula, reread, $"{file} {preset} {guide}");
            Assert.AreEqual(formula.ToString(), reread.ToString(), $"{file} {preset} {guide}");
            Assert.AreEqual(spaced, reread.Text, $"{file} {preset} {guide}");
        }
    }

    private static List<(string File, string Preset, string Guide, string Formula)> ReadFormulas()
    {
        var result = new List<(string File, string Preset, string Guide, string Formula)>();
        foreach (string file in new[] { "presetShapeDefinitions.xml", "presetTextWarpDefinitions.xml" })
        {
            var document = XDocument.Load(RepositoryFiles.Path("eng/ecma376/part1-5th-2016/" + file));
            foreach (XElement gd in document.Descendants().Where(static e => e.Name.LocalName == "gd"))
            {
                string? fmla = (string?)gd.Attribute("fmla");
                if (fmla is null)
                {
                    continue;
                }

                // The element two levels up from a gd (gd, gdLst or avLst, preset) names the preset.
                string preset = gd.Parent?.Parent?.Name.LocalName ?? "?";
                result.Add((file, preset, (string?)gd.Attribute("name") ?? "?", fmla));
            }
        }

        return result;
    }
}
