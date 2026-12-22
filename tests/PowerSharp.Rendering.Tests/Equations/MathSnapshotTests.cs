// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using static PowerSharp.Rendering.Tests.Equations.MathLayoutTestKit;

namespace PowerSharp.Rendering.Tests.Equations;

/// <summary>
/// T19.17.03: the display lists of every structure in display and text style, with three openly licensed math fonts and in degraded mode. A page has one
/// text box for each structure. The fonts are corpus files; without them the tests are inconclusive.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-MTH-007")]
public sealed class MathSnapshotTests
{
    private const int Columns = 5;
    private const int CellWidth = 180;
    private const int CellHeight = 90;

    private static readonly (string Name, Func<MathNode[]> Create)[] s_structures =
    [
        ("runs", static () => [Run("x"), Run("+2y=\u03B1-\u0393")]),
        ("fraction", static () => [Fraction(Run("a+b"), Run("c"))]),
        ("fraction-nobar", static () => [Fraction(Run("n"), Run("k"), MathFractionKind.NoBar)]),
        ("fraction-skewed", static () => [Fraction(Run("a"), Run("b"), MathFractionKind.Skewed)]),
        ("fraction-linear", static () => [Fraction(Run("a"), Run("b"), MathFractionKind.Linear)]),
        ("radical", static () => [With(new MathRadical { HideDegree = true }, (static r => r.Base, Fraction(Run("x"), Run("2"))))]),
        ("radical-degree", static () => [With(new MathRadical(), (static r => r.Degree, Run("3")), (static r => r.Base, Run("x+1")))]),
        ("subscript", static () => [With(new MathSubscript(), (static s => s.Base, Run("x")), (static s => s.Subscript, Run("i")))]),
        ("superscript", static () => [With(new MathSuperscript(), (static s => s.Base, Run("f")), (static s => s.Superscript, Run("2")))]),
        ("subsuperscript", static () => [With(new MathSubSuperscript(), (static s => s.Base, Run("x")), (static s => s.Subscript, Run("i")), (static s => s.Superscript, Run("2")))]),
        ("prescripts", static () => [With(new MathPreSubSuperscript(), (static s => s.Base, Run("X")), (static s => s.Subscript, Run("Z")), (static s => s.Superscript, Run("A")))]),
        ("sum", static () => [Nary("\u2211", MathLimitLocation.UnderOver)]),
        ("integral", static () => [Nary("\u222B", MathLimitLocation.SubSuperscript)]),
        ("function", static () => [With(new MathFunction(), (static f => f.Name, With(new MathLowerLimit(), (static l => l.Base, Upright("lim")), (static l => l.Limit, Run("n\u2192\u221E")))), (static f => f.Base, Run("a")))]),
        ("upper-limit", static () => [With(new MathUpperLimit(), (static l => l.Base, Run("=")), (static l => l.Limit, Run("d")))]),
        ("parentheses", static () => [Delimiter("(", ")", Fraction(Run("a"), Run("b")))]),
        ("brackets-separator", static () => [Delimiter("[", "]", Run("a"), Run("b"))]),
        ("cases", static () => [Delimiter("{", string.Empty, Rows("x,&x>0", "0,&x=0"))]),
        ("accent-hat", static () => [With(new MathAccent { Character = "\u0302" }, (static a => a.Base, Run("x")))]),
        ("accent-wide-tilde", static () => [With(new MathAccent { Character = "\u0303" }, (static a => a.Base, Run("xyz")))]),
        ("bar-top", static () => [With(new MathBar { Position = MathVerticalPosition.Top }, (static b => b.Base, Run("x+y")))]),
        ("bar-bottom", static () => [With(new MathBar { Position = MathVerticalPosition.Bottom }, (static b => b.Base, Run("x+y")))]),
        ("group-character", static () => [With(new MathGroupCharacter { Character = "\u23DF", Position = MathVerticalPosition.Bottom, VerticalJustification = MathVerticalPosition.Top }, (static g => g.Base, Run("a+b+c+d")))]),
        ("matrix", static () => [Delimiter("(", ")", Matrix())]),
        ("equation-array", static () => [Rows("x&=a", "x+y&=b")]),
        ("box", static () => [Run("a"), With(new MathBox { OperatorEmulator = true }, (static b => b.Base, Run("\u2254"))), Run("b")]),
        ("border-box", static () => [With(new MathBorderBox { StrikeBottomLeftToTopRight = true, StrikeHorizontal = true }, (static b => b.Base, Run("x+y")))]),
        ("phantom", static () => [Run("a"), With(new MathPhantom { Show = false }, (static p => p.Base, Run("b+c"))), Run("d")]),
    ];

    [TestMethod]
    [DataRow("stix-two-math-regular.otf", "StixTwo", true)]
    [DataRow("stix-two-math-regular.otf", "StixTwo", false)]
    [DataRow("libertinus-math-regular.otf", "Libertinus", true)]
    [DataRow("libertinus-math-regular.otf", "Libertinus", false)]
    [DataRow("fira-math-regular.otf", "Fira", true)]
    [DataRow("fira-math-regular.otf", "Fira", false)]
    public void Structures_MatchTheSnapshotOfTheFont(string file, string font, bool isDisplay)
    {
        CorpusFile? found = CorpusCatalog.Open(TestFontFiles.Default.RepositoryRoot).Files.FirstOrDefault(item => item.Id == "public-web/" + file);
        if (found is null)
        {
            Assert.Inconclusive("The math font is not in the corpus: public-web/" + file);
        }

        FontFace face = FontFace.Load(found.ReadAllBytes(), new FontLoadOptions())[0];

        AssertStructures(new MathScene.OneFace(face), font, isDisplay);
    }

    [TestMethod]
    [Requirement("FR-MTH-193")]
    [DataRow(true)]
    [DataRow(false)]
    public void DegradedStructures_MatchTheSnapshot(bool isDisplay)
    {
        AssertStructures(TestFonts.Provider, "Degraded", isDisplay);
    }

    private static void AssertStructures(IFontProvider fonts, string font, bool isDisplay)
    {
        using TestSceneEnvironment scene = MathScene.New(fonts);
        for (int i = 0; i < s_structures.Length; i++)
        {
            MathContent content = Zone(s_structures[i].Create());
            if (isDisplay)
            {
                var paragraph = new MathParagraph { Justification = MathJustification.Left };
                paragraph.AddZone((MathZone)content);
                paragraph.RemoveZoneAt(0);   // A new math paragraph has an empty zone.
                content = paragraph;
            }

            _ = MathScene.Add(scene, content, s_structures[i].Name, i % Columns * CellWidth, i / Columns * CellHeight, CellWidth, CellHeight);
        }

        TestSceneEnvironment.AssertSnapshot(scene.BuildSlide(0), font + (isDisplay ? "Display" : "Text"));
    }

    private static MathRun Upright(string text)
    {
        var run = new MathRun(text);
        run.Properties.Style = MathStyle.Plain;
        return run;
    }

    private static MathNary Nary(string character, MathLimitLocation location)
    {
        return With(
            new MathNary { Operator = character, LimitLocation = location },
            (static n => n.Subscript, Run("0")),
            (static n => n.Superscript, Run("n")),
            (static n => n.Base, Run("x")));
    }

    private static MathDelimiter Delimiter(string begin, string end, params MathNode[] arguments)
    {
        var node = new MathDelimiter { BeginCharacter = begin, EndCharacter = end };
        for (int i = 0; i < arguments.Length; i++)
        {
            (i == 0 ? node.Arguments[0] : node.AddArgument()).Add(arguments[i]);
        }

        return node;
    }

    private static MathMatrix Matrix()
    {
        var matrix = new MathMatrix(2, 2);
        matrix[0, 0].Add(Run("a"));
        matrix[0, 1].Add(Run("b"));
        matrix[1, 0].Add(Run("c"));
        matrix[1, 1].Add(Fraction(Run("d"), Run("2")));
        return matrix;
    }

    private static MathEquationArray Rows(params string[] rows)
    {
        var array = new MathEquationArray();
        while (array.Rows.Count < rows.Length)
        {
            array.InsertRow(array.Rows.Count);
        }

        for (int i = 0; i < rows.Length; i++)
        {
            array.Rows[i].Add(Run(rows[i]));
        }

        return array;
    }
}
