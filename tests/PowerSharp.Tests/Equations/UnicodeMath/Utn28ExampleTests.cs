// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations.UnicodeMath;

/// <summary>
/// The examples of Unicode Technical Note #28 (UnicodeMath, version 3.3, "Unicode Nearly Plain Text Encoding of Mathematics") built as math
/// trees, the way an OMML document declares them, and exported to their linear text (T19.11.03, TR-MTH-006, chapter 19 section 6.5.3).
/// </summary>
/// <remarks>
/// <para>
/// Each example names the section of the note it comes from (the note has no numbered examples). The note shows the <em>input</em> form
/// that a person types; the writer produces the canonical form of the model. Both read back to the same tree, and the differences are the
/// ones the writer documents: parentheses that make a grouping explicit (the reader removes the outermost pair of an operand), the
/// invisible brackets U+3016 and U+3017 where parentheses would stay, a space where an operand would join its neighbour, and no spaces
/// around operators. Where the two agree character for character the example says so with <see cref="Example.Published"/>; where they
/// differ the expected text is written out from the rules of the note and <see cref="Example.Published"/> holds the text of the note.
/// </para>
/// <para>
/// The expected strings are derived by hand from the rules of the note and the grammar of its appendix, not copied from the output of the
/// writer. The import direction of TR-MTH-006 waits for FR-MTH-161 (the reader), which this task does not have.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-MTH-006")]
[Requirement("FR-MTH-160")]
public sealed class Utn28ExampleTests
{
    private const string Apply = "\u2061";
    private const string Naryand = "\u2592";
    private const string Open = "\u3016";
    private const string Close = "\u3017";
    private const string Minus = "\u2212";
    private const string Pi = "\u03C0";

    private static readonly IReadOnlyDictionary<string, Example> s_examples = BuildExamples();

    /// <summary>The identifiers of the examples, for the data-driven test.</summary>
    public static IEnumerable<object[]> ExampleIds()
    {
        foreach (string id in s_examples.Keys)
        {
            yield return [id];
        }
    }

    [TestMethod]
    [DynamicData(nameof(ExampleIds))]
    public void Example_ExportsToItsLinearText(string id)
    {
        Example example = s_examples[id];
        string text = UnicodeMathWriter.Write(example.Build(), out int dropped);
        Assert.AreEqual(example.Expected, text, id);
        Assert.AreEqual(0, dropped, id);
    }

    [TestMethod]
    [DynamicData(nameof(ExampleIds))]
    [Requirement("FR-MTH-161")]
    public void Example_ReadsBackToTheSameLinearText(string id)
    {
        Example example = s_examples[id];

        MathContent read = MathConverter.ParseUnicodeMath(example.Expected, display: false);

        Assert.AreEqual(example.Expected, UnicodeMathWriter.Write(read), id);
    }

    [TestMethod]
    public void Examples_WhereTheNoteAndTheModelAgree_ExportToTheTextOfTheNote()
    {
        int agreeing = 0;
        foreach ((string id, Example example) in s_examples)
        {
            if (example.Published is null)
            {
                continue;
            }

            agreeing++;
            Assert.AreEqual(example.Published, UnicodeMathWriter.Write(example.Build()), id);
        }

        Assert.IsGreaterThanOrEqualTo(40, agreeing);
    }
    [TestMethod]
    public void Examples_AreWrittenTheSameAgainAndFromAClone()
    {
        foreach ((string id, Example example) in s_examples)
        {
            MathContent content = example.Build();
            string first = UnicodeMathWriter.Write(content);
            Assert.AreEqual(first, UnicodeMathWriter.Write(content), id);
            Assert.AreEqual(first, UnicodeMathWriter.Write(content.Clone()), id);
        }
    }

    [TestMethod]
    public void Examples_CoverEverySectionOfTheNoteThatDefinesAStructure()
    {
        // The sections of UTN #28 that define a linear form of the model: fractions, scripts, delimiters, prescripts and limits, n-ary
        // operators, functions, radicals, enclosures, stretchy characters, matrices, accents, ordinary text, phantoms and equation arrays.
        string[] sections = ["2.1", "2.2", "3.1", "3.3", "3.4", "3.5", "3.6", "3.7", "3.8", "3.9", "3.10", "3.15", "3.17", "3.19", "3.22", "3.23", "5.6"];
        foreach (string section in sections)
        {
            Assert.IsTrue(s_examples.Values.Any(e => e.Section == section), "No example for section " + section + ".");
        }

        Assert.IsGreaterThanOrEqualTo(60, s_examples.Count);
    }

    // ---- Builders ----

    private static MathRun Run(string text)
    {
        return new MathRun(text);
    }

    private static MathRun Plain(string text)
    {
        var run = new MathRun(text);
        run.Properties.NormalText = true;
        return run;
    }

    private static MathRun Aligned(string text)
    {
        var run = new MathRun(text);
        run.Properties.AlignmentPoint = true;
        return run;
    }

    private static MathZone Z(params MathNode[] nodes)
    {
        return MathBuilder.Zone(nodes);
    }

    private static MathDelimiter Paren(MathSpec content)
    {
        return MathBuilder.Delimited("(", ")", content);
    }

    private static MathAccent Hat(MathSpec @base, string mark)
    {
        return MathBuilder.Accent(@base, mark);
    }

    private static MathPhantom Smash(MathNode content, bool width, bool ascent, bool descent)
    {
        // The three flags are the "zero" ones of the phantom: the shape that is kept is the one that is not zeroed.
        var phantom = new MathPhantom { Show = true, ZeroWidth = width, ZeroAscent = ascent, ZeroDescent = descent };
        phantom.Base.Add(content);
        return phantom;
    }
    private static MathEquationArray Rows(params MathNode[][] rows)
    {
        var array = new MathEquationArray();
        for (int i = 0; i < rows.Length; i++)
        {
            MathArgument row = i == 0 ? array.Rows[0] : array.InsertRow(i);
            foreach (MathNode node in rows[i])
            {
                row.Add(node);
            }
        }

        return array;
    }

    private static MathMatrix Grid(string[][] cells)
    {
        int columns = cells.Max(r => r.Length);
        var matrix = new MathMatrix(cells.Length, columns);
        for (int r = 0; r < cells.Length; r++)
        {
            for (int c = 0; c < cells[r].Length; c++)
            {
                if (cells[r][c].Length > 0)
                {
                    matrix[r, c].Add(Run(cells[r][c]));
                }
            }
        }

        return matrix;
    }

    private static MathDelimiter Bracket(string open, string close, MathNode content)
    {
        return MathBuilder.Delimited(open, close, content);
    }

    private static MathGroupCharacter Group(MathNode content, string character, MathVerticalPosition position)
    {
        var group = new MathGroupCharacter { Character = character, Position = position };
        group.Base.Add(content);
        return group;
    }
    // ---- The examples ----

    private sealed record Example(string Section, Func<MathContent> Build, string Expected, string? Published);

    private static Dictionary<string, Example> BuildExamples()
    {
        var all = new Dictionary<string, Example>(StringComparer.Ordinal);

        // Add(id, section, tree, expected, published): published is the text of the note when the writer gives exactly that text.
        void Add(string id, string section, Func<MathNode[]> nodes, string expected, string? published = null)
        {
            all.Add(id, new Example(section, () => MathBuilder.Zone(nodes()), expected, published));
        }

        // 2.1 Fractions.
        Add("2.1 abc/d", "2.1", () => [MathBuilder.Fraction("abc", "d")], "abc/d", "abc/d");
        Add("2.1 (a+c)/d", "2.1", () => [MathBuilder.Fraction("a+c", "d")], "(a+c)/d", "(a+c)/d");
        Add("2.1 ((a+c))/d", "2.1", () => [MathBuilder.Fraction(Paren("a+c"), "d")], "((a+c))/d", "((a+c))/d");
        Add("2.1 stacked", "2.1", () => [MathBuilder.Fraction("a", "b+c")], "a/(b+c)", "a/(b+c)");
        Add("2.1 skewed", "2.1", () => [MathBuilder.Fraction("a", "b+c", MathFractionKind.Skewed)], "a\u2044(b+c)", "a\u2044(b+c)");
        Add("2.1 linear", "2.1", () => [MathBuilder.Fraction("a", "b+c", MathFractionKind.Linear)], "a\u2215" + Open + "b+c" + Close);
        Add(
            "2.1 linear keeps the parentheses",
            "2.1",
            () => [MathBuilder.Fraction(Paren(MathBuilder.Fraction("a", "b+c")), Paren("d+e"), MathFractionKind.Linear)],
            "(a/(b+c))\u2215(d+e)",
            "(a/(b+c))\u2215(d+e)");
        Add("2.1 stack", "2.1", () => [MathBuilder.Fraction("n", "k", MathFractionKind.NoBar)], "n\u00A6k", "n\u00A6k");
        Add("2.1 1/3.1416", "2.1", () => [MathBuilder.Fraction("1", "3.1416")], "1/3.1416", "1/3.1416");
        Add(
            "2.1 1+a/b/c/d",
            "2.1",
            () => [Run("1+"), MathBuilder.Fraction(MathBuilder.Fraction(MathBuilder.Fraction("a", "b"), "c"), "d")],
            "1+((a/b)/c)/d");

        // 2.2 Subscripts and superscripts.
        Add("2.2 a^b", "2.2", () => [MathBuilder.Sup("a", "b")], "a^b", "a^b");
        Add("2.2 delta_mu+nu", "2.2", () => [MathBuilder.Sub("\u03B4", "\u03BC+\u03BD")], "\u03B4_(\u03BC+\u03BD)", "\u03B4_(\u03BC+\u03BD)");
        Add("2.2 delta_munu", "2.2", () => [MathBuilder.Sub("\u03B4", "\u03BC\u03BD")], "\u03B4_\u03BC\u03BD", "\u03B4_\u03BC\u03BD");
        Add("2.2 a_b_c", "2.2", () => [MathBuilder.Sub("a", MathBuilder.Sub("b", "c"))], "a_(b_c)");
        Add("2.2 a^b^c", "2.2", () => [MathBuilder.Sup("a", MathBuilder.Sup("b", "c"))], "a^(b^c)");
        Add("2.2 a^(b_c)", "2.2", () => [MathBuilder.Sup("a", MathBuilder.Sub("b", "c"))], "a^(b_c)", "a^(b_c)");
        Add("2.2 a_c^b", "2.2", () => [MathBuilder.SubSup("a", "c", "b")], "a_c^b", "a_c^b");
        Add("2.2 sin^2", "2.2", () => [MathBuilder.Sup("sin", "2"), Run("x")], "sin^2 x");
        Add(
            "2.2 W compound scripts",
            "2.2",
            () => [MathBuilder.SubSup("W", "\u03B41\u03C11\u03C32", "3\u03B2")],
            "W_\u03B41\u03C11\u03C32^3\u03B2");
        Add(
            "2.2 alpha/beta ratio",
            "2.2",
            () =>
            [
                MathBuilder.Fraction(
                    MathBuilder.SubSup("\u03B1", "2", "3"),
                    Z(MathBuilder.SubSup("\u03B2", "2", "3"), Run("+"), MathBuilder.SubSup("\u03B3", "2", "3"))),
            ],
            "\u03B1_2^3/(\u03B2_2^3+\u03B3_2^3)");
        Add("2.2 Fortran-style a_ij", "2.2", () => [MathBuilder.Sub("a", "ij")], "a_ij", "a_ij");
        Add(
            "2.2 longer equation",
            "2.2",
            () =>
            [
                MathBuilder.SubSup("W", "\u03B41\u03C11\u03C32", "3\u03B2"),
                Run("="),
                MathBuilder.SubSup("U", "\u03B41\u03C11", "3\u03B2"),
                Run("+"),
                MathBuilder.Fraction("1", Z(Run("8"), MathBuilder.Sup(Pi, "2"))),
                MathBuilder.Integral(
                    "\u03B11",
                    "\u03B12",
                    Z(
                        Run("d"),
                        MathBuilder.SubSup("\u03B1", "2", "\u2032"),
                        MathBuilder.Delimited(
                            "[",
                            "]",
                            MathBuilder.Fraction(
                                Z(
                                    MathBuilder.SubSup("U", "\u03B41\u03C11", "2\u03B2"),
                                    Run(Minus),
                                    MathBuilder.SubSup("\u03B1", "2", "\u2032"),
                                    MathBuilder.SubSup("U", "\u03C11\u03C32", "1\u03B2")),
                                MathBuilder.SubSup("U", "\u03C11\u03C32", "0\u03B2"))))),
            ],
            "W_\u03B41\u03C11\u03C32^3\u03B2=U_\u03B41\u03C11^3\u03B2+1/(8\u03C0^2) \u222B_\u03B11^\u03B12" + Naryand + Open + "d\u03B1_2^(\u2032) [(U_\u03B41\u03C11^2\u03B2" + Minus + "\u03B1_2^(\u2032) U_\u03C11\u03C32^1\u03B2)/U_\u03C11\u03C32^0\u03B2]" + Close);
        // 3.1 Delimiters.
        Add("3.1 (a+b)", "3.1", () => [Paren("a+b")], "(a+b)", "(a+b)");
        Add("3.1 ]a+b[", "3.1", () => [MathBuilder.Delimited("]", "[", "a+b")], "\u251C]a+b\u2524[", "\u251C]a+b\u2524[");
        Add(
            "3.1 |x| = cases",
            "3.1",
            () =>
            [
                MathBuilder.Delimited("|", "|", "x"),
                Run("="),
                MathBuilder.Delimited(
                    "{",
                    string.Empty,
                    Rows(
                        [Aligned("x"), Plain(" if "), Run("x\u22650")],
                        [Run(Minus), Aligned("x"), Plain(" if "), Run("x<0")])),
            ],
            "|x|={\u2588(&x\" if \"x\u22650@" + Minus + "&x\" if \"x<0)\u2524",
            "|x|={\u2588(&x\" if \"x\u22650@" + Minus + "&x\" if \"x<0)\u2524");
        Add(
            "3.1 nested absolute values",
            "3.1",
            () => [MathBuilder.Delimited("|", "|", Z(MathBuilder.Delimited("|", "|", "x"), Run(Minus), MathBuilder.Delimited("|", "|", "y")))],
            "|(|x|" + Minus + "|y|)|",
            "|(|x|" + Minus + "|y|)|");
        Add(
            "3.1 vertical bar separator",
            "3.1",
            () => [MathBuilder.Delimited("(", ")", "a", "b")],
            "(a\u2502b)",
            "(a\u2502b)");
        Add(
            "3.1 set builder with mid",
            "3.1",
            () =>
            {
                MathDelimiter set = MathBuilder.Delimited("{", "}", "x", Z(Run("f"), Paren("x"), Run("=0")));
                set.SeparatorCharacter = "\u2223";
                return [set];
            },
            "{x\u2223f(x)=0}",
            "{x\u2223f(x)=0}");
        Add("3.1 norm", "3.1", () => [MathBuilder.Delimited("\u2016", "\u2016", "x")], "\u2016x\u2016", "\u2016x\u2016");

        // 3.3 Prescripts and above/below scripts.
        Add("3.3 (_c^b)a", "3.3", () => [MathBuilder.PreSubSup("a", "c", "b")], "(_c^b)a", "(_c^b)a");
        Add(
            "3.3 1F1",
            "3.3",
            () =>
            {
                MathPreSubSuperscript pre = MathBuilder.PreSubSup("F", "1", string.Empty);
                return [pre];
            },
            "(_1^)F",
            "(_1^)F");
        Add(
            "3.3 limit below",
            "3.3",
            () =>
            [
                MathBuilder.Function(MathBuilder.Below("lim", "n\u2192\u221E"), MathBuilder.Sub("a", "n")),
            ],
            "lim\u252C(n\u2192\u221E)" + Apply + "a_n");
        Add(
            "3.3 above script",
            "3.3",
            () => [MathBuilder.Above("x", "a")],
            "x\u2534a",
            "x\u2534a");

        // 3.4 n-ary operators.
        Add(
            "3.4 integral of a fraction",
            "3.4",
            () =>
            [
                MathBuilder.Integral(
                    "0",
                    "a",
                    MathBuilder.Fraction("x\u2146x", Z(MathBuilder.Sup("x", "2"), Run("+"), MathBuilder.Sup("a", "2")))),
            ],
            "\u222B_0^a" + Naryand + Open + "x\u2146x/(x^2+a^2)" + Close);
        Add(
            "3.4 binomial theorem",
            "3.4",
            () =>
            [
                MathBuilder.Sup(Paren("a+b"), "n"),
                Run("="),
                MathBuilder.Nary(
                    "\u2211",
                    "k=0",
                    "n",
                    Z(Paren(MathBuilder.Fraction("n", "k", MathFractionKind.NoBar)), MathBuilder.Sup("a", "k"), MathBuilder.Sup("b", "n-k"))),
            ],
            "(a+b)^n=\u2211_(k=0)^n" + Naryand + Open + "(n\u00A6k)a^k b^(n-k)" + Close);
        Add(
            "3.4 summation without limits",
            "3.4",
            () => [MathBuilder.Nary("\u2211", null, null, "x")],
            "\u2211" + Naryand + "x");
        Add(
            "3.4 product with a lower limit",
            "3.4",
            () => [MathBuilder.Nary("\u220F", "i", null, "x")],
            "\u220F_i" + Naryand + "x");
        Add(
            "3.4 limits above and below",
            "3.4",
            () => [MathBuilder.Integral("0", "a", "x", MathLimitLocation.UnderOver)],
            "\u222B1_0^a" + Naryand + "x");
        Add(
            "3.4 limits as scripts",
            "3.4",
            () => [MathBuilder.Nary("\u2211", "k=0", "n", "x", MathLimitLocation.SubSuperscript)],
            "\u22112_(k=0)^n" + Naryand + "x");

        // 3.5 Mathematical functions.
        Add("3.5 sin x", "3.5", () => [MathBuilder.Function("sin", "x")], "sin" + Apply + "x", "sin" + Apply + "x");
        Add(
            "3.5 sin^2 x",
            "3.5",
            () => [MathBuilder.Function(MathBuilder.Sup("sin", "2"), "x")],
            "sin^2" + Apply + "x",
            "sin^2" + Apply + "x");
        Add(
            "3.5 sin 2x = 2 sin x cos x",
            "3.5",
            () =>
            [
                MathBuilder.Function("sin", "2x"),
                Run("="),
                Run("2"),
                MathBuilder.Function("sin", "x"),
                MathBuilder.Function("cos", "x"),
            ],
            "sin" + Apply + "2x=2 sin" + Apply + "x cos" + Apply + "x");
        Add(
            "3.5 sin(x) times b",
            "3.5",
            () => [MathBuilder.Function("sin", Paren("x")), Run("b")],
            "sin" + Apply + "(x) b");
        Add(
            "3.5 sin(w-w0)t keeps t in the argument",
            "3.5",
            () =>
            [
                MathBuilder.Function(
                    "sin",
                    Z(Paren(Z(Run("\u03C9" + Minus), MathBuilder.Sub("\u03C9", "0"))), Run("t"))),
            ],
            "sin" + Apply + Open + "(\u03C9" + Minus + "\u03C9_0)t" + Close);
        Add(
            "3.5 lim sup with a no-break space",
            "3.5",
            () => [MathBuilder.Function("lim sup", "x")],
            "lim\u00A0sup" + Apply + "x");

        // 3.6 Radicals.
        Add("3.6 sqrt abc", "3.6", () => [MathBuilder.Sqrt("abc")], "\u221Aabc", "\u221Aabc");
        Add("3.6 sqrt(a+b)", "3.6", () => [MathBuilder.Sqrt("a+b")], "\u221A(a+b)", "\u221A(a+b)");
        Add("3.6 cbrt(c+d)", "3.6", () => [MathBuilder.Root("3", "c+d")], "\u221B(c+d)", "\u221B(c+d)");
        Add("3.6 qdrt x", "3.6", () => [MathBuilder.Root("4", "x")], "\u221Cx", "\u221Cx");
        Add("3.6 nth root", "3.6", () => [MathBuilder.Root("n", "a+b")], "\u221A(n&a+b)", "\u221A(n&a+b)");
        Add("3.6 root n+1 of (b+c)", "3.6", () => [MathBuilder.Root("n+1", "b+c")], "\u221A(n+1&b+c)", "\u221A(n+1&b+c)");

        // 3.7 Enclosures.
        Add(
            "3.7 rectangle E=mc^2",
            "3.7",
            () => [MathBuilder.Boxed(Z(Run("E=m"), MathBuilder.Sup("c", "2")))],
            "\u25AD(E=m c^2)");
        Add("3.7 overbar", "3.7", () => [MathBuilder.Overbar("x")], "\u00AFx", "\u00AFx");
        Add("3.7 underbar", "3.7", () => [MathBuilder.Underbar("a+b")], "\u2581(a+b)", "\u2581(a+b)");
        Add(
            "3.7 box",
            "3.7",
            () => [MathBuilder.Box("a+b")],
            "\u25A1(a+b)",
            "\u25A1(a+b)");

        // 3.8 Stretchy characters.
        Add(
            "3.8 overbrace with a label",
            "3.8",
            () =>
            [
                MathBuilder.Above(
                    Group(Run("x+\u22EF+x"), "\u23DE", MathVerticalPosition.Top),
                    Z(Run("k"), Plain("times"))),
            ],
            "\u23DE(x+\u22EF+x)\u2534(k\"times\")");
        Add(
            "3.8 underbrace with a label",
            "3.8",
            () => [MathBuilder.Below(Group(Run("x+y+z"), "\u23DF", MathVerticalPosition.Bottom), ">0")],
            "\u23DF(x+y+z)\u252C(>0)");
        Add(
            "3.8 arrow above a+b",
            "3.8",
            () => [Group(Run("a+b"), "\u2192", MathVerticalPosition.Top)],
            Open + "a+b" + Close + "\u2534\u2192");
        Add(
            "3.8 arrow below a+b",
            "3.8",
            () => [Group(Run("a+b"), "\u2192", MathVerticalPosition.Bottom)],
            Open + "a+b" + Close + "\u252C\u2192");
        Add(
            "3.8 a+b above an arrow",
            "3.8",
            () => [MathBuilder.Above("\u2192", "a+b")],
            Open + "\u2192" + Close + "\u2534(a+b)");
        Add(
            "3.8 a+b below an arrow",
            "3.8",
            () => [MathBuilder.Below("\u2192", "a+b")],
            Open + "\u2192" + Close + "\u252C(a+b)");
        // 3.9 Matrices.
        string[][] abcd = [["a", "b"], ["c", "d"]];
        Add("3.9 matrix", "3.9", () => [Grid(abcd)], "\u25A0(a&b@c&d)", "\u25A0(a&b@c&d)");
        Add("3.9 pmatrix", "3.9", () => [Bracket("(", ")", Grid(abcd))], "(\u25A0(a&b@c&d))", "(\u25A0(a&b@c&d))");
        Add("3.9 bmatrix", "3.9", () => [Bracket("[", "]", Grid(abcd))], "[\u25A0(a&b@c&d)]");
        Add("3.9 vmatrix", "3.9", () => [Bracket("|", "|", Grid(abcd))], "|\u25A0(a&b@c&d)|");
        Add("3.9 Bmatrix", "3.9", () => [Bracket("{", "}", Grid(abcd))], "{\u25A0(a&b@c&d)}");
        Add("3.9 Vmatrix", "3.9", () => [Bracket("\u2016", "\u2016", Grid(abcd))], "\u2016\u25A0(a&b@c&d)\u2016");
        Add(
            "3.9 3x3 identity in parentheses",
            "3.9",
            () => [Bracket("(", ")", Grid([["1", "0", "0"], ["0", "1", "0"], ["0", "0", "1"]]))],
            "(\u25A0(1&0&0@0&1&0@0&0&1))",
            "(\u25A0(1&0&0@0&1&0@0&0&1))");

        // 3.10 Accents.
        Add("3.10 primed a", "3.10", () => [MathBuilder.Sup("a", "\u2032")], "a\u2032", "a\u2032");
        string[] marks = ["\u0302", "\u030C", "\u0303", "\u0301", "\u0300", "\u0307", "\u0308", "\u20DB", "\u0304", "\u20D7"];
        string[] names = ["hat", "check", "tilde", "acute", "grave", "dot", "ddot", "dddot", "bar", "vec"];
        for (int i = 0; i < marks.Length; i++)
        {
            string mark = marks[i];
            Add("3.10 \\" + names[i], "3.10", () => [Hat("a", mark)], "a" + mark, "a" + mark);
        }

        Add("3.10 hat over a sum", "3.10", () => [Hat("a+b", "\u0302")], "(a+b)\u0302", "(a+b)\u0302");

        // 3.15 Ordinary text inside math zones.
        Add(
            "3.15 rate = distance/time",
            "3.15",
            () => [Plain("rate"), Run("="), MathBuilder.Fraction(Plain("distance"), Plain("time"))],
            "\"rate\"=\"distance\"/\"time\"",
            "\"rate\"=\"distance\"/\"time\"");
        Add("3.15 c.c.", "3.15", () => [Run("+"), Plain("c.c.")], "+\"c.c.\"", "+\"c.c.\"");

        // 3.17 Phantoms and smashes.
        Add(
            "3.17 hsmash in an upper limit",
            "3.17",
            () =>
            [
                MathBuilder.Fraction("1", Z(Run("2"), Run(Pi))),
                MathBuilder.Integral(
                    "0",
                    Z(Run("2"), Smash(Run(Pi), width: true, ascent: false, descent: false)),
                    MathBuilder.Fraction("d\u03B8", Z(Run("a+b"), MathBuilder.Function("sin", "\u03B8")))),
                Run("="),
                MathBuilder.Fraction("1", MathBuilder.Sqrt(Z(MathBuilder.Sup("a", "2"), Run(Minus), MathBuilder.Sup("b", "2")))),
            ],
            "1/2\u03C0 \u222B_0^(2\u2B0C\u03C0)" + Naryand + Open + "d\u03B8/(a+b sin" + Apply + "\u03B8)" + Close + "=1/\u221A(a^2" + Minus + "b^2)");

        // 3.19 Equation arrays. The note types 10&x+&3&y=2: alignment points are the odd ampersands and the even ones are spacers that the
        // model does not record (OMML marks the alignment points only). The writer therefore puts the whole text between two alignment
        // points in one piece and writes the pair "&&" between consecutive alignment points.
        Add(
            "3.19 simultaneous equations",
            "3.19",
            () => [Rows([Run("10"), Aligned("x+3"), Aligned("y=2")], [Run("3"), Aligned("x+13"), Aligned("y=4")])],
            "\u2588(10&x+3&&y=2@3&x+13&&y=4)");

        // 3.22 Operator precedence.
        Add(
            "3.22 alpha + beta/gamma",
            "3.22",
            () => [Run("\u03B1+"), MathBuilder.Fraction("\u03B2", "\u03B3")],
            "\u03B1+\u03B2/\u03B3",
            "\u03B1+\u03B2/\u03B3");
        Add(
            "3.22 (alpha + beta)/gamma",
            "3.22",
            () => [MathBuilder.Fraction("\u03B1+\u03B2", "\u03B3")],
            "(\u03B1+\u03B2)/\u03B3",
            "(\u03B1+\u03B2)/\u03B3");

        // 3.23 Equation alignment.
        Add(
            "3.23 aligned rows",
            "3.23",
            () => [Rows([Run("a"), Aligned("=b+c")], [Run("x+y"), Aligned("=3")])],
            "\u2588(a&=b+c@x+y&=3)",
            "\u2588(a&=b+c@x+y&=3)");

        // 5.6 The quadratic formula.
        Add(
            "5.6 quadratic formula",
            "5.6",
            () =>
            [
                Run("x="),
                MathBuilder.Fraction(
                    Z(Run(Minus + "b\u00B1"), MathBuilder.Sqrt(Z(MathBuilder.Sup("b", "2"), Run(Minus + "4ac")))),
                    "2a"),
            ],
            "x=(" + Minus + "b\u00B1\u221A(b^2" + Minus + "4ac))/2a");
        Add(
            "5.6 ax^2 + bx + c = 0",
            "5.6",
            () => [Run("a"), MathBuilder.Sup("x", "2"), Run("+bx+c=0")],
            "a x^2+bx+c=0");
        Add(
            "5.6 discriminant",
            "5.6",
            () => [MathBuilder.Sup("b", "2"), Run(Minus + "4ac")],
            "b^2" + Minus + "4ac",
            "b^2" + Minus + "4ac");

        return all;
    }
}
