// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Equations;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Equations;

/// <summary>
/// The atom classes, the re-classing of binary operators and the spacing table of the math layout (T19.13.01, FR-MTH-183). The expected
/// spaces are the table of chapter 19 §6.6.2 typed cell by cell with its words (thin = 3, medium = 4, thick = 5 mu; values in
/// parentheses in display and text style only; a dash for a cell that cannot occur), and the expected classes are those of the
/// rows of <c>MathClass.txt</c> (Unicode 17.0.0) for the characters used.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class AtomSpacingTests
{
    private const float Tolerance = 0.0001f;

    // Rows: left atom; columns: right atom; both in the order Ord, Op, Bin, Rel, Open, Close, Punct, Inner.
    private static readonly MathAtomClass[] s_order =
    [
        MathAtomClass.Ord, MathAtomClass.Op, MathAtomClass.Bin, MathAtomClass.Rel,
        MathAtomClass.Open, MathAtomClass.Close, MathAtomClass.Punct, MathAtomClass.Inner,
    ];

    private static readonly int[] s_workedExampleSpaces = [5, 5, 0, 4, 4];

    private static readonly string[][] s_specTable =
    [
        ["0", "thin", "(medium)", "(thick)", "0", "0", "0", "(thin)"],
        ["thin", "thin", "—", "(thick)", "0", "0", "0", "(thin)"],
        ["(medium)", "(medium)", "—", "—", "(medium)", "—", "—", "(medium)"],
        ["(thick)", "(thick)", "—", "0", "(thick)", "0", "0", "(thick)"],
        ["0", "0", "—", "0", "0", "0", "0", "0"],
        ["0", "thin", "(medium)", "(thick)", "0", "0", "0", "(thin)"],
        ["(thin)", "(thin)", "—", "(thin)", "(thin)", "(thin)", "(thin)", "(thin)"],
        ["(thin)", "thin", "(medium)", "(thick)", "(thin)", "0", "(thin)", "(thin)"],
    ];

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void Constants_MatchTheSpec()
    {
        Assert.AreEqual(18, AtomSpacing.MuPerEm);
        Assert.AreEqual(3, AtomSpacing.ThinMu);
        Assert.AreEqual(4, AtomSpacing.MediumMu);
        Assert.AreEqual(5, AtomSpacing.ThickMu);
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void GetSpacingMu_EveryCellOfTheTable_InDisplayAndTextStyle()
    {
        foreach (MathStyleLevel style in new[] { MathStyleLevel.Display, MathStyleLevel.Text, MathStyleLevel.Display.Cramped(), MathStyleLevel.Create(-1, isDisplay: true), MathStyleLevel.Create(-2) })
        {
            for (int row = 0; row < 8; row++)
            {
                for (int column = 0; column < 8; column++)
                {
                    string cell = s_specTable[row][column];
                    int expected = cell == "—" ? 0 : Mu(cell.Trim('(', ')'));
                    Assert.AreEqual(
                        expected,
                        AtomSpacing.GetSpacingMu(s_order[row], s_order[column], style),
                        $"{s_order[row]} then {s_order[column]} in {style}: the spec says {cell}.");
                }
            }
        }
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void GetSpacingMu_EveryCellOfTheTable_InScriptStylesOnlyTheValuesWithoutParentheses()
    {
        foreach (MathStyleLevel style in new[] { MathStyleLevel.Script, MathStyleLevel.ScriptScript, MathStyleLevel.Script.Cramped(), MathStyleLevel.Create(2, isDisplay: true) })
        {
            for (int row = 0; row < 8; row++)
            {
                for (int column = 0; column < 8; column++)
                {
                    string cell = s_specTable[row][column];
                    int expected = cell == "—" || cell.StartsWith('(') ? 0 : Mu(cell);
                    Assert.AreEqual(
                        expected,
                        AtomSpacing.GetSpacingMu(s_order[row], s_order[column], style),
                        $"{s_order[row]} then {s_order[column]} in {style}: the spec says {cell}.");
                }
            }
        }
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void IsImpossible_IsTheCellsMarkedWithADash()
    {
        int dashes = 0;
        for (int row = 0; row < 8; row++)
        {
            for (int column = 0; column < 8; column++)
            {
                bool dash = s_specTable[row][column] == "—";
                Assert.AreEqual(dash, AtomSpacing.IsImpossible(s_order[row], s_order[column]), $"{s_order[row]} then {s_order[column]}.");
                dashes += dash ? 1 : 0;
            }
        }

        // The dashes of the table: Op-Bin; Bin-Bin, Bin-Rel, Bin-Close, Bin-Punct; Rel-Bin; Open-Bin; Punct-Bin.
        Assert.AreEqual(8, dashes);
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void GetSpacingMu_NamedPairs_AreTheTexSpacesOfTheTable()
    {
        // 2 + 3: Ord, Bin, Ord.
        Assert.AreEqual(4, AtomSpacing.GetSpacingMu(MathAtomClass.Ord, MathAtomClass.Bin, MathStyleLevel.Text));
        Assert.AreEqual(4, AtomSpacing.GetSpacingMu(MathAtomClass.Bin, MathAtomClass.Ord, MathStyleLevel.Text));

        // a = b: thick on both sides.
        Assert.AreEqual(5, AtomSpacing.GetSpacingMu(MathAtomClass.Ord, MathAtomClass.Rel, MathStyleLevel.Display));
        Assert.AreEqual(5, AtomSpacing.GetSpacingMu(MathAtomClass.Rel, MathAtomClass.Ord, MathStyleLevel.Display));

        // sin x: a function name is an Op and the thin space follows unless the argument starts with Open.
        Assert.AreEqual(3, AtomSpacing.GetSpacingMu(MathAtomClass.Op, MathAtomClass.Ord, MathStyleLevel.Script));
        Assert.AreEqual(0, AtomSpacing.GetSpacingMu(MathAtomClass.Op, MathAtomClass.Open, MathStyleLevel.Text));

        // a, b: no space before the comma, a thin one after it in display and text style only.
        Assert.AreEqual(0, AtomSpacing.GetSpacingMu(MathAtomClass.Ord, MathAtomClass.Punct, MathStyleLevel.Text));
        Assert.AreEqual(3, AtomSpacing.GetSpacingMu(MathAtomClass.Punct, MathAtomClass.Ord, MathStyleLevel.Text));
        Assert.AreEqual(0, AtomSpacing.GetSpacingMu(MathAtomClass.Punct, MathAtomClass.Ord, MathStyleLevel.Script));
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void GetSpacing_ScalesMuByTheEm()
    {
        // 5 mu of a 18 pt em is 5 pt; thin (3 mu) of 12 pt is 2 pt; a space that is 0 mu stays 0.
        Assert.AreEqual(5f, AtomSpacing.GetSpacing(MathAtomClass.Ord, MathAtomClass.Rel, MathStyleLevel.Text, 18f), Tolerance);
        Assert.AreEqual(2f, AtomSpacing.GetSpacing(MathAtomClass.Ord, MathAtomClass.Op, MathStyleLevel.Text, 12f), Tolerance);
        Assert.AreEqual(0f, AtomSpacing.GetSpacing(MathAtomClass.Ord, MathAtomClass.Ord, MathStyleLevel.Text, 12f), Tolerance);
        Assert.AreEqual(0f, AtomSpacing.GetSpacing(MathAtomClass.Ord, MathAtomClass.Rel, MathStyleLevel.Script, 12f), Tolerance);
        Assert.Throws<ArgumentOutOfRangeException>(() => AtomSpacing.GetSpacing(MathAtomClass.Ord, MathAtomClass.Rel, MathStyleLevel.Text, -1f));
        Assert.Throws<ArgumentOutOfRangeException>(() => AtomSpacing.GetSpacing(MathAtomClass.Ord, MathAtomClass.Rel, MathStyleLevel.Text, float.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => AtomSpacing.GetSpacing(MathAtomClass.Ord, MathAtomClass.Rel, MathStyleLevel.Text, float.PositiveInfinity));
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void GetSpacingMu_ClassOutsideTheEnumeration_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => AtomSpacing.GetSpacingMu((MathAtomClass)8, MathAtomClass.Ord, MathStyleLevel.Text));
        Assert.Throws<ArgumentOutOfRangeException>(() => AtomSpacing.GetSpacingMu(MathAtomClass.Ord, (MathAtomClass)200, MathStyleLevel.Text));
        Assert.Throws<ArgumentOutOfRangeException>(() => AtomSpacing.IsImpossible((MathAtomClass)9, MathAtomClass.Ord));
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    [DataRow('A', "Ord")] // A: letters
    [DataRow('0', "Ord")] // N
    [DataRow('+', "Bin")] // V: unary or binary
    [DataRow('\u00D7', "Bin")] // multiplication sign, B
    [DataRow('\u2212', "Bin")] // minus sign, V
    [DataRow('=', "Rel")] // R
    [DataRow('\u2192', "Rel")] // rightwards arrow, R
    [DataRow('(', "Open")] // O
    [DataRow('\u27E8', "Open")]
    [DataRow(')', "Close")] // C
    [DataRow('\u27E9', "Close")]
    [DataRow(',', "Punct")] // P
    [DataRow(':', "Punct")]
    [DataRow('\u2211', "Op")] // N-ary summation, L
    [DataRow('\u00AC', "Ord")] // not sign, U: only unary
    [DataRow('\u0302', "Ord")] // combining circumflex, D
    [DataRow('\u0020', "Ord")] // space, S
    [DataRow('\u239B', "Ord")] // left parenthesis upper hook, G
    [DataRow('\u2064', "Ord")] // invisible plus, X
    [DataRow('\u2200', "Ord")] // for all, U
    public void GetCharacterClass_MapsEachMathClass(char character, string expectedName)
    {
        MathAtomClass expected = Enum.Parse<MathAtomClass>(expectedName);
        Assert.AreEqual(expected, AtomSpacing.GetCharacterClass(character));
        Assert.AreEqual(expected, AtomSpacing.GetCharacterClass(character, fenceOpens: false));
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void GetCharacterClass_FenceIsOpenOrCloseByPosition()
    {
        Assert.AreEqual(MathAtomClass.Open, AtomSpacing.GetCharacterClass('|', fenceOpens: true));
        Assert.AreEqual(MathAtomClass.Close, AtomSpacing.GetCharacterClass('|', fenceOpens: false));
        Assert.AreEqual(MathAtomClass.Open, AtomSpacing.GetCharacterClass(0x2016));
        Assert.AreEqual(MathAtomClass.Close, AtomSpacing.GetCharacterClass(0x2016, fenceOpens: false));
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void GetCharacterClass_UnlistedAndOutOfRangeCodePoints_AreOrdinary()
    {
        Assert.AreEqual(MathAtomClass.Ord, AtomSpacing.GetCharacterClass(0x4E00));
        Assert.AreEqual(MathAtomClass.Ord, AtomSpacing.GetCharacterClass(-1));
        Assert.AreEqual(MathAtomClass.Ord, AtomSpacing.GetCharacterClass(0x110000));
        Assert.AreEqual(MathAtomClass.Ord, AtomSpacing.GetCharacterClass(int.MaxValue));

        // Mathematical alphanumerics are letters of class A; the double-struck digits are N.
        Assert.AreEqual(MathAtomClass.Ord, AtomSpacing.GetCharacterClass(0x1D44E));
        Assert.AreEqual(MathAtomClass.Ord, AtomSpacing.GetCharacterClass(0x1D7D8));
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void Tokenize_SplitsARunIntoAtomsWithTheirClasses()
    {
        List<AtomToken> tokens = [];

        AtomSpacing.Tokenize("a+b=c", false, false, null, tokens);

        CollectionAssert.AreEqual(
            new[]
            {
                new AtomToken(0, 1, MathAtomClass.Ord),
                new AtomToken(1, 1, MathAtomClass.Bin),
                new AtomToken(2, 1, MathAtomClass.Ord),
                new AtomToken(3, 1, MathAtomClass.Rel),
                new AtomToken(4, 1, MathAtomClass.Ord),
            },
            tokens);
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void Tokenize_DigitSequencesWithAnInnerPointAreOneAtom()
    {
        List<AtomToken> tokens = [];

        AtomSpacing.Tokenize("12.5+.5x1.2.3.", false, false, null, tokens);

        // "12.5", "+", ".", "5", "x", "1.2", ".", "3", ".": a point needs a digit on both sides and a number has one point.
        // The full stop is punctuation (class P of MathClass.txt) when it is not inside a number.
        CollectionAssert.AreEqual(
            new[]
            {
                new AtomToken(0, 4, MathAtomClass.Ord),
                new AtomToken(4, 1, MathAtomClass.Bin),
                new AtomToken(5, 1, MathAtomClass.Punct),
                new AtomToken(6, 1, MathAtomClass.Ord),
                new AtomToken(7, 1, MathAtomClass.Ord),
                new AtomToken(8, 3, MathAtomClass.Ord),
                new AtomToken(11, 1, MathAtomClass.Punct),
                new AtomToken(12, 1, MathAtomClass.Ord),
                new AtomToken(13, 1, MathAtomClass.Punct),
            },
            tokens);
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void Tokenize_SurrogatePairsAreOneAtomAndDamagedTextIsOrdinary()
    {
        List<AtomToken> tokens = [];

        // U+1D44E (math italic a) as a surrogate pair, an unpaired high surrogate, a relation, then an unpaired low surrogate.
        AtomSpacing.Tokenize("\uD835\uDC4E\uD835=\uDC4E", false, false, null, tokens);

        CollectionAssert.AreEqual(
            new[]
            {
                new AtomToken(0, 2, MathAtomClass.Ord),
                new AtomToken(2, 1, MathAtomClass.Ord),
                new AtomToken(3, 1, MathAtomClass.Rel),
                new AtomToken(4, 1, MathAtomClass.Ord),
            },
            tokens);
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void Tokenize_NormalTextIsOneOrdinaryAtomAndAFunctionNameOneOperator()
    {
        List<AtomToken> text = [];
        List<AtomToken> name = [];
        List<AtomToken> both = [];
        List<AtomToken> empty = [];

        AtomSpacing.Tokenize("if x=1", true, false, null, text);
        AtomSpacing.Tokenize("sin", false, true, null, name);
        AtomSpacing.Tokenize("lim", true, true, null, both);
        AtomSpacing.Tokenize(string.Empty, false, true, null, empty);

        CollectionAssert.AreEqual(new[] { new AtomToken(0, 6, MathAtomClass.Ord) }, text);
        CollectionAssert.AreEqual(new[] { new AtomToken(0, 3, MathAtomClass.Op) }, name);
        CollectionAssert.AreEqual(new[] { new AtomToken(0, 3, MathAtomClass.Op) }, both);
        Assert.AreEqual(0, empty.Count);
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void Tokenize_AFenceOpensAtTheStartAndAfterAnAtomThatWantsAnOperandAndClosesAfterAnOperand()
    {
        List<AtomToken> absolute = [];
        List<AtomToken> divides = [];
        List<AtomToken> afterOpen = [];
        List<AtomToken> afterContext = [];

        AtomSpacing.Tokenize("|x|", false, false, null, absolute);
        AtomSpacing.Tokenize("a|b", false, false, null, divides);
        AtomSpacing.Tokenize("(|x", false, false, null, afterOpen);
        AtomSpacing.Tokenize("|", false, false, MathAtomClass.Ord, afterContext);

        Assert.AreEqual(MathAtomClass.Open, absolute[0].AtomClass);
        Assert.AreEqual(MathAtomClass.Ord, absolute[1].AtomClass);
        Assert.AreEqual(MathAtomClass.Close, absolute[2].AtomClass);
        Assert.AreEqual(MathAtomClass.Close, divides[1].AtomClass);
        Assert.AreEqual(MathAtomClass.Open, afterOpen[1].AtomClass);
        Assert.AreEqual(MathAtomClass.Close, afterContext[0].AtomClass);

        foreach (MathAtomClass wantsOperand in new[] { MathAtomClass.Bin, MathAtomClass.Rel, MathAtomClass.Op, MathAtomClass.Open, MathAtomClass.Punct })
        {
            List<AtomToken> tokens = [];
            AtomSpacing.Tokenize("|", false, false, wantsOperand, tokens);
            Assert.AreEqual(MathAtomClass.Open, tokens[0].AtomClass, $"After {wantsOperand}.");
        }

        foreach (MathAtomClass operand in new[] { MathAtomClass.Ord, MathAtomClass.Close, MathAtomClass.Inner })
        {
            List<AtomToken> tokens = [];
            AtomSpacing.Tokenize("|", false, false, operand, tokens);
            Assert.AreEqual(MathAtomClass.Close, tokens[0].AtomClass, $"After {operand}.");
        }
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void Tokenize_AppendsToTheListAndRejectsANullList()
    {
        List<AtomToken> tokens = [new AtomToken(9, 9, MathAtomClass.Inner)];

        AtomSpacing.Tokenize("a", false, false, null, tokens);

        Assert.AreEqual(2, tokens.Count);
        Assert.AreEqual(new AtomToken(9, 9, MathAtomClass.Inner), tokens[0]);
        Assert.AreEqual(new AtomToken(0, 1, MathAtomClass.Ord), tokens[1]);
        Assert.Throws<ArgumentNullException>(() => AtomSpacing.Tokenize("a", false, false, null, null!));
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void GetRunClass_IsTheClassOfTheOnlyAtomAndOrdinaryOtherwise()
    {
        Assert.AreEqual(MathAtomClass.Bin, AtomSpacing.GetRunClass(new MathRun("+")));
        Assert.AreEqual(MathAtomClass.Rel, AtomSpacing.GetRunClass(new MathRun("=")));
        Assert.AreEqual(MathAtomClass.Op, AtomSpacing.GetRunClass(new MathRun("\u2211")));
        Assert.AreEqual(MathAtomClass.Ord, AtomSpacing.GetRunClass(new MathRun("x")));
        Assert.AreEqual(MathAtomClass.Ord, AtomSpacing.GetRunClass(new MathRun("123.45")));
        Assert.AreEqual(MathAtomClass.Ord, AtomSpacing.GetRunClass(new MathRun("a+b")));
        Assert.AreEqual(MathAtomClass.Ord, AtomSpacing.GetRunClass(new MathRun(string.Empty)));
        Assert.AreEqual(MathAtomClass.Open, AtomSpacing.GetRunClass(new MathRun("|")));
        Assert.AreEqual(MathAtomClass.Close, AtomSpacing.GetRunClass(new MathRun("|"), fenceOpens: false));
        Assert.Throws<ArgumentNullException>(() => AtomSpacing.GetRunClass(null!));
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void GetRunClass_NormalTextIsOrdinaryWhateverItsCharacters()
    {
        MathRun run = new("=");
        run.Properties.NormalText = true;

        Assert.AreEqual(MathAtomClass.Ord, AtomSpacing.GetRunClass(run));
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void GetNodeClass_FractionDelimiterAndMatrixAreInner()
    {
        Assert.AreEqual(MathAtomClass.Inner, AtomSpacing.GetNodeClass(new MathFraction()));
        Assert.AreEqual(MathAtomClass.Inner, AtomSpacing.GetNodeClass(new MathDelimiter()));
        Assert.AreEqual(MathAtomClass.Inner, AtomSpacing.GetNodeClass(new MathMatrix(2, 2)));
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void GetNodeClass_NaryOperatorAndFunctionAreOperators()
    {
        Assert.AreEqual(MathAtomClass.Op, AtomSpacing.GetNodeClass(new MathNary()));
        Assert.AreEqual(MathAtomClass.Op, AtomSpacing.GetNodeClass(new MathFunction()));
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void GetNodeClass_OtherStructuresAreOrdinary()
    {
        MathNode[] nodes =
        [
            new MathRadical(), new MathAccent(), new MathBar(), new MathGroupCharacter(), new MathBox(), new MathPhantom(),
            new MathBorderBox(), new MathEquationArray(),
        ];

        foreach (MathNode node in nodes)
        {
            Assert.AreEqual(MathAtomClass.Ord, AtomSpacing.GetNodeClass(node), node.GetType().Name);
        }
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void GetNodeClass_RunsFollowGetRunClass()
    {
        Assert.AreEqual(MathAtomClass.Rel, AtomSpacing.GetNodeClass(new MathRun("=")));
        Assert.AreEqual(MathAtomClass.Ord, AtomSpacing.GetNodeClass(new MathRun("xy")));
        Assert.AreEqual(MathAtomClass.Close, AtomSpacing.GetNodeClass(new MathRun("|"), fenceOpens: false));
        Assert.Throws<ArgumentNullException>(() => AtomSpacing.GetNodeClass(null!));
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void GetNodeClass_ScriptedNodesTakeTheClassOfTheirBase()
    {
        MathNode[] withEqualsBase =
        [
            WithBase(new MathSubscript(), static n => n.Base, "="),
            WithBase(new MathSuperscript(), static n => n.Base, "="),
            WithBase(new MathSubSuperscript(), static n => n.Base, "="),
            WithBase(new MathPreSubSuperscript(), static n => n.Base, "="),
            WithBase(new MathLowerLimit(), static n => n.Base, "="),
            WithBase(new MathUpperLimit(), static n => n.Base, "="),
        ];
        foreach (MathNode node in withEqualsBase)
        {
            Assert.AreEqual(MathAtomClass.Rel, AtomSpacing.GetNodeClass(node), node.GetType().Name);
        }

        MathSuperscript plus = WithBase(new MathSuperscript(), static n => n.Base, "+");
        MathSubscript sum = new();
        sum.Base.Add(new MathNary());
        MathSuperscript fraction = new();
        fraction.Base.Add(new MathFraction());

        Assert.AreEqual(MathAtomClass.Bin, AtomSpacing.GetNodeClass(plus));
        Assert.AreEqual(MathAtomClass.Op, AtomSpacing.GetNodeClass(sum));
        Assert.AreEqual(MathAtomClass.Inner, AtomSpacing.GetNodeClass(fraction));
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void GetNodeClass_NestedScriptsFollowTheBaseThroughEveryLevel()
    {
        // ((=)_a)^b has the class of "=".
        MathSubscript inner = WithBase(new MathSubscript(), static n => n.Base, "=");
        MathSuperscript outer = new();
        outer.Base.Add(inner);

        Assert.AreEqual(MathAtomClass.Rel, AtomSpacing.GetNodeClass(outer));
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void GetNodeClass_ABaseOfSeveralNodesOrNoneIsAnOrdinarySubFormula()
    {
        MathSubscript several = new();
        several.Base.Add(new MathRun("="));
        several.Base.Add(new MathRun("="));
        MathSuperscript none = new();

        Assert.AreEqual(MathAtomClass.Ord, AtomSpacing.GetNodeClass(several));
        Assert.AreEqual(MathAtomClass.Ord, AtomSpacing.GetNodeClass(none));
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void GetNodeClass_ScriptsDoNotChangeTheClassOfAFenceByTheirOwnArguments()
    {
        // The scripts are not part of the atom: x^{=} is ordinary.
        MathSuperscript node = WithBase(new MathSuperscript(), static n => n.Base, "x");
        node.Superscript.Add(new MathRun("="));

        Assert.AreEqual(MathAtomClass.Ord, AtomSpacing.GetNodeClass(node));
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    [DataRow("", "")]
    [DataRow("O", "O")]
    [DataRow("B", "O")] // starts the zone
    [DataRow("BB", "OB")] // second follows a Bin that was re-classed: it stays binary
    [DataRow("BBB", "OBO")]
    [DataRow("OB", "OB")] // a Bin at the end has no right neighbour in the sequence and stays as it is
    [DataRow("OBO", "OBO")]
    [DataRow("CBO", "CBO")]
    [DataRow("NBO", "NBO")] // Inner (N) before the operator
    [DataRow("OBN", "OBN")]
    [DataRow("OBP", "OOP")] // precedes Punct
    [DataRow("OBR", "OOR")] // precedes Rel
    [DataRow("OBC", "OOC")] // precedes Close
    [DataRow("OBBR", "OBOR")]
    [DataRow("OBX", "OBX")] // Op after: stays (Bin then Op is the (medium) cell)
    [DataRow("OBA", "OBA")] // Open after: stays (Bin then Open is the (medium) cell)
    [DataRow("XBO", "XOO")] // follows Op
    [DataRow("RBO", "ROO")] // follows Rel
    [DataRow("ABO", "AOO")] // follows Open
    [DataRow("PBO", "POO")] // follows Punct
    [DataRow("OBOBO", "OBOBO")]
    [DataRow("OBOROBO", "OBOROBO")]
    public void ReclassifyBinaryOperators_AppliesTheRulesOfTheSpec(string input, string expected)
    {
        // Letters stand for classes: O = Ord, X = Op, B = Bin, R = Rel, A = Open (opening), C = Close, P = Punct, N = Inner.
        MathAtomClass[] classes = Parse(input);

        AtomSpacing.ReclassifyBinaryOperators(classes);

        Assert.AreEqual(expected, Format(classes), $"Input {input}.");
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void ReclassifyBinaryOperators_EveryNeighbourOfABinary()
    {
        // A Bin between two atoms stays binary only when the left is Ord, Close or Inner and the right is Ord, Op, Open or Inner.
        MathAtomClass[] all = s_order;
        foreach (MathAtomClass left in all)
        {
            foreach (MathAtomClass right in all)
            {
                // The neighbours are never Bin here: that case is in the sequences above.
                if (left == MathAtomClass.Bin || right == MathAtomClass.Bin)
                {
                    continue;
                }

                MathAtomClass[] classes = [left, MathAtomClass.Bin, right];
                AtomSpacing.ReclassifyBinaryOperators(classes);

                bool leftOk = left is MathAtomClass.Ord or MathAtomClass.Close or MathAtomClass.Inner;
                bool rightOk = right is MathAtomClass.Ord or MathAtomClass.Op or MathAtomClass.Open or MathAtomClass.Inner;
                MathAtomClass expectedMiddle = leftOk && rightOk ? MathAtomClass.Bin : MathAtomClass.Ord;
                Assert.AreEqual(left, classes[0]);
                Assert.AreEqual(expectedMiddle, classes[1], $"{left} Bin {right}.");
                Assert.AreEqual(right, classes[2]);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void ReclassifyBinaryOperators_NeverLeavesACellThatCannotOccur()
    {
        // Every sequence of up to four atoms from the eight classes: after re-classing, no adjacent pair is a dash of the table.
        for (int length = 1; length <= 4; length++)
        {
            int total = (int)Math.Pow(8, length);
            for (int code = 0; code < total; code++)
            {
                var classes = new MathAtomClass[length];
                int rest = code;
                for (int i = 0; i < length; i++)
                {
                    classes[i] = s_order[rest % 8];
                    rest /= 8;
                }

                AtomSpacing.ReclassifyBinaryOperators(classes);

                for (int i = 0; i + 1 < length; i++)
                {
                    Assert.IsFalse(AtomSpacing.IsImpossible(classes[i], classes[i + 1]), $"Code {code}, length {length}, position {i}: {classes[i]} then {classes[i + 1]}.");
                }
            }
        }
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void ReclassifyBinaryOperators_OtherClassesAreNeverChanged()
    {
        MathAtomClass[] classes = [MathAtomClass.Ord, MathAtomClass.Op, MathAtomClass.Rel, MathAtomClass.Open, MathAtomClass.Close, MathAtomClass.Punct, MathAtomClass.Inner];
        var copy = (MathAtomClass[])classes.Clone();

        AtomSpacing.ReclassifyBinaryOperators(classes);

        CollectionAssert.AreEqual(copy, classes);
    }

    [TestMethod]
    [Requirement("FR-MTH-183")]
    public void ASequenceOfAtoms_GetsTheSpacesOfTheWorkedExample()
    {
        // x = -a + b, in text style: Ord Rel Bin Ord Bin Ord. The minus follows Rel and becomes Ord.
        MathAtomClass[] classes = [MathAtomClass.Ord, MathAtomClass.Rel, MathAtomClass.Bin, MathAtomClass.Ord, MathAtomClass.Bin, MathAtomClass.Ord];

        AtomSpacing.ReclassifyBinaryOperators(classes);

        CollectionAssert.AreEqual(
            new[] { MathAtomClass.Ord, MathAtomClass.Rel, MathAtomClass.Ord, MathAtomClass.Ord, MathAtomClass.Bin, MathAtomClass.Ord },
            classes);
        int[] spaces = new int[classes.Length - 1];
        for (int i = 0; i < spaces.Length; i++)
        {
            spaces[i] = AtomSpacing.GetSpacingMu(classes[i], classes[i + 1], MathStyleLevel.Text);
        }

        // x (5) = (5) minus (0) a (4) + (4) b: thick around the relation, nothing after the unary minus, medium around the binary plus.
        CollectionAssert.AreEqual(s_workedExampleSpaces, spaces);
    }

    private static int Mu(string word)
    {
        return word switch
        {
            "0" => 0,
            "thin" => 3,
            "medium" => 4,
            "thick" => 5,
            _ => throw new InvalidOperationException("Unknown cell " + word.ToString(CultureInfo.InvariantCulture)),
        };
    }

    private static MathAtomClass[] Parse(string letters)
    {
        var classes = new MathAtomClass[letters.Length];
        for (int i = 0; i < letters.Length; i++)
        {
            classes[i] = letters[i] switch
            {
                'O' => MathAtomClass.Ord,
                'X' => MathAtomClass.Op,
                'B' => MathAtomClass.Bin,
                'R' => MathAtomClass.Rel,
                'A' => MathAtomClass.Open,
                'C' => MathAtomClass.Close,
                'P' => MathAtomClass.Punct,
                'N' => MathAtomClass.Inner,
                _ => throw new InvalidOperationException("Unknown class letter " + letters[i]),
            };
        }

        return classes;
    }

    private static string Format(MathAtomClass[] classes)
    {
        char[] letters = new char[classes.Length];
        for (int i = 0; i < classes.Length; i++)
        {
            letters[i] = classes[i] switch
            {
                MathAtomClass.Ord => 'O',
                MathAtomClass.Op => 'X',
                MathAtomClass.Bin => 'B',
                MathAtomClass.Rel => 'R',
                MathAtomClass.Open => 'A',
                MathAtomClass.Close => 'C',
                MathAtomClass.Punct => 'P',
                _ => 'N',
            };
        }

        return new string(letters);
    }

    private static T WithBase<T>(T node, Func<T, MathArgument> getBase, string text)
        where T : MathNode
    {
        getBase(node).Add(new MathRun(text));
        return node;
    }
}
