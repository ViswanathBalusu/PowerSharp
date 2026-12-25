// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Equations;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations.Latex;

/// <summary>
/// Tests of the run mapper of the LaTeX reader (T19.06.05, FR-MTH-115, FR-MTH-116, FR-MTH-117, FR-MTH-120, FR-MTH-121): font commands, text
/// commands, spacing commands, colours and Unicode input against OMML goldens written from the table of chapter 19 section 6.3 and the run
/// properties of ECMA-376-1 section 22.1.2 (<c>m:nor</c>, <c>m:scr</c>, <c>m:sty</c>). The colour values are those of the CSS Color Module.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-115")]
[Requirement("FR-MTH-116")]
[Requirement("FR-MTH-117")]
[Requirement("FR-MTH-120")]
[Requirement("FR-MTH-121")]
public sealed class LatexRunTests
{
    // ---- Helpers: the expected OMML is composed here from the schema, not taken from the mapper ----

    private static string R(string text)
    {
        return "<m:r><m:t>" + text + "</m:t></m:r>";
    }

    // A run with m:scr (when given) and m:sty, in the order of the schema.
    private static string Styled(string text, string style, string? script = null)
    {
        string properties = (script is null ? string.Empty : "<m:scr m:val=\"" + script + "\"/>") + "<m:sty m:val=\"" + style + "\"/>";
        return "<m:r><m:rPr>" + properties + "</m:rPr><m:t>" + text + "</m:t></m:r>";
    }

    private static string Normal(string text, string? style = null)
    {
        // The schema has no m:sty beside m:nor.
        string drawing = style switch
        {
            null => string.Empty,
            "b" => "<a:rPr b=\"1\"/>",
            "i" => "<a:rPr i=\"1\"/>",
            _ => "<a:rPr b=\"1\" i=\"1\"/>",
        };
        return "<m:r><m:rPr><m:nor m:val=\"1\"/></m:rPr>" + drawing + "<m:t>" + text + "</m:t></m:r>";
    }

    private static string Tag(string name, string content = "")
    {
        return content.Length == 0 ? "<" + name + "/>" : "<" + name + ">" + content + "</" + name + ">";
    }

    private static string Zone(string content = "")
    {
        return "<m:oMath>" + content + "</m:oMath>";
    }

    private static string Sup(string @base, string superscript)
    {
        return Tag("m:sSup", Tag("m:e", @base) + Tag("m:sup", superscript));
    }

    private static string Fraction(string numerator, string denominator)
    {
        return Tag("m:f", Tag("m:num", numerator) + Tag("m:den", denominator));
    }

    private static MathZone Map(string latex, bool allowUnknown = false)
    {
        return LatexStructureMapper.Map(LatexParser.Parse(latex, allowUnknown), latex);
    }

    private static void Check(string latex, string expectedContent)
    {
        Assert.AreEqual(Zone(expectedContent), MathOmmlSketch.Write(Map(latex)), latex);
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

    private static string Hex(Rgb24 color)
    {
        return color.R.ToString("X2", CultureInfo.InvariantCulture) + color.G.ToString("X2", CultureInfo.InvariantCulture) + color.B.ToString("X2", CultureInfo.InvariantCulture);
    }

    // The runs of a zone in document order, each as "text=RRGGBB" when a colour command gave it a fill and "text" otherwise.
    private static string Colours(string latex)
    {
        MathZone zone = Map(latex);
        var parts = new List<string>();
        var pending = new Stack<MathNode>(zone.Nodes.Reverse());
        var arguments = new List<MathArgument>();
        while (pending.Count > 0)
        {
            MathNode node = pending.Pop();
            if (node is MathRun run)
            {
                ColorSpec? fill = LatexRunMapper.FillOf(run);
                parts.Add(fill is null ? run.Text : run.Text + "=" + Hex(fill.Srgb));
                continue;
            }

            arguments.Clear();
            node.CollectArguments(arguments);
            for (int a = arguments.Count - 1; a >= 0; a--)
            {
                foreach (MathNode child in arguments[a].Nodes.Reverse())
                {
                    pending.Push(child);
                }
            }
        }

        return string.Join("|", parts);
    }

    // ---- Fonts (FR-MTH-115) ----

    [TestMethod]
    public void StyleFonts_SetTheStyleOfTheRun()
    {
        Check(@"\mathrm{x}", Styled("x", "p"));
        Check(@"\mathbf{x}", Styled("x", "b"));
        Check(@"\mathit{x}", Styled("x", "i"));
        Check(@"\boldsymbol{x}", Styled("x", "bi"));
        Check(@"\bm{x}", Styled("x", "bi"));
    }

    [TestMethod]
    public void AlphabetFonts_SetTheScriptAndAnUprightStyle()
    {
        Check(@"\mathsf{x}", Styled("x", "p", "sans-serif"));
        Check(@"\mathtt{x}", Styled("x", "p", "monospace"));
        Check(@"\mathcal{A}", Styled("A", "p", "script"));
        Check(@"\mathscr{A}", Styled("A", "p", "script"));
        Check(@"\mathfrak{g}", Styled("g", "p", "fraktur"));
        Check(@"\mathbb{R}", Styled("R", "p", "double-struck"));
    }

    [TestMethod]
    public void AFontCommand_StyleTheTextInsideAndLeavesTheTextAroundIt()
    {
        Check(@"a\mathbf{bc}d", R("a") + Styled("bc", "b") + R("d"));
        Check(@"\mathbf{x+1}", Styled("x+1", "b"));
        Check(@"\mathbf x y", Styled("x", "b") + R("y"));
        Check(@"\mathbf{\alpha\beta}", Styled("αβ", "b"));
        Check(@"\mathbf{}", string.Empty);
    }

    [TestMethod]
    public void AFontCommand_ReachesTheRunsInsideStructures()
    {
        Check(@"\mathbf{\frac{a}{b}}", Fraction(Styled("a", "b"), Styled("b", "b")));
        Check(@"\mathrm{x^2}", Sup(Styled("x", "p"), Styled("2", "p")));
        Check(@"\mathbb{\sqrt{x}}", Tag("m:rad", Tag("m:radPr", "<m:degHide m:val=\"1\"/>") + Tag("m:deg") + Tag("m:e", Styled("x", "p", "double-struck"))));
    }

    [TestMethod]
    public void TheInnermostFontCommand_Wins()
    {
        Check(@"\mathbf{a\mathit{b}c}", Styled("a", "b") + Styled("b", "i") + Styled("c", "b"));
        Check(@"\mathbb{\mathbf{R}}", Styled("R", "b"));
        Check(@"\mathbf{\mathbb{R}}", Styled("R", "p", "double-struck"));
        Check(@"\mathrm{\mathcal{L}x}", Styled("L", "p", "script") + Styled("x", "p"));
    }

    [TestMethod]
    public void AFontCommand_LeavesNormalTextInTheFontOfTheTextAround()
    {
        Check(@"\mathbf{\text{ab} c}", Normal("ab") + Styled("c", "b"));
        Check(@"\mathbf{x \textit{y}}", Styled("x", "b") + Normal("y", "i"));
    }

    // ---- Text (FR-MTH-116) ----

    [TestMethod]
    public void TextCommands_MakeNormalTextRuns()
    {
        Check(@"\text{some text}", Normal("some text"));
        Check(@"\textrm{some text}", Normal("some text"));
        Check(@"\mbox{some text}", Normal("some text"));
        Check(@"\textbf{bold}", Normal("bold", "b"));
        Check(@"\textit{slanted}", Normal("slanted", "i"));
        Check(@"\text{}", string.Empty);
        Check(@"\text x", Normal("x"));
    }

    [TestMethod]
    public void TextAmongMath_StaysInItsPlace()
    {
        Check(@"x \text{ and } y", R("x") + Normal(" and ") + R("y"));
        Check(@"x\quad\text{if}\quad y", R("x\u2003") + Normal("if") + R("\u2003y"));
    }

    [TestMethod]
    public void NestedTextCommands_CombineTheirStyles()
    {
        Check(@"\text{a \textbf{b} c}", Normal("a ") + Normal("b", "b") + Normal(" c"));
        Check(@"\textbf{a \textit{b} c}", Normal("a ", "b") + Normal("b", "bi") + Normal(" c", "b"));
        Check(@"\textit{\textbf{x}}", Normal("x", "bi"));
        Check(@"\text{\textrm{x} \mbox{y}}", Normal("x y"));
        Check(@"\textbf{\textrm{x}}", Normal("x", "b"));
    }

    [TestMethod]
    public void MathInText_IsMappedAsMath()
    {
        Check(@"\text{if $x^2$ then}", Normal("if ") + Sup(R("x"), R("2")) + Normal(" then"));
        Check(@"\textbf{a $\mathrm{d}x$}", Normal("a ", "b") + Styled("d", "p") + R("x"));
    }

    [TestMethod]
    public void TextEscapes_AreResolved()
    {
        Check(@"\text{50\% \& \{x\} \$ \# \_}", Normal("50% & {x} $ # _"));
        Check(@"\text{a\textbackslash b \textasciicircum \textasciitilde}", Normal("a\\b ^~"));
        Check("\\text{a   b\n c}", Normal("a b c"));
    }

    [TestMethod]
    public void TextKeepsUnicode()
    {
        Check(@"\text{café 日本 😀}", Normal("café 日本 😀"));
    }

    [TestMethod]
    public void AFboxTakesTheTextCommandsToo()
    {
        Check(@"\fbox{a \textbf{b}}", Tag("m:borderBox", Tag("m:e", Normal("a ") + Normal("b", "b"))));
        Check(@"\fbox{some text}", Tag("m:borderBox", Tag("m:e", Normal("some text"))));
    }

    [TestMethod]
    public void TextThatMathTextCannotHold_FailsAtItsPosition()
    {
        MathParseException error = Fails("\\text{a\uFFFFb}");
        Assert.AreEqual(LatexErrorCodes.Syntax, error.Code);
        Assert.AreEqual(6, error.Position);
    }

    // ---- Spacing (FR-MTH-117) ----

    [TestMethod]
    public void SpacingCommands_MapToUnicodeSpaces()
    {
        Check(@"a\,b", R("a\u2009b"));
        Check(@"a\:b", R("a\u205Fb"));
        Check(@"a\>b", R("a\u205Fb"));
        Check(@"a\;b", R("a\u2004b"));
        Check(@"a\quad b", R("a\u2003b"));
        Check(@"a\qquad b", R("a\u2003\u2003b"));
        Check("a~b", R("a\u00A0b"));
        Check(@"a\ b", R("a b"));
    }

    [TestMethod]
    public void SpacingCommands_StayInOneRunWithTheirNeighbours()
    {
        Check(@"a\,b\>c\qquad d", R("a\u2009b\u205Fc\u2003\u2003d"));
    }

    [TestMethod]
    public void TheNegativeThinSpace_IsDroppedWithAWarning()
    {
        (MathZone zone, IReadOnlyList<LatexMappingWarning> warnings) = MapWithWarnings(@"a\!b");
        Assert.AreEqual(Zone(R("ab")), MathOmmlSketch.Write(zone));
        Assert.HasCount(1, warnings);
        Assert.AreEqual(1, warnings[0].Position);
        Assert.AreEqual(2, warnings[0].Length);
        StringAssert.Contains(warnings[0].Message, "\\!");
    }

    // ---- Colour (FR-MTH-120) ----

    [TestMethod]
    public void TextColor_ColoursTheRunsOfItsArgument()
    {
        Assert.AreEqual("a|x=FF0000|b", Colours(@"a\textcolor{red}{x}b"));
        Assert.AreEqual("x=1A2B3C", Colours(@"\textcolor[HTML]{1a2B3c}{x}"));
        Assert.AreEqual("a=FF0000|b=FF0000", Colours(@"\textcolor{red}{\frac{a}{b}}"));
        Assert.AreEqual("hi=0000FF", Colours(@"\textcolor{blue}{\text{hi}}"));
    }

    [TestMethod]
    public void AColourNameIsACssNameInAnyCase()
    {
        Assert.AreEqual("x=008000", Colours(@"\textcolor{green}{x}"));
        Assert.AreEqual("x=00FF00", Colours(@"\textcolor{lime}{x}"));
        Assert.AreEqual("x=00008B", Colours(@"\textcolor{DarkBlue}{x}"));
        Assert.AreEqual("x=FFA500", Colours(@"\textcolor{ORANGE}{x}"));
        Assert.AreEqual("x=808080", Colours(@"\textcolor{gray}{x}"));
        Assert.AreEqual("x=808080", Colours(@"\textcolor{grey}{x}"));
        Assert.AreEqual("x=D3D3D3", Colours(@"\textcolor{lightgrey}{x}"));
        Assert.AreEqual("x=2F4F4F", Colours(@"\textcolor{ darkslategray }{x}"));
        Assert.AreEqual("x=000080", Colours(@"\textcolor{navy}{x}"));
    }

    [TestMethod]
    public void TheColorSwitch_ColoursTheRestOfItsGroup()
    {
        Assert.AreEqual("a|b=FF0000|c", Colours(@"a {\color{red} b} c"));
        Assert.AreEqual("a+b=0000FF", Colours(@"\color{blue} a + b"));
        Assert.AreEqual("a=FF0000|b=00FF00", Colours(@"\color{red} a \color{lime} b"));
        Assert.AreEqual("x=FF0000|y=FF0000", Colours(@"\color{red}{x^y}"));
        Assert.AreEqual("a|x=0000FF", Colours(@"a\color[HTML]{0000ff}x"));
    }

    [TestMethod]
    public void ARowOfColorSwitches_CostsWhatItsTextCosts()
    {
        // Each switch coloured the whole rest of the group again; found by the fuzz target "latex".
        static string Row(int count)
        {
            return string.Concat(Enumerable.Repeat(@"\color{red} a \color{lime} b ", count));
        }

        Assert.AreEqual(string.Join('|', Enumerable.Repeat("a=FF0000|b=00FF00", 60)), Colours(Row(60)));

        _ = MathConverter.ParseLatex(Row(6), false);
        long start = GC.GetAllocatedBytesForCurrentThread();
        _ = MathConverter.ParseLatex(Row(6), false);
        long few = GC.GetAllocatedBytesForCurrentThread() - start;
        start = GC.GetAllocatedBytesForCurrentThread();
        _ = MathConverter.ParseLatex(Row(60), false);
        long many = GC.GetAllocatedBytesForCurrentThread() - start;

        Assert.IsLessThan(few * 12, many);
    }

    [TestMethod]
    public void OperatorsInsideOperators_CostWhatTheirTextCosts()
    {
        // Every structure walked and counted all nodes it holds, once for each level; found by the fuzz target "latex".
        static long Allocated(int count)
        {
            string row = string.Concat(Enumerable.Repeat(@"\sum \mathbf{a}\mathbf{b}\mathbf{c}\mathbf{d}", count));
            _ = MathConverter.ParseLatex(row, false);
            long start = GC.GetAllocatedBytesForCurrentThread();
            _ = MathConverter.ParseLatex(row, false);
            return GC.GetAllocatedBytesForCurrentThread() - start;
        }

        Assert.IsLessThan(Allocated(6) * 12, Allocated(60));
    }

    [TestMethod]
    public void AColorSwitchInOperatorsInsideOperators_KeepsTheInnermostColour()
    {
        Assert.AreEqual("a|b=FF0000|c=FF0000|d=0000FF|e=0000FF", Colours(@"\sum a \color{red} b \sum c \color{blue} d \sum e"));
        Assert.AreEqual("a=FF0000|b=0000FF|c=FF0000", Colours(@"\color{red} a \sum {\color{blue} b} c"));
    }

    [TestMethod]
    public void TheInnermostColour_Wins()
    {
        Assert.AreEqual("a=FF0000|b=0000FF|c=FF0000", Colours(@"\textcolor{red}{a \textcolor{blue}{b} c}"));
        Assert.AreEqual("a=FF0000|b=0000FF|c=FF0000", Colours(@"\textcolor{red}{a {\color{blue} b} c}"));
    }

    [TestMethod]
    public void AColouredRun_IsNeverMergedIntoThePlainTextAroundIt()
    {
        MathZone zone = Map(@"xy\textcolor{red}{z}uv");
        Assert.AreEqual(3, zone.Nodes.Count);
        Assert.AreEqual("xy", ((MathRun)zone.Nodes[0]).Text);
        Assert.AreEqual("z", ((MathRun)zone.Nodes[1]).Text);
        Assert.AreEqual("uv", ((MathRun)zone.Nodes[2]).Text);
        Assert.IsNull(LatexRunMapper.FillOf((MathRun)zone.Nodes[0]));
        Assert.AreEqual(new Rgb24(255, 0, 0), LatexRunMapper.FillOf((MathRun)zone.Nodes[1])?.Srgb);
        Assert.IsNull(LatexRunMapper.FillOf((MathRun)zone.Nodes[2]));
    }

    [TestMethod]
    public void AColour_IsTheSolidFillOfTheRun_WithoutAWarning()
    {
        (MathZone zone, IReadOnlyList<LatexMappingWarning> warnings) = MapWithWarnings(@"\textcolor{red}{x}");

        Assert.HasCount(0, warnings);
        RunProperties? properties = ((MathRun)zone.Nodes[0]).DrawingProperties;
        Assert.IsNotNull(properties);
        Assert.AreEqual(new Rgb24(255, 0, 0), ((SolidFill)properties.Fill!).Color.Srgb);
    }

    [TestMethod]
    public void AColourSwitchWithNothingToColour_IsDroppedWithAWarning()
    {
        (MathZone zone, IReadOnlyList<LatexMappingWarning> warnings) = MapWithWarnings(@"\color{red}^2");
        Assert.HasCount(1, zone.Nodes);
        Assert.HasCount(1, warnings);
        StringAssert.Contains(warnings[0].Message, "\\color");
    }

    [TestMethod]
    public void AColourThatIsNotKnown_FailsAtTheColour()
    {
        MathParseException unknown = Fails(@"\textcolor{nosuchcolour}{x}");
        Assert.AreEqual(LatexErrorCodes.Syntax, unknown.Code);
        Assert.AreEqual(11, unknown.Position);

        Assert.AreEqual(LatexErrorCodes.Syntax, Fails(@"\color{}").Code);
        Assert.AreEqual(LatexErrorCodes.Syntax, Fails(@"\textcolor[HTML]{12345}{x}").Code);
        Assert.AreEqual(LatexErrorCodes.Syntax, Fails(@"\textcolor[HTML]{GG0000}{x}").Code);
        Assert.AreEqual(LatexErrorCodes.Syntax, Fails(@"\textcolor[HTML]{#FF0000}{x}").Code);
        Assert.AreEqual(LatexErrorCodes.Syntax, Fails(@"\textcolor{rebeccapurple}{x}").Code);
    }

    [TestMethod]
    public void AColourModelThatIsNotSupported_FailsWithPsa1902()
    {
        MathParseException error = Fails(@"\textcolor[rgb]{1,0,0}{x}");
        Assert.AreEqual(LatexErrorCodes.Unsupported, error.Code);
        Assert.AreEqual(11, error.Position);
        Assert.AreEqual(LatexErrorCodes.Unsupported, Fails(@"\color[gray]{0.5} x").Code);
    }

    // ---- Unicode input (FR-MTH-121) ----

    [TestMethod]
    public void UnicodeCharacters_PassThroughAsRuns()
    {
        Check("α+β", R("α+β"));
        Check("x²≤∞", R("x²≤∞"));
        Check("日本語", R("日本語"));
        Check("e\u0301", R("e\u0301"));
        Check("a\u00A0b", R("a\u00A0b"));
        Check("∑ x", R("∑x"));
    }

    [TestMethod]
    public void CharactersOutsideTheBasicPlane_StayWhole()
    {
        string mathItalicX = char.ConvertFromUtf32(0x1D465);
        Check(mathItalicX + "+" + mathItalicX, R(mathItalicX + "+" + mathItalicX));
        Check("😀", R("😀"));
        Check("x^😀", Sup(R("x"), R("😀")));
        Check("\\mathbf{" + mathItalicX + "}", Styled(mathItalicX, "b"));
    }

    [TestMethod]
    public void UnicodeInput_AgreesWithTheCommandForTheSameCharacter()
    {
        Assert.AreEqual(MathOmmlSketch.Write(Map(@"\alpha\leq\infty")), MathOmmlSketch.Write(Map("α≤∞")));
        Assert.AreEqual(MathOmmlSketch.Write(Map(@"\mathbf{\alpha}")), MathOmmlSketch.Write(Map(@"\mathbf{α}")));
    }

    [TestMethod]
    public void AnUnpairedSurrogate_FailsAtItsPosition()
    {
        MathParseException error = Assert.Throws<MathParseException>(() => LatexParser.Parse("a\uD800b"));
        Assert.AreEqual(LatexErrorCodes.Syntax, error.Code);
        Assert.AreEqual(1, error.Position);
    }

    [TestMethod]
    public void ANonCharacterInTheInput_FailsAtItsPosition()
    {
        MathParseException error = Fails("a\uFFFEb");
        Assert.AreEqual(LatexErrorCodes.Syntax, error.Code);
        Assert.AreEqual(1, error.Position);
    }

    [TestMethod]
    public void ManyCommandsInARow_Map()
    {
        var latex = new StringBuilder();
        for (int i = 0; i < 1200; i++)
        {
            latex.Append(@"\mathbf{a}\textcolor{red}{b}\text{c}\,");
        }

        MathZone zone = Map(latex.ToString());
        Assert.IsGreaterThan(0, zone.Nodes.Count);
    }

    [TestMethod]
    public void AChainOfColourSwitches_IsBoundedByTheNestingLimit()
    {
        Assert.AreEqual("x=FF0000", Colours(string.Concat(Enumerable.Repeat(@"\color{red}", 100)) + "x"));
        MathParseException error = Fails(string.Concat(Enumerable.Repeat(@"\color{red}", 200)) + "x");
        Assert.AreEqual(LatexErrorCodes.Limit, error.Code);
    }
}
