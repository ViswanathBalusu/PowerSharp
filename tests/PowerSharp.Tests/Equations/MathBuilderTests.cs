// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.Equations.MathStructureFixtures;

namespace PowerSharp.Tests.Equations;

/// <summary>
/// Tests of <see cref="MathBuilder"/> and <see cref="MathSpec"/>: the factories for every structure build detached, fully formed
/// nodes that compare equal to golden OMML, declare only what their arguments say, refuse inputs that already have an owner and
/// leave every input where it was when they refuse (T19.05.01, FR-MTH-008, FR-MTH-090, FR-MTH-091, FR-MTH-095, FR-MTH-054, chapter 19
/// sections 3.2 and 3.4).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-008")]
[Requirement("FR-MTH-054")]
[Requirement("FR-MTH-090")]
[Requirement("FR-MTH-091")]
[Requirement("FR-MTH-095")]
public sealed class MathBuilderTests
{
    private const string Minus = "\u2212";

    // ---- Goldens ----

    [TestMethod]
    public void QuadraticFormula_BuildsTheExpectedOmml()
    {
        // x = (-b \u00B1 sqrt(b^2 - 4ac)) / 2a
        MathZone zone = MathBuilder.Zone(
            MathBuilder.Text("x"),
            MathBuilder.Text("="),
            MathBuilder.Fraction(
                MathBuilder.Zone(
                    MathBuilder.Text(Minus + "b\u00B1"),
                    MathBuilder.Sqrt(MathBuilder.Zone(MathBuilder.Sup("b", "2"), MathBuilder.Text(Minus + "4ac")))),
                "2a"));

        const string Expected =
            "<m:oMath>"
            + "<m:r><m:t>x</m:t></m:r><m:r><m:t>=</m:t></m:r>"
            + "<m:f>"
            + "<m:num><m:r><m:t>\u2212b\u00B1</m:t></m:r>"
            + "<m:rad><m:radPr><m:degHide m:val=\"1\"/></m:radPr><m:deg/>"
            + "<m:e><m:sSup><m:e><m:r><m:t>b</m:t></m:r></m:e><m:sup><m:r><m:t>2</m:t></m:r></m:sup></m:sSup><m:r><m:t>\u22124ac</m:t></m:r></m:e>"
            + "</m:rad></m:num>"
            + "<m:den><m:r><m:t>2a</m:t></m:r></m:den>"
            + "</m:f></m:oMath>";
        Assert.AreEqual(Expected, MathOmmlSketch.Write(zone));
    }

    [TestMethod]
    public void Matrix_BuildsTheGridRowByRow()
    {
        string[,] letters = { { "a", "b" }, { "c", "d" } };
        MathDelimiter bracketed = MathBuilder.Delimited("[", "]", MathBuilder.Matrix(2, 2, (row, column) => letters[row, column]));

        const string Expected =
            "<m:d><m:dPr><m:begChr m:val=\"[\"/><m:endChr m:val=\"]\"/></m:dPr><m:e><m:m>"
            + "<m:mr><m:e><m:r><m:t>a</m:t></m:r></m:e><m:e><m:r><m:t>b</m:t></m:r></m:e></m:mr>"
            + "<m:mr><m:e><m:r><m:t>c</m:t></m:r></m:e><m:e><m:r><m:t>d</m:t></m:r></m:e></m:mr>"
            + "</m:m></m:e></m:d>";
        Assert.AreEqual(Expected, MathOmmlSketch.Write(bracketed));
    }

    [TestMethod]
    public void Integral_BuildsTheExpectedOmml()
    {
        // the integral of x^2 dx from 0 to 1
        MathNary integral = MathBuilder.Integral("0", "1", MathBuilder.Zone(MathBuilder.Sup("x", "2"), MathBuilder.Text("dx")));

        const string Expected =
            "<m:nary><m:naryPr><m:chr m:val=\"\u222B\"/></m:naryPr>"
            + "<m:sub><m:r><m:t>0</m:t></m:r></m:sub><m:sup><m:r><m:t>1</m:t></m:r></m:sup>"
            + "<m:e><m:sSup><m:e><m:r><m:t>x</m:t></m:r></m:e><m:sup><m:r><m:t>2</m:t></m:r></m:sup></m:sSup><m:r><m:t>dx</m:t></m:r></m:e>"
            + "</m:nary>";
        Assert.AreEqual(Expected, MathOmmlSketch.Write(integral));
    }

    [TestMethod]
    public void CasesExpression_BuildsABraceAroundAnEquationArray()
    {
        // f(x) = { x, x >= 0 ; -x, x <= 0 }
        MathZone zone = MathBuilder.Zone(
            MathBuilder.Text("f(x)="),
            MathBuilder.Delimited(
                "{",
                string.Empty,
                MathBuilder.Equations(
                    MathBuilder.Zone(MathBuilder.Text("x,"), MathBuilder.Text("x\u22650")),
                    MathBuilder.Zone(MathBuilder.Text(Minus + "x,"), MathBuilder.Text("x\u22640")))));

        const string Expected =
            "<m:oMath><m:r><m:t>f(x)=</m:t></m:r>"
            + "<m:d><m:dPr><m:begChr m:val=\"{\"/><m:endChr m:val=\"\"/></m:dPr><m:e><m:eqArr>"
            + "<m:e><m:r><m:t>x,</m:t></m:r><m:r><m:t>x\u22650</m:t></m:r></m:e>"
            + "<m:e><m:r><m:t>\u2212x,</m:t></m:r><m:r><m:t>x\u22640</m:t></m:r></m:e>"
            + "</m:eqArr></m:e></m:d></m:oMath>";
        Assert.AreEqual(Expected, MathOmmlSketch.Write(zone));
    }

    [TestMethod]
    public void EveryStructure_HasAFactory_AndTheOmmlNamesTheStructure()
    {
        // One result for each of the 19 structure kinds of FR-MTH-003, so that no kind lacks a factory.
        (MathNode Node, string Element)[] results =
        [
            (MathBuilder.Accent("a", "\u0302"), "<m:acc>"),
            (MathBuilder.Overbar("a"), "<m:bar>"),
            (MathBuilder.Boxed("a"), "<m:borderBox>"),
            (MathBuilder.Box("a"), "<m:box>"),
            (MathBuilder.Delimited("(", ")", "a"), "<m:d>"),
            (MathBuilder.Equations("a"), "<m:eqArr>"),
            (MathBuilder.Fraction("a", "b"), "<m:f>"),
            (MathBuilder.Function("sin", "x"), "<m:func>"),
            (MathBuilder.GroupBelow("a"), "<m:groupChr>"),
            (MathBuilder.Below("a", "b"), "<m:limLow>"),
            (MathBuilder.Above("a", "b"), "<m:limUpp>"),
            (MathBuilder.Matrix(1, 1), "<m:m>"),
            (MathBuilder.Nary("\u2211", "i", "n", "a"), "<m:nary>"),
            (MathBuilder.Phantom("a"), "<m:phant>"),
            (MathBuilder.Sqrt("a"), "<m:rad>"),
            (MathBuilder.PreSubSup("a", "b", "c"), "<m:sPre>"),
            (MathBuilder.Sub("a", "b"), "<m:sSub>"),
            (MathBuilder.Sup("a", "b"), "<m:sSup>"),
            (MathBuilder.SubSup("a", "b", "c"), "<m:sSubSup>"),
        ];

        Assert.AreEqual(19, results.Select(static result => result.Node.GetType()).Distinct().Count());
        foreach ((MathNode node, string element) in results)
        {
            Assert.StartsWith(element, MathOmmlSketch.Write(node), node.GetType().Name);
        }
    }

    // ---- Detached results, no change recorded ----

    [TestMethod]
    public void Results_AreDetached_AndAcceptedByAnyZone()
    {
        MathNode[] results =
        [
            MathBuilder.Text("x"),
            MathBuilder.Normal("sin"),
            MathBuilder.Fraction("a", MathBuilder.Sqrt("b")),
            MathBuilder.Root("3", "x"),
            MathBuilder.Integral("0", "1", "x"),
            MathBuilder.Matrix(2, 2),
            MathBuilder.Equations("a", "b"),
        ];

        foreach (MathNode node in results)
        {
            Assert.IsNull(node.Parent, node.GetType().Name);
            Assert.IsFalse(node.IsAttached, node.GetType().Name);
        }

        Assert.IsNull(MathBuilder.Zone(results).Parent);
        Assert.IsNull(MathBuilder.Display(MathBuilder.Zone()).Parent);
    }

    [TestMethod]
    public void Building_RecordsNothing_AndInsertingTheResultRecordsOneChange()
    {
        (Presentation presentation, TextBody body, MathZone zone) = NewAttachedZone();

        AssertNoChange(
            presentation,
            body,
            () => _ = MathBuilder.Fraction(MathBuilder.Zone(MathBuilder.Text("a"), MathBuilder.Sqrt("b")), MathBuilder.Matrix(2, 2, (_, _) => "c")));

        MathFraction built = MathBuilder.Fraction("a", MathBuilder.Sup("b", "2"));
        AssertOneChange(presentation, body, () => zone.Add(built));
        Assert.AreSame(zone, built.Parent);
    }

    // ---- Runs ----

    [TestMethod]
    public void Text_DeclaresTheMathFontOnly_AndStyleAndScriptWhenGiven()
    {
        MathRun plain = MathBuilder.Text("x");
        Assert.AreEqual("x", plain.Text);
        Assert.AreEqual("Cambria Math", plain.DrawingProperties?.Latin?.Typeface);
        Assert.IsNull(plain.Properties.Style);
        Assert.IsNull(plain.Properties.Script);
        Assert.IsNull(plain.Properties.Literal);
        Assert.IsNull(plain.Properties.NormalText);
        Assert.IsNull(plain.Properties.Break);
        Assert.IsNull(plain.Properties.AlignmentPoint);

        MathRun styled = MathBuilder.Text("R", MathStyle.BoldItalic, MathScript.DoubleStruck);
        Assert.AreEqual(MathStyle.BoldItalic, styled.Properties.Style);
        Assert.AreEqual(MathScript.DoubleStruck, styled.Properties.Script);
        Assert.IsNull(styled.Properties.NormalText);
    }

    [TestMethod]
    public void Normal_SetsNormalText_AndNothingElse()
    {
        MathRun run = MathBuilder.Normal("if");

        Assert.AreEqual("if", run.Text);
        Assert.IsTrue(run.Properties.NormalText);
        Assert.IsNull(run.Properties.Style);
        Assert.IsNull(run.Properties.Script);
        Assert.IsNull(run.Properties.Literal);
        Assert.AreEqual("Cambria Math", run.DrawingProperties?.Latin?.Typeface);
    }

    [TestMethod]
    public void Text_RefusesNullAndInvalidText()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => MathBuilder.Text(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => MathBuilder.Normal(null!));
        Assert.ThrowsExactly<ArgumentException>(() => MathBuilder.Text("a\nb"));
        Assert.ThrowsExactly<ArgumentException>(() => MathBuilder.Text("a", MathStyle.Unknown));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MathBuilder.Text("a", (MathStyle)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MathBuilder.Text("a", script: (MathScript)99));
    }

    // ---- MathSpec ----

    [TestMethod]
    public void Spec_ConvertsFromAStringToOneNewRun_EachTime()
    {
        MathSpec first = "x+1";
        MathSpec second = "x+1";

        MathRun run = Assert.IsInstanceOfType<MathRun>(first.Node);
        Assert.AreEqual("x+1", run.Text);
        Assert.AreEqual("Cambria Math", run.DrawingProperties?.Latin?.Typeface);
        Assert.IsNull(first.Zone);
        Assert.AreNotSame(first.Node, second.Node);
        Assert.AreNotEqual(first, second);
        Assert.IsFalse(first.IsEmpty);
    }

    [TestMethod]
    public void Spec_ConvertsFromANodeAndAZone_AndDefaultIsEmpty()
    {
        var run = new MathRun("a");
        var zone = new MathZone();
        MathSpec fromNode = run;
        MathSpec fromZone = zone;
        MathSpec empty = default;

        Assert.AreSame(run, fromNode.Node);
        Assert.AreSame(zone, fromZone.Zone);
        Assert.IsNull(fromZone.Node);
        Assert.IsTrue(empty.IsEmpty);
        Assert.IsNull(empty.Node);
        Assert.IsNull(empty.Zone);
        Assert.AreEqual(fromNode, MathSpec.FromNode(run));
        Assert.IsTrue(fromNode == MathSpec.FromNode(run));
        Assert.IsTrue(fromNode != fromZone);
        Assert.AreEqual(fromNode.GetHashCode(), MathSpec.FromNode(run).GetHashCode());
        Assert.AreEqual(0, empty.GetHashCode());
        Assert.IsTrue(fromNode.Equals((object)MathSpec.FromNode(run)));
        Assert.IsFalse(fromNode.Equals("a"));
    }

    [TestMethod]
    public void Spec_RefusesNullAndInvalidText()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => MathSpec.FromText(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => MathSpec.FromNode(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => MathSpec.FromZone(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = (MathSpec)(string)null!);
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = (MathSpec)(MathNode)null!);
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = (MathSpec)(MathZone)null!);
        Assert.ThrowsExactly<ArgumentException>(() => MathSpec.FromText("a\u2028b"));
    }

    [TestMethod]
    public void Spec_OfAZone_MovesItsNodesIntoTheArgument_AndLeavesTheZoneEmpty()
    {
        var a = new MathRun("a");
        var b = new MathRun("b");
        MathZone zone = MathBuilder.Zone(a, b);

        MathFraction fraction = MathBuilder.Fraction(zone, "c");

        Assert.AreEqual(0, zone.Nodes.Count);
        CollectionAssert.AreEqual(new MathNode[] { a, b }, fraction.Numerator.Nodes.ToArray());
        Assert.AreSame(fraction.Numerator, a.Parent);
        Assert.IsNull(zone.Parent);
    }

    [TestMethod]
    public void Spec_OfAnEmptyContent_LeavesTheArgumentWithoutNodes()
    {
        MathFraction fraction = MathBuilder.Fraction(default, MathBuilder.Zone());

        Assert.AreEqual(0, fraction.Numerator.Nodes.Count);
        Assert.AreEqual(0, fraction.Denominator.Nodes.Count);
        Assert.AreEqual("<m:f><m:num/><m:den/></m:f>", MathOmmlSketch.Write(fraction));
    }

    // ---- Structures: arguments and declared properties ----

    [TestMethod]
    public void Fraction_PutsTheArgumentsInPlace_AndDeclaresOnlyAKindOtherThanBar()
    {
        MathFraction bar = MathBuilder.Fraction("a", "b");
        Assert.IsNull(bar.Kind);
        Assert.AreEqual(MathFractionKind.Bar, bar.EffectiveKind);

        foreach (MathFractionKind kind in new[] { MathFractionKind.Skewed, MathFractionKind.Linear, MathFractionKind.NoBar })
        {
            Assert.AreEqual(kind, MathBuilder.Fraction("a", "b", kind).Kind);
        }

        Assert.AreEqual("<m:f><m:fPr><m:type m:val=\"skw\"/></m:fPr><m:num><m:r><m:t>a</m:t></m:r></m:num><m:den><m:r><m:t>b</m:t></m:r></m:den></m:f>", MathOmmlSketch.Write(MathBuilder.Fraction("a", "b", MathFractionKind.Skewed)));
        Assert.IsNull(MathBuilder.Fraction("a", "b", MathFractionKind.Bar).Kind);
    }

    [TestMethod]
    public void Fraction_RefusesAKindOutsideTheEnumeration_WithoutTakingTheInputs()
    {
        var a = new MathRun("a");
        var b = new MathRun("b");

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MathBuilder.Fraction(a, b, (MathFractionKind)99));
        Assert.ThrowsExactly<ArgumentException>(() => MathBuilder.Fraction(a, b, MathFractionKind.Unknown));

        Assert.IsNull(a.Parent);
        Assert.IsNull(b.Parent);
    }

    [TestMethod]
    public void Sqrt_HidesTheDegree_AndRootShowsIt()
    {
        MathRadical sqrt = MathBuilder.Sqrt("x");
        MathRadical root = MathBuilder.Root("3", "x");

        Assert.IsTrue(sqrt.HideDegree);
        Assert.AreEqual(0, sqrt.Degree.Nodes.Count);
        Assert.AreEqual("<m:rad><m:radPr><m:degHide m:val=\"1\"/></m:radPr><m:deg/><m:e><m:r><m:t>x</m:t></m:r></m:e></m:rad>", MathOmmlSketch.Write(sqrt));
        Assert.IsNull(root.HideDegree);
        Assert.AreEqual("<m:rad><m:deg><m:r><m:t>3</m:t></m:r></m:deg><m:e><m:r><m:t>x</m:t></m:r></m:e></m:rad>", MathOmmlSketch.Write(root));
    }

    [TestMethod]
    public void Scripts_PutBaseAndScriptsInPlace()
    {
        Assert.AreEqual("<m:sSub><m:e><m:r><m:t>x</m:t></m:r></m:e><m:sub><m:r><m:t>i</m:t></m:r></m:sub></m:sSub>", MathOmmlSketch.Write(MathBuilder.Sub("x", "i")));
        Assert.AreEqual("<m:sSup><m:e><m:r><m:t>x</m:t></m:r></m:e><m:sup><m:r><m:t>2</m:t></m:r></m:sup></m:sSup>", MathOmmlSketch.Write(MathBuilder.Sup("x", "2")));
        Assert.AreEqual(
            "<m:sSubSup><m:e><m:r><m:t>x</m:t></m:r></m:e><m:sub><m:r><m:t>i</m:t></m:r></m:sub><m:sup><m:r><m:t>2</m:t></m:r></m:sup></m:sSubSup>",
            MathOmmlSketch.Write(MathBuilder.SubSup("x", "i", "2")));
        Assert.AreEqual(
            "<m:sPre><m:sub><m:r><m:t>1</m:t></m:r></m:sub><m:sup><m:r><m:t>14</m:t></m:r></m:sup><m:e><m:r><m:t>C</m:t></m:r></m:e></m:sPre>",
            MathOmmlSketch.Write(MathBuilder.PreSubSup("C", "1", "14")));
        Assert.IsNull(MathBuilder.SubSup("x", "i", "2").AlignScripts);
    }

    [TestMethod]
    public void Nary_DeclaresTheOperator_AndLeavesTheRestUndeclared()
    {
        MathNary sum = MathBuilder.Nary("\u2211", "i=1", "n", "a");

        Assert.AreEqual("\u2211", sum.Operator);
        Assert.IsNull(sum.LimitLocation);
        Assert.IsNull(sum.Grow);
        Assert.IsNull(sum.HideSubscript);
        Assert.IsNull(sum.HideSuperscript);
        Assert.AreEqual(MathLimitLocation.UnderOver, sum.EffectiveLimitLocation);
        Assert.AreEqual(1, sum.Subscript.Nodes.Count);
        Assert.AreEqual(1, sum.Superscript.Nodes.Count);
        Assert.AreEqual(1, sum.Base.Nodes.Count);
    }

    [TestMethod]
    public void Nary_DeclaresALimitLocationOnlyWhenGiven()
    {
        Assert.AreEqual(MathLimitLocation.SubSuperscript, MathBuilder.Nary("\u2211", "i", "n", "a", MathLimitLocation.SubSuperscript).LimitLocation);
        Assert.AreEqual(MathLimitLocation.UnderOver, MathBuilder.Integral("0", "1", "x", MathLimitLocation.UnderOver).LimitLocation);
        Assert.IsNull(MathBuilder.Integral("0", "1", "x").LimitLocation);
        Assert.ThrowsExactly<ArgumentException>(() => MathBuilder.Nary("\u2211", "i", "n", "a", MathLimitLocation.Unknown));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MathBuilder.Nary("\u2211", "i", "n", "a", (MathLimitLocation)99));
    }

    [TestMethod]
    public void Nary_HidesALimitThatIsNull_AndKeepsAnEmptyLimitShown()
    {
        MathNary none = MathBuilder.Nary("\u220F", null, null, "a");
        MathNary onlyUpper = MathBuilder.Integral(null, "1", "x");
        MathNary emptyLower = MathBuilder.Nary("\u2211", default(MathSpec), "n", "a");

        Assert.IsTrue(none.HideSubscript);
        Assert.IsTrue(none.HideSuperscript);
        Assert.IsTrue(onlyUpper.HideSubscript);
        Assert.IsNull(onlyUpper.HideSuperscript);
        Assert.IsNull(emptyLower.HideSubscript);
        Assert.AreEqual(0, emptyLower.Subscript.Nodes.Count);
        Assert.AreEqual(
            "<m:nary><m:naryPr><m:chr m:val=\"\u220F\"/><m:subHide m:val=\"1\"/><m:supHide m:val=\"1\"/></m:naryPr><m:sub/><m:sup/><m:e><m:r><m:t>a</m:t></m:r></m:e></m:nary>",
            MathOmmlSketch.Write(none));
    }

    [TestMethod]
    public void Nary_RefusesABadOperator_WithoutTakingTheInputs()
    {
        var lower = new MathRun("i");
        var body = new MathRun("a");

        Assert.ThrowsExactly<ArgumentNullException>(() => MathBuilder.Nary(null!, lower, null, body));
        Assert.ThrowsExactly<ArgumentException>(() => MathBuilder.Nary("ab", lower, null, body));

        Assert.IsNull(lower.Parent);
        Assert.IsNull(body.Parent);
        Assert.AreEqual(string.Empty, MathBuilder.Nary(string.Empty, null, null, "a").Operator);
    }

    [TestMethod]
    public void Delimited_DeclaresTheEnds_AndLeavesSeparatorGrowAndShapeUndeclared()
    {
        MathDelimiter pair = MathBuilder.Delimited("(", ")", "a", "b", "c");

        Assert.AreEqual("(", pair.BeginCharacter);
        Assert.AreEqual(")", pair.EndCharacter);
        Assert.IsNull(pair.SeparatorCharacter);
        Assert.IsNull(pair.Grow);
        Assert.IsNull(pair.Shape);
        Assert.AreEqual("|", pair.EffectiveSeparatorCharacter);
        Assert.AreEqual(3, pair.Arguments.Count);
        Assert.AreEqual("b", ((MathRun)pair.Arguments[1].Nodes.Single()).Text);
    }

    [TestMethod]
    public void Delimited_WithNoParts_HasOneEmptyArgument_AndAnEmptyEndMeansNone()
    {
        MathDelimiter empty = MathBuilder.Delimited("|", string.Empty);

        Assert.AreEqual(1, empty.Arguments.Count);
        Assert.AreEqual(0, empty.Arguments[0].Nodes.Count);
        Assert.AreEqual(string.Empty, empty.EndCharacter);
        Assert.AreEqual("<m:d><m:dPr><m:begChr m:val=\"|\"/><m:endChr m:val=\"\"/></m:dPr><m:e/></m:d>", MathOmmlSketch.Write(empty));
    }

    [TestMethod]
    public void Delimited_RefusesNullsAndBadCharacters_WithoutTakingTheInputs()
    {
        var part = new MathRun("a");

        Assert.ThrowsExactly<ArgumentNullException>(() => MathBuilder.Delimited(null!, ")", part));
        Assert.ThrowsExactly<ArgumentNullException>(() => MathBuilder.Delimited("(", null!, part));
        Assert.ThrowsExactly<ArgumentNullException>(() => MathBuilder.Delimited("(", ")", null!));
        Assert.ThrowsExactly<ArgumentException>(() => MathBuilder.Delimited("((", ")", part));
        Assert.ThrowsExactly<ArgumentException>(() => MathBuilder.Delimited("(", "))", part));

        Assert.IsNull(part.Parent);
    }

    [TestMethod]
    public void Function_PutsTheNameAndTheArgumentInPlace()
    {
        MathFunction sin = MathBuilder.Function(MathBuilder.Normal("sin"), "x");

        Assert.AreEqual("<m:func><m:fName><m:r><m:rPr><m:nor m:val=\"1\"/></m:rPr><m:t>sin</m:t></m:r></m:fName><m:e><m:r><m:t>x</m:t></m:r></m:e></m:func>", MathOmmlSketch.Write(sin));
    }

    [TestMethod]
    public void Accent_DeclaresItsCharacter()
    {
        MathAccent hat = MathBuilder.Accent("x", "\u0302");

        Assert.AreEqual("\u0302", hat.Character);
        Assert.AreEqual(1, hat.Base.Nodes.Count);
        Assert.ThrowsExactly<ArgumentNullException>(() => MathBuilder.Accent("x", null!));
        Assert.ThrowsExactly<ArgumentException>(() => MathBuilder.Accent("x", "ab"));
    }

    [TestMethod]
    public void Bars_DeclareOnlyWhatDiffersFromTheDefaultPosition()
    {
        MathBar over = MathBuilder.Overbar("x");
        MathBar under = MathBuilder.Underbar("x");

        Assert.AreEqual(MathVerticalPosition.Top, over.Position);
        Assert.IsNull(under.Position);
        Assert.AreEqual(MathVerticalPosition.Bottom, under.EffectivePosition);
    }

    [TestMethod]
    public void GroupCharacters_DeclareOnlyWhatDiffersFromTheDefaults()
    {
        MathGroupCharacter below = MathBuilder.GroupBelow("x");
        MathGroupCharacter customBelow = MathBuilder.GroupBelow("x", "\u23B5");
        MathGroupCharacter above = MathBuilder.GroupAbove("x");
        MathGroupCharacter customAbove = MathBuilder.GroupAbove("x", "\u23B4");

        Assert.IsNull(below.Character);
        Assert.IsNull(below.Position);
        Assert.IsNull(below.VerticalJustification);
        Assert.AreEqual("\u23B5", customBelow.Character);
        Assert.IsNull(customBelow.Position);
        Assert.AreEqual("\u23DE", above.Character);
        Assert.AreEqual(MathVerticalPosition.Top, above.Position);
        Assert.IsNull(above.VerticalJustification);
        Assert.AreEqual("\u23B4", customAbove.Character);
        Assert.ThrowsExactly<ArgumentNullException>(() => MathBuilder.GroupBelow("x", null!));
        Assert.ThrowsExactly<ArgumentException>(() => MathBuilder.GroupAbove("x", "ab"));
    }

    [TestMethod]
    public void Limits_PutBaseAndLimitInPlace()
    {
        Assert.AreEqual(
            "<m:limLow><m:e><m:r><m:t>lim</m:t></m:r></m:e><m:lim><m:r><m:t>n</m:t></m:r></m:lim></m:limLow>",
            MathOmmlSketch.Write(MathBuilder.Below("lim", "n")));
        Assert.AreEqual(
            "<m:limUpp><m:e><m:r><m:t>x</m:t></m:r></m:e><m:lim><m:r><m:t>*</m:t></m:r></m:lim></m:limUpp>",
            MathOmmlSketch.Write(MathBuilder.Above("x", "*")));
    }

    [TestMethod]
    public void Matrix_HasTheRequestedSize_AndNoCellsWhenNoneAreGiven()
    {
        MathMatrix matrix = MathBuilder.Matrix(2, 3);

        Assert.AreEqual(2, matrix.RowCount);
        Assert.AreEqual(3, matrix.ColumnCount);
        for (int row = 0; row < 2; row++)
        {
            for (int column = 0; column < 3; column++)
            {
                Assert.AreEqual(0, matrix[row, column].Nodes.Count);
                Assert.IsNull(matrix.GetDeclaredColumnAlignment(column));
            }
        }
    }

    [TestMethod]
    public void Matrix_CallsTheCellFunctionOncePerCell_InRowMajorOrder()
    {
        var calls = new List<(int Row, int Column)>();

        MathMatrix matrix = MathBuilder.Matrix(2, 3, (row, column) =>
        {
            calls.Add((row, column));
            return row == 1 && column == 1 ? default(MathSpec) : MathSpec.FromText(((row * 3) + column) + "x");
        });

        CollectionAssert.AreEqual(new[] { (0, 0), (0, 1), (0, 2), (1, 0), (1, 1), (1, 2) }, calls);
        Assert.AreEqual("0x", ((MathRun)matrix[0, 0].Nodes.Single()).Text);
        Assert.AreEqual(0, matrix[1, 1].Nodes.Count);
        Assert.AreEqual("5x", ((MathRun)matrix[1, 2].Nodes.Single()).Text);
    }

    [TestMethod]
    public void Matrix_RefusesBadDimensions_AndTheCellCap_WithoutCallingTheFunction()
    {
        bool called = false;
        Func<int, int, MathSpec> cells = (_, _) =>
        {
            called = true;
            return default;
        };

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MathBuilder.Matrix(0, 1, cells));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MathBuilder.Matrix(1, 0, cells));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MathBuilder.Matrix(-1, -1, cells));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MathBuilder.Matrix(101, 100, cells));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MathBuilder.Matrix(int.MaxValue, int.MaxValue, cells));
        Assert.IsFalse(called);

        MathMatrix largest = MathBuilder.Matrix(100, 100);
        Assert.AreEqual(10_000, largest.RowCount * largest.ColumnCount);
    }

    [TestMethod]
    public void Matrix_RefusesACellThatHasAnOwner_AndLeavesTheOtherCellsFree()
    {
        var owned = new MathRun("owned");
        var owner = new MathZone();
        owner.Add(owned);
        var free = new MathRun("free");

        InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(
            () => MathBuilder.Matrix(2, 2, (row, column) => row == 1 && column == 1 ? MathSpec.FromNode(owned) : row == 0 && column == 0 ? MathSpec.FromNode(free) : default(MathSpec)));

        Assert.Contains("MathZone", error.Message);
        Assert.AreSame(owner, owned.Parent);
        Assert.IsNull(free.Parent);
    }

    [TestMethod]
    public void Equations_MakeOneRowForEachArgument_AndOneEmptyRowForNone()
    {
        MathEquationArray three = MathBuilder.Equations("a", "b", "c");
        MathEquationArray none = MathBuilder.Equations();

        Assert.AreEqual(3, three.Rows.Count);
        Assert.AreEqual("c", ((MathRun)three.Rows[2].Nodes.Single()).Text);
        Assert.AreEqual(1, none.Rows.Count);
        Assert.AreEqual(0, none.Rows[0].Nodes.Count);
        Assert.ThrowsExactly<ArgumentNullException>(() => MathBuilder.Equations(null!));
    }

    [TestMethod]
    public void BoxAndBoxed_LeaveEveryFlagUndeclared()
    {
        MathBox box = MathBuilder.Box("x");
        MathBorderBox boxed = MathBuilder.Boxed("x");

        Assert.AreEqual(1, box.Base.Nodes.Count);
        Assert.AreEqual(1, boxed.Base.Nodes.Count);
        Assert.AreEqual("<m:box><m:e><m:r><m:t>x</m:t></m:r></m:e></m:box>", MathOmmlSketch.Write(box));
        Assert.AreEqual("<m:borderBox><m:e><m:r><m:t>x</m:t></m:r></m:e></m:borderBox>", MathOmmlSketch.Write(boxed));
    }

    [TestMethod]
    public void Phantom_DeclaresShowOnlyWhenHidden()
    {
        Assert.IsTrue(MathBuilder.Phantom("x").Show is false);
        Assert.IsTrue(MathBuilder.Phantom("x", show: false).Show is false);
        Assert.IsNull(MathBuilder.Phantom("x", show: true).Show);
        Assert.IsNull(MathBuilder.Phantom("x").ZeroWidth);
    }

    // ---- Zones and display math ----

    [TestMethod]
    public void Zone_HoldsTheNodesInOrder_AndNoneGivesAnEmptyZone()
    {
        var a = new MathRun("a");
        var b = new MathRun("b");

        MathZone zone = MathBuilder.Zone(a, b);

        CollectionAssert.AreEqual(new MathNode[] { a, b }, zone.Nodes.ToArray());
        Assert.AreSame(zone, a.Parent);
        Assert.AreEqual(0, MathBuilder.Zone().Nodes.Count);
    }

    [TestMethod]
    public void Zone_RefusesNullsOwnedNodesAndDuplicates_WithoutTakingTheOthers()
    {
        var free = new MathRun("free");
        var owned = new MathRun("owned");
        var owner = new MathZone();
        owner.Add(owned);

        Assert.ThrowsExactly<ArgumentNullException>(() => MathBuilder.Zone(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => MathBuilder.Zone(free, null!));
        InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(() => MathBuilder.Zone(free, owned));
        Assert.Contains("MathZone", error.Message);
        Assert.ThrowsExactly<InvalidOperationException>(() => MathBuilder.Zone(free, free));

        Assert.IsNull(free.Parent);
        Assert.AreSame(owner, owned.Parent);
    }

    [TestMethod]
    public void Display_HoldsTheZonesInOrder_WithoutTheParagraphsOwnEmptyZone()
    {
        MathZone first = MathBuilder.Zone(MathBuilder.Text("a"));
        MathZone second = MathBuilder.Zone(MathBuilder.Text("b"));

        MathParagraph display = MathBuilder.Display(first, second);

        CollectionAssert.AreEqual(new[] { first, second }, display.Zones.ToArray());
        Assert.AreSame(display, first.Parent);
        Assert.IsNull(display.Justification);
        Assert.AreEqual("<m:oMathPara><m:oMath><m:r><m:t>a</m:t></m:r></m:oMath><m:oMath><m:r><m:t>b</m:t></m:r></m:oMath></m:oMathPara>", MathOmmlSketch.Write(display));
    }

    [TestMethod]
    public void Display_WithNoZones_HasOneEmptyZone()
    {
        MathParagraph display = MathBuilder.Display();

        Assert.AreEqual(1, display.Zones.Count);
        Assert.AreEqual(0, display.Zones[0].Nodes.Count);
    }

    [TestMethod]
    public void Display_RefusesNullsOwnedZonesAndDuplicates_WithoutTakingTheOthers()
    {
        var free = new MathZone();
        var owned = new MathZone();
        var owner = new MathParagraph();
        owner.AddZone(owned);

        Assert.ThrowsExactly<ArgumentNullException>(() => MathBuilder.Display(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => MathBuilder.Display(free, null!));
        Assert.ThrowsExactly<InvalidOperationException>(() => MathBuilder.Display(free, owned));
        Assert.ThrowsExactly<InvalidOperationException>(() => MathBuilder.Display(free, free));

        Assert.IsNull(free.Parent);
        Assert.AreSame(owner, owned.Parent);
    }

    // ---- Optional properties stay undeclared (FR-MTH-095) ----

    [TestMethod]
    public void Results_DeclareExactlyWhatTheirArgumentsSay()
    {
        (string Name, MathNode Node, string[] Declared)[] cases =
        [
            ("Fraction", MathBuilder.Fraction("a", "b"), []),
            ("Fraction skewed", MathBuilder.Fraction("a", "b", MathFractionKind.Skewed), ["Kind"]),
            ("Sqrt", MathBuilder.Sqrt("a"), ["HideDegree"]),
            ("Root", MathBuilder.Root("n", "a"), []),
            ("Sub", MathBuilder.Sub("a", "b"), []),
            ("Sup", MathBuilder.Sup("a", "b"), []),
            ("SubSup", MathBuilder.SubSup("a", "b", "c"), []),
            ("PreSubSup", MathBuilder.PreSubSup("a", "b", "c"), []),
            ("Nary", MathBuilder.Nary("\u2211", "i", "n", "a"), ["Operator"]),
            ("Nary with location", MathBuilder.Nary("\u2211", "i", "n", "a", MathLimitLocation.SubSuperscript), ["LimitLocation", "Operator"]),
            ("Nary without lower", MathBuilder.Nary("\u2211", null, "n", "a"), ["HideSubscript", "Operator"]),
            ("Integral", MathBuilder.Integral("0", "1", "a"), ["Operator"]),
            ("Delimited", MathBuilder.Delimited("(", ")", "a", "b"), ["BeginCharacter", "EndCharacter"]),
            ("Function", MathBuilder.Function("sin", "x"), []),
            ("Accent", MathBuilder.Accent("a", "\u0302"), ["Character"]),
            ("Overbar", MathBuilder.Overbar("a"), ["Position"]),
            ("Underbar", MathBuilder.Underbar("a"), []),
            ("GroupBelow", MathBuilder.GroupBelow("a"), []),
            ("GroupAbove", MathBuilder.GroupAbove("a"), ["Character", "Position"]),
            ("Below", MathBuilder.Below("a", "b"), []),
            ("Above", MathBuilder.Above("a", "b"), []),
            ("Matrix", MathBuilder.Matrix(2, 2, (_, _) => "a"), []),
            ("Equations", MathBuilder.Equations("a", "b"), []),
            ("Box", MathBuilder.Box("a"), []),
            ("Boxed", MathBuilder.Boxed("a"), []),
            ("Phantom", MathBuilder.Phantom("a"), ["Show"]),
        ];

        foreach ((string name, MathNode node, string[] declared) in cases)
        {
            CollectionAssert.AreEqual(declared, DeclaredProperties(node), name);
            AssertNothingElseDeclared(node, name);
        }
    }

    // ---- Inputs that have an owner (FR-MTH-095) ----

    [TestMethod]
    public void EveryFactory_RefusesAnInputThatHasAnOwner_AndTakesNoneOfTheOthers()
    {
        // The owned node comes last, so that a factory that took its inputs one by one would already hold the free one.
        (string Name, Func<MathNode, MathNode, object> Build)[] factories =
        [
            ("Zone", (free, owned) => MathBuilder.Zone(free, owned)),
            ("Fraction", (free, owned) => MathBuilder.Fraction(free, owned)),
            ("Sqrt", (_, owned) => MathBuilder.Sqrt(owned)),
            ("Root", (free, owned) => MathBuilder.Root(free, owned)),
            ("Sub", (free, owned) => MathBuilder.Sub(free, owned)),
            ("Sup", (free, owned) => MathBuilder.Sup(free, owned)),
            ("SubSup", (free, owned) => MathBuilder.SubSup(free, "i", owned)),
            ("PreSubSup", (free, owned) => MathBuilder.PreSubSup(free, "i", owned)),
            ("Nary", (free, owned) => MathBuilder.Nary("\u2211", free, "n", owned)),
            ("Integral", (free, owned) => MathBuilder.Integral(free, "n", owned)),
            ("Delimited", (free, owned) => MathBuilder.Delimited("(", ")", free, owned)),
            ("Function", (free, owned) => MathBuilder.Function(free, owned)),
            ("Accent", (_, owned) => MathBuilder.Accent(owned, "\u0302")),
            ("Overbar", (_, owned) => MathBuilder.Overbar(owned)),
            ("Underbar", (_, owned) => MathBuilder.Underbar(owned)),
            ("GroupBelow", (_, owned) => MathBuilder.GroupBelow(owned)),
            ("GroupAbove", (_, owned) => MathBuilder.GroupAbove(owned)),
            ("Below", (free, owned) => MathBuilder.Below(free, owned)),
            ("Above", (free, owned) => MathBuilder.Above(free, owned)),
            ("Matrix", (free, owned) => MathBuilder.Matrix(1, 2, (_, column) => column == 0 ? free : owned)),
            ("Equations", (free, owned) => MathBuilder.Equations(free, owned)),
            ("Box", (_, owned) => MathBuilder.Box(owned)),
            ("Boxed", (_, owned) => MathBuilder.Boxed(owned)),
            ("Phantom", (_, owned) => MathBuilder.Phantom(owned)),
        ];

        foreach ((string name, Func<MathNode, MathNode, object> build) in factories)
        {
            var free = new MathRun("free");
            var owned = new MathRun("owned");
            var owner = new MathZone();
            owner.Add(owned);

            InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(() => build(free, owned), name);

            Assert.Contains("MathRun", error.Message, name);
            Assert.AreSame(owner, owned.Parent, name);
            Assert.AreSame(owned, owner.Nodes.Single(), name);
            Assert.IsNull(free.Parent, name);
        }
    }

    [TestMethod]
    public void EveryFactory_RefusesTheSameNodeTwice()
    {
        (string Name, Func<MathNode, object> Build)[] factories =
        [
            ("Fraction", node => MathBuilder.Fraction(node, node)),
            ("Sub", node => MathBuilder.Sub(node, node)),
            ("SubSup", node => MathBuilder.SubSup("a", node, node)),
            ("Nary", node => MathBuilder.Nary("\u2211", node, "n", node)),
            ("Delimited", node => MathBuilder.Delimited("(", ")", node, node)),
            ("Function", node => MathBuilder.Function(node, node)),
            ("Below", node => MathBuilder.Below(node, node)),
            ("Matrix", node => MathBuilder.Matrix(1, 2, (_, _) => node)),
            ("Equations", node => MathBuilder.Equations(node, node)),
        ];

        foreach ((string name, Func<MathNode, object> build) in factories)
        {
            var node = new MathRun("a");

            InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(() => build(node), name);

            Assert.Contains("twice", error.Message, name);
            Assert.IsNull(node.Parent, name);
        }
    }

    [TestMethod]
    public void AZoneThatHasAnOwner_IsRefused_AndKeepsItsNodes()
    {
        var node = new MathRun("a");
        MathZone zone = MathBuilder.Zone(node);
        var owner = new MathParagraph();
        owner.AddZone(zone);
        var other = new MathRun("b");

        Assert.ThrowsExactly<InvalidOperationException>(() => MathBuilder.Fraction(other, zone));

        Assert.AreSame(owner, zone.Parent);
        Assert.AreSame(zone, node.Parent);
        Assert.IsNull(other.Parent);
    }

    [TestMethod]
    public void TheSameZoneTwice_IsRefused()
    {
        MathZone zone = MathBuilder.Zone(new MathRun("a"));

        Assert.ThrowsExactly<InvalidOperationException>(() => MathBuilder.Fraction(zone, zone));

        Assert.AreEqual(1, zone.Nodes.Count);
    }

    // ---- Nesting (FR-MTH-008) ----

    [TestMethod]
    public void Nesting_StopsAtTheLimit_AndTheRefusedCallMovesNothing()
    {
        MathNode deepest = new MathRun("x");
        for (int level = 1; level <= 64; level++)
        {
            deepest = MathBuilder.Sup(deepest, "1");
        }

        Assert.AreEqual(64, MathNesting.HeightOf(deepest));
        var fresh = new MathRun("y");

        InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(() => MathBuilder.Sup(fresh, deepest));
        Assert.Contains("64", error.Message);
        Assert.Contains("Math.MaxNestingDepth", error.Message);
        Assert.IsNull(deepest.Parent);
        Assert.IsNull(fresh.Parent);

        // A zone is the root of the tree, so the deepest equation fits into it; inside any structure it does not.
        Assert.AreEqual(1, MathBuilder.Zone(deepest).Nodes.Count);
    }

    [TestMethod]
    public void Nesting_AppliesToTheNodesOfAZoneSpecToo()
    {
        MathNode deepest = new MathRun("x");
        for (int level = 1; level <= 64; level++)
        {
            deepest = MathBuilder.Sub(deepest, "1");
        }

        MathZone zone = MathBuilder.Zone(deepest);

        Assert.ThrowsExactly<InvalidOperationException>(() => MathBuilder.Box(zone));
        Assert.AreSame(zone, deepest.Parent);
        Assert.AreEqual(1, zone.Nodes.Count);
    }

    // ---- Helpers ----

    // The names of the public settable properties of a structure that hold a value, in name order.
    private static string[] DeclaredProperties(MathNode node)
    {
        return
        [
            .. node.GetType()
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(static property => property.GetSetMethod() is not null && property.GetIndexParameters().Length == 0)
                .Where(property => property.GetValue(node) is not null)
                .Select(static property => property.Name)
                .Order(StringComparer.Ordinal),
        ];
    }

    // No node of the tree declares an argument size or creates control properties, and no run declares more than the math font.
    private static void AssertNothingElseDeclared(MathNode root, string name)
    {
        var pending = new Stack<MathNode>();
        pending.Push(root);
        var arguments = new List<MathArgument>();
        while (pending.Count > 0)
        {
            MathNode node = pending.Pop();
            Assert.IsNull(node.ControlPropertiesOrNull, name + ": control properties of " + node.GetType().Name);
            if (node is MathRun run)
            {
                Assert.IsNull(run.Properties.Style, name);
                Assert.IsNull(run.Properties.Script, name);
                Assert.IsNull(run.Properties.NormalText, name);
                Assert.IsNull(run.Properties.Literal, name);
                Assert.IsNull(run.Properties.AlignmentPoint, name);
                Assert.IsNull(run.Properties.Break, name);
                Assert.AreEqual("Cambria Math", run.DrawingProperties?.Latin?.Typeface, name);
            }

            arguments.Clear();
            node.CollectArguments(arguments);
            foreach (MathArgument argument in arguments)
            {
                Assert.IsNull(argument.ArgumentSize, name + ": argument size");
                Assert.IsNull(argument.ControlPropertiesOrNull, name + ": argument control properties");
                foreach (MathNode child in argument.Nodes)
                {
                    pending.Push(child);
                }
            }
        }
    }
}
