// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations.Latex;

/// <summary>
/// Tests of the decoration mapper of the LaTeX reader (T19.06.03, FR-MTH-110, FR-MTH-114): growing delimiters with separators, the size
/// commands, accents, bars, braces and brackets, stacked limits, extensible arrows, boxes, cancels and phantoms against OMML goldens written
/// from the table of chapter 19 section 6.3 (ECMA-376-1 section 22.1).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-110")]
[Requirement("FR-MTH-114")]
public sealed class LatexDecorationTests
{
    // ---- Helpers: the expected OMML is composed here from the schema, not taken from the mapper ----

    private static string R(string text)
    {
        return "<m:r><m:t>" + text + "</m:t></m:r>";
    }

    private static string Normal(string text)
    {
        return "<m:r><m:rPr><m:nor m:val=\"1\"/></m:rPr><m:t>" + text + "</m:t></m:r>";
    }

    private static string Tag(string name, string content = "")
    {
        return content.Length == 0 ? "<" + name + "/>" : "<" + name + ">" + content + "</" + name + ">";
    }

    private static string Zone(string content = "")
    {
        return "<m:oMath>" + content + "</m:oMath>";
    }

    private static string Value(string name, string value)
    {
        return "<" + name + " m:val=\"" + value + "\"/>";
    }

    private static string Delimiters(string open, string? separator, string close, params string[] parts)
    {
        string properties = Value("m:begChr", open) + (separator is null ? string.Empty : Value("m:sepChr", separator)) + Value("m:endChr", close);
        return Tag("m:d", Tag("m:dPr", properties) + string.Concat(parts.Select(static part => Tag("m:e", part))));
    }

    private static string Accent(string character, string content)
    {
        return Tag("m:acc", Tag("m:accPr", Value("m:chr", character)) + Tag("m:e", content));
    }

    private static string Bar(string content, string? position = null)
    {
        return Tag("m:bar", (position is null ? string.Empty : Tag("m:barPr", Value("m:pos", position))) + Tag("m:e", content));
    }

    // A grouping character; the character and the position are written only when the model declares them.
    private static string Group(string? character, string? position, string content)
    {
        string properties = (character is null ? string.Empty : Value("m:chr", character)) + (position is null ? string.Empty : Value("m:pos", position));
        return Tag("m:groupChr", (properties.Length == 0 ? string.Empty : Tag("m:groupChrPr", properties)) + Tag("m:e", content));
    }

    private static string LimitAbove(string @base, string limit)
    {
        return Tag("m:limUpp", Tag("m:e", @base) + Tag("m:lim", limit));
    }

    private static string LimitBelow(string @base, string limit)
    {
        return Tag("m:limLow", Tag("m:e", @base) + Tag("m:lim", limit));
    }

    private static string Sup(string @base, string superscript)
    {
        return Tag("m:sSup", Tag("m:e", @base) + Tag("m:sup", superscript));
    }

    private static string Repeat(string text, int count)
    {
        return string.Concat(Enumerable.Repeat(text, count));
    }

    private static MathZone Map(string latex, bool allowUnknown = false, DiagnosticsReporter? reporter = null)
    {
        return LatexStructureMapper.Map(LatexParser.Parse(latex, allowUnknown, reporter: reporter), latex, reporter);
    }

    private static string Omml(string latex)
    {
        return MathOmmlSketch.Write(Map(latex));
    }

    private static void Check(string latex, string expectedContent)
    {
        Assert.AreEqual(Zone(expectedContent), Omml(latex), latex);
    }

    private static MathParseException Fails(string latex)
    {
        return Assert.Throws<MathParseException>(() => Map(latex));
    }

    private static (MathZone Zone, IReadOnlyList<LatexMappingWarning> Warnings) MapWithWarnings(string latex)
    {
        var mapper = new LatexStructureMapper(latex);
        MathZone zone = mapper.MapFormula(LatexParser.Parse(latex));
        return (zone, mapper.Warnings);
    }

    // ---- Delimiters ----

    [TestMethod]
    public void LeftRight_MapToAGrowingDelimiter()
    {
        Check(@"\left( x \right)", Delimiters("(", null, ")", R("x")));
        Check(@"\left[ a+b \right]", Delimiters("[", null, "]", R("a+b")));
        Check(@"\left\{ x \right\}", Delimiters("{", null, "}", R("x")));
        Check(@"\left\langle x \right\rangle", Delimiters("⟨", null, "⟩", R("x")));
        Check(@"\left\lfloor x \right\rfloor", Delimiters("⌊", null, "⌋", R("x")));
        Check(@"\left| x \right|", Delimiters("|", null, "|", R("x")));
        Check(@"\left\| x \right\|", Delimiters("‖", null, "‖", R("x")));
        Check(@"\left\uparrow x \right\Downarrow", Delimiters("↑", null, "⇓", R("x")));
        Check(@"\left( \right)", Delimiters("(", null, ")", string.Empty));
        Check(@"\left< x \right>", Delimiters("<", null, ">", R("x")));
        Check(@"\left/ x \right\backslash", Delimiters("/", null, "\\", R("x")));
    }

    [TestMethod]
    public void TheDot_MeansNoDelimiter()
    {
        Check(@"\left. x \right|", Delimiters(string.Empty, null, "|", R("x")));
        Check(@"\left\{ x \right.", Delimiters("{", null, string.Empty, R("x")));
        Check(@"\left. x \right.", Delimiters(string.Empty, null, string.Empty, R("x")));
    }

    [TestMethod]
    public void Middle_MakesTheSeparatorAndOneArgumentForEachPart()
    {
        // The vertical bar is the default separator and stays undeclared; any other one is declared.
        Check(@"\left( a \middle| b \right)", Delimiters("(", null, ")", R("a"), R("b")));
        Check(@"\left\langle a \middle\| b \middle\| c \right\rangle", Delimiters("⟨", "‖", "⟩", R("a"), R("b"), R("c")));
        Check(@"\left( a \middle/ b \right)", Delimiters("(", "/", ")", R("a"), R("b")));
        Check(@"\left( a \middle. b \right)", Delimiters("(", string.Empty, ")", R("a"), R("b")));
        Check(@"\left( \middle| \right)", Delimiters("(", null, ")", string.Empty, string.Empty));
    }

    [TestMethod]
    public void DifferentMiddles_KeepTheFirstWithAWarning()
    {
        const string Latex = @"\left( a \middle| b \middle/ c \right)";

        (MathZone zone, IReadOnlyList<LatexMappingWarning> warnings) = MapWithWarnings(Latex);

        Assert.AreEqual(Zone(Delimiters("(", null, ")", R("a"), R("b"), R("c"))), MathOmmlSketch.Write(zone));
        LatexMappingWarning warning = warnings.Single();
        Assert.AreEqual(Latex.IndexOf(@"\middle/", StringComparison.Ordinal) + @"\middle".Length, warning.Position);
        Assert.AreEqual(1, warning.Length);
    }

    [TestMethod]
    public void Delimiters_NestAndTakeScripts()
    {
        Check(
            @"\left( \left[ x \right] + 1 \right)",
            Delimiters("(", null, ")", Delimiters("[", null, "]", R("x")) + R("+1")));
        Check(@"\left( x \right)^2", Sup(Delimiters("(", null, ")", R("x")), R("2")));
        Check(@"a\left( x \right)b", R("a") + Delimiters("(", null, ")", R("x")) + R("b"));
    }

    [TestMethod]
    public void Delimiters_AreTheArgumentOfOperatorsAndFunctions()
    {
        Check(
            @"\sin\left( x \right)",
            Tag("m:func", Tag("m:fName", R("sin")) + Tag("m:e", Delimiters("(", null, ")", R("x")))));
        Check(
            @"\sum \left( x \right) = 1",
            Tag(
                "m:nary",
                Tag("m:naryPr", Value("m:chr", "∑") + Value("m:subHide", "1") + Value("m:supHide", "1"))
                + Tag("m:sub") + Tag("m:sup") + Tag("m:e", Delimiters("(", null, ")", R("x")))) + R("=1"));
    }

    [TestMethod]
    [DataRow(@"\left a x \right)", 6)]
    [DataRow(@"\left( x \right\alpha", 15)]
    [DataRow(@"\left( x \middle+ y \right)", 16)]
    [DataRow(@"\left\sum x \right)", 5)]
    public void ACharacterThatIsNoDelimiter_FailsWithPSA1901(string latex, int position)
    {
        MathParseException error = Fails(latex);

        Assert.AreEqual(LatexErrorCodes.Syntax, error.Code);
        Assert.AreEqual(position, error.Position);
        Assert.Contains("delimiter", error.Message);
    }

    [TestMethod]
    public void DelimitersAtTheNestingLimit_MapAndBeyondItFail()
    {
        MathZone zone = Map(Repeat(@"\left(", 64) + "x" + Repeat(@"\right)", 64));

        int depth = 0;
        MathNode node = zone.Nodes[0];
        while (node is MathDelimiter delimiter)
        {
            depth++;
            node = delimiter.Arguments[0].Nodes[0];
        }

        Assert.AreEqual(64, depth);
        Assert.AreEqual(LatexErrorCodes.Limit, Fails(Repeat(@"\left(", 65) + "x" + Repeat(@"\right)", 65)).Code);
    }

    // ---- Delimiter sizes ----

    [TestMethod]
    [DataRow("big")]
    [DataRow("Big")]
    [DataRow("bigg")]
    [DataRow("Bigg")]
    public void SizeCommands_KeepThePlainDelimiterWithAWarning(string size)
    {
        foreach (string suffix in new[] { string.Empty, "l", "r", "m" })
        {
            string latex = "\\" + size + suffix + "( x";

            (MathZone zone, IReadOnlyList<LatexMappingWarning> warnings) = MapWithWarnings(latex);

            Assert.AreEqual(Zone(R("(x")), MathOmmlSketch.Write(zone), latex);
            LatexMappingWarning warning = warnings.Single();
            Assert.AreEqual(0, warning.Position, latex);
            Assert.AreEqual(("\\" + size + suffix + "(").Length, warning.Length, latex);
            Assert.Contains("\\" + size + suffix, warning.Message, latex);
        }
    }

    [TestMethod]
    public void SizeCommands_TakeAnyDelimiter()
    {
        Check(@"\bigl\{ a \bigm| b \bigr\}", R("{a|b}"));
        Check(@"\Bigl\langle x \Bigr\rangle", R("⟨x⟩"));
        Check(@"\big. x", R("x"));
        Assert.AreEqual(LatexErrorCodes.Syntax, Fails(@"\big a").Code);
    }

    // ---- Accents and bars ----

    [TestMethod]
    [DataRow("hat", "̂")]
    [DataRow("widehat", "̂")]
    [DataRow("check", "̌")]
    [DataRow("widecheck", "̌")]
    [DataRow("tilde", "̃")]
    [DataRow("widetilde", "̃")]
    [DataRow("acute", "́")]
    [DataRow("grave", "̀")]
    [DataRow("dot", "̇")]
    [DataRow("ddot", "̈")]
    [DataRow("dddot", "⃛")]
    [DataRow("ddddot", "⃜")]
    [DataRow("breve", "̆")]
    [DataRow("bar", "̅")]
    [DataRow("vec", "⃗")]
    [DataRow("mathring", "̊")]
    [DataRow("overleftarrow", "⃖")]
    [DataRow("overrightarrow", "⃗")]
    [DataRow("overleftrightarrow", "⃡")]
    public void AccentCommands_MapToAnAccentWithTheCombiningCharacter(string command, string character)
    {
        Check("\\" + command + "{x}", Accent(character, R("x")));
        Check("\\" + command + "{xy}", Accent(character, R("xy")));
        Check("\\" + command + " x", Accent(character, R("x")));
    }

    [TestMethod]
    public void Accents_NestTakeScriptsAndSitInSequences()
    {
        Check(@"\hat{\vec{v}}", Accent("̂", Accent("⃗", R("v"))));
        Check(@"\hat{x}^2", Sup(Accent("̂", R("x")), R("2")));
        Check(@"a\bar{b}c", R("a") + Accent("̅", R("b")) + R("c"));
        Check(@"\hat{}", Accent("̂", string.Empty));
        Check(@"\hat{\frac{a}{b}}", Accent("̂", Tag("m:f", Tag("m:num", R("a")) + Tag("m:den", R("b")))));
    }

    [TestMethod]
    public void OverlineAndUnderline_MapToBars()
    {
        Check(@"\overline{x+y}", Bar(R("x+y"), "top"));
        Check(@"\underline{x}", Bar(R("x")));
        Check(@"\overline{\underline{x}}", Bar(Bar(R("x")), "top"));
        Check(@"\overline x^2", Sup(Bar(R("x"), "top"), R("2")));
    }

    // ---- Braces, brackets and parentheses ----

    [TestMethod]
    public void BraceCommands_MapToAGroupingCharacter()
    {
        Check(@"\overbrace{a}", Group("⏞", "top", R("a")));
        Check(@"\underbrace{a}", Group(null, null, R("a")));
        Check(@"\overbracket{a}", Group("⎴", "top", R("a")));
        Check(@"\underbracket{a}", Group("⎵", null, R("a")));
        Check(@"\overparen{a}", Group("⏜", "top", R("a")));
        Check(@"\underparen{a}", Group("⏝", null, R("a")));
        Check(@"\underbrace{a+b}", Group(null, null, R("a+b")));
    }

    [TestMethod]
    public void BraceCommands_TakeTheirLimitFromTheScripts()
    {
        Check(@"\overbrace{a}^{t}", LimitAbove(Group("⏞", "top", R("a")), R("t")));
        Check(@"\underbrace{a}_{t}", LimitBelow(Group(null, null, R("a")), R("t")));
        Check(@"\underbracket{a}_t", LimitBelow(Group("⎵", null, R("a")), R("t")));
        Check(@"\overparen{a}^2", LimitAbove(Group("⏜", "top", R("a")), R("2")));
        Check(@"x\underbrace{a}_{n}y", R("x") + LimitBelow(Group(null, null, R("a")), R("n")) + R("y"));
    }

    [TestMethod]
    public void BraceCommands_PutTheOtherScriptOnTheFarSide()
    {
        Check(@"\overbrace{a}_{s}", LimitBelow(Group("⏞", "top", R("a")), R("s")));
        Check(@"\underbrace{a}^{s}", LimitAbove(Group(null, null, R("a")), R("s")));
        Check(@"\overbrace{a}^{t}_{s}", LimitBelow(LimitAbove(Group("⏞", "top", R("a")), R("t")), R("s")));
        Check(@"\underbrace{a}_{t}^{s}", LimitAbove(LimitBelow(Group(null, null, R("a")), R("t")), R("s")));
        Check(@"\overbrace{a}'", LimitAbove(Group("⏞", "top", R("a")), R("′")));
    }

    [TestMethod]
    public void ALimitsModifierOnABrace_IsDroppedWithAWarning()
    {
        (MathZone zone, IReadOnlyList<LatexMappingWarning> warnings) = MapWithWarnings(@"\underbrace{a}\limits_{t}");

        Assert.AreEqual(Zone(LimitBelow(Group(null, null, R("a")), R("t"))), MathOmmlSketch.Write(zone));
        Assert.HasCount(1, warnings);
    }

    // ---- Stacked limits and extensible arrows ----

    [TestMethod]
    public void OversetStackrelAndUnderset_MapToLimits()
    {
        Check(@"\overset{t}{a}", LimitAbove(R("a"), R("t")));
        Check(@"\stackrel{t}{=}", LimitAbove(R("="), R("t")));
        Check(@"\underset{t}{a}", LimitBelow(R("a"), R("t")));
        Check(@"\overset{!}{=} b", LimitAbove(R("="), R("!")) + R("b"));
        Check(@"\overset{a}{\underset{b}{c}}", LimitAbove(LimitBelow(R("c"), R("b")), R("a")));
    }

    [TestMethod]
    public void ExtensibleArrows_MapToAnArrowGroupWithTheTextAboveAndBelow()
    {
        Check(@"\xrightarrow{t}", LimitAbove(Group("→", "top", string.Empty), R("t")));
        Check(@"\xleftarrow{t}", LimitAbove(Group("←", "top", string.Empty), R("t")));
        Check(@"\xrightarrow[b]{t}", LimitAbove(Group("→", "top", R("b")), R("t")));
        Check(@"\xleftarrow[b]{t}", LimitAbove(Group("←", "top", R("b")), R("t")));
        Check(@"\xrightarrow[b]{}", Group("→", "top", R("b")));
        Check(@"\xrightarrow[]{t}", LimitAbove(Group("→", "top", string.Empty), R("t")));
        Check(@"A\xrightarrow{f}B", R("A") + LimitAbove(Group("→", "top", string.Empty), R("f")) + R("B"));
    }

    // ---- Boxes, cancels and phantoms ----

    [TestMethod]
    public void Boxed_MapsToABorderBoxWithAllSides()
    {
        Check(@"\boxed{x+1}", Tag("m:borderBox", Tag("m:e", R("x+1"))));
        var box = (MathBorderBox)Map(@"\boxed{x}").Nodes[0];

        Assert.IsNull(box.HideTop);
        Assert.IsNull(box.HideBottom);
        Assert.IsNull(box.HideLeft);
        Assert.IsNull(box.HideRight);
        Assert.IsNull(box.StrikeBottomLeftToTopRight);
        Assert.IsNull(box.StrikeTopLeftToBottomRight);
    }

    [TestMethod]
    public void Fbox_MapsItsTextToNormalTextInABorderBox()
    {
        Check(@"\fbox{some text}", Tag("m:borderBox", Tag("m:e", Normal("some text"))));
        Check(@"\fbox{a $x^2$ b}", Tag("m:borderBox", Tag("m:e", Normal("a ") + Sup(R("x"), R("2")) + Normal(" b"))));
        Check(@"\fbox{}", Tag("m:borderBox", Tag("m:e")));
        Check(@"\fbox{a \textbf{b}}", Tag("m:borderBox", Tag("m:e", Normal("a ") + "<m:r><m:rPr><m:nor m:val=\"1\"/><m:sty m:val=\"b\"/></m:rPr><m:t>b</m:t></m:r>")));
    }

    [TestMethod]
    [DataRow("cancel", true, false)]
    [DataRow("bcancel", false, true)]
    [DataRow("xcancel", true, true)]
    public void Cancels_MapToABorderBoxWithoutSidesAndWithTheStrikes(string command, bool bottomLeftToTopRight, bool topLeftToBottomRight)
    {
        string latex = "\\" + command + "{x}";

        Check(latex, Tag("m:borderBox", Tag("m:e", R("x"))));
        var box = (MathBorderBox)Map(latex).Nodes[0];

        Assert.AreEqual(true, box.HideTop);
        Assert.AreEqual(true, box.HideBottom);
        Assert.AreEqual(true, box.HideLeft);
        Assert.AreEqual(true, box.HideRight);
        Assert.AreEqual(bottomLeftToTopRight ? true : null, box.StrikeBottomLeftToTopRight);
        Assert.AreEqual(topLeftToBottomRight ? true : null, box.StrikeTopLeftToBottomRight);
        Assert.IsNull(box.StrikeHorizontal);
        Assert.IsNull(box.StrikeVertical);
    }

    [TestMethod]
    [DataRow(@"\phantom{x}", false, null, null, null)]
    [DataRow(@"\hphantom{x}", false, null, true, true)]
    [DataRow(@"\vphantom{x}", false, true, null, null)]
    [DataRow(@"\smash{x}", null, null, true, true)]
    [DataRow(@"\smash[t]{x}", null, null, true, null)]
    [DataRow(@"\smash[b]{x}", null, null, null, true)]
    [DataRow(@"\smash[tb]{x}", null, null, true, true)]
    public void Phantoms_DeclareTheirFlags(string latex, bool? show, bool? zeroWidth, bool? zeroAscent, bool? zeroDescent)
    {
        Check(latex, Tag("m:phant", (show is null ? string.Empty : Tag("m:phantPr", Value("m:show", "0"))) + Tag("m:e", R("x"))));
        var phantom = (MathPhantom)Map(latex).Nodes[0];

        Assert.AreEqual(show, phantom.Show, latex);
        Assert.AreEqual(zeroWidth, phantom.ZeroWidth, latex);
        Assert.AreEqual(zeroAscent, phantom.ZeroAscent, latex);
        Assert.AreEqual(zeroDescent, phantom.ZeroDescent, latex);
        Assert.IsNull(phantom.Transparent, latex);
    }

    [TestMethod]
    public void Smash_WithAnUnknownOption_FailsWithPSA1901()
    {
        MathParseException error = Fails(@"\smash[x]{y}");

        Assert.AreEqual(LatexErrorCodes.Syntax, error.Code);
        Assert.AreEqual(7, error.Position);
    }

    [TestMethod]
    public void Decorations_NestInEachOther()
    {
        Check(
            @"\boxed{\hat{x}} + \phantom{\overline{y}}",
            Tag("m:borderBox", Tag("m:e", Accent("̂", R("x")))) + R("+")
            + Tag("m:phant", Tag("m:phantPr", Value("m:show", "0")) + Tag("m:e", Bar(R("y"), "top"))));
        Check(
            @"\left( \underbrace{a+b}_{n} \right)",
            Delimiters("(", null, ")", LimitBelow(Group(null, null, R("a+b")), R("n"))));
    }

    [TestMethod]
    public void NestingBeyondTheModelLimit_FailsWithPSA1906()
    {
        // An extensible arrow holds its lower text in a grouping character inside a limit: two levels of the model for one of the parser.
        string latex = Repeat(@"\xrightarrow[", 40) + "x" + Repeat("]{u}", 40);
        string prefix = @"\xrightarrow[";

        MathParseException error = Fails(latex);

        Assert.AreEqual(LatexErrorCodes.Limit, error.Code);
        Assert.AreEqual(0, error.Position % prefix.Length);
        Assert.Contains("Math.MaxNestingDepth", error.Message);
    }
}
