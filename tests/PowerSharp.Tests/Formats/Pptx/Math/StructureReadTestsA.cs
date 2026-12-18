// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Formats.Pptx.Omml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using static PowerSharp.Tests.Formats.Pptx.Omml.OmmlReadHarness;

namespace PowerSharp.Tests.Formats.Pptx.Omml;

/// <summary>
/// Tests of the readers of the structures from accent to group character (<see cref="StructureReadersA"/>, T19.02.02): one fixture for each element and each
/// property. The fixtures are written by hand from <c>CT_Acc</c>, <c>CT_Bar</c>, <c>CT_BorderBox</c>, <c>CT_Box</c>, <c>CT_D</c>, <c>CT_EqArr</c>, <c>CT_F</c>,
/// <c>CT_Func</c> and <c>CT_GroupChr</c> of ECMA-376-1 section 22.1.2 and from spec 19 section 5.2; the expected values and defaults come from those definitions.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-MTH-020")]
[Requirement("SR-MTH-021")]
[Requirement("SR-MTH-022")]
[Requirement("SR-MTH-023")]
[Requirement("SR-MTH-024")]
[Requirement("SR-MTH-025")]
[Requirement("SR-MTH-026")]
[Requirement("SR-MTH-027")]
[Requirement("SR-MTH-028")]
public sealed class StructureReadTestsA
{
    // ---- m:acc ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Accent_ReadsCharacterAndBase()
    {
        MathAccent accent = ReadNode<MathAccent>("<m:acc><m:accPr><m:chr m:val=\"\u0303\"/></m:accPr>" + Arg("e", "a") + "</m:acc>");

        Assert.AreEqual("\u0303", accent.Character);
        Assert.AreEqual("\u0303", accent.EffectiveCharacter);
        Assert.AreEqual("a", TextOf(accent.Base));
    }

    [TestMethod]
    public void Accent_WithoutProperties_DefaultsToTheCircumflex()
    {
        MathAccent accent = ReadNode<MathAccent>("<m:acc>" + Arg("e", "a") + "</m:acc>");

        Assert.IsNull(accent.Character);
        Assert.AreEqual("\u0302", accent.EffectiveCharacter);
        Assert.IsNull(accent.ControlPropertiesOrNull);
    }

    [TestMethod]
    public void Accent_SpacingCharacterOutsideTheBmp_IsOneCodePoint()
    {
        MathAccent accent = ReadNode<MathAccent>("<m:acc><m:accPr><m:chr m:val=\"\U0001D400\"/></m:accPr>" + Arg("e", "a") + "</m:acc>");

        Assert.AreEqual("\U0001D400", accent.Character);
    }

    // ---- m:bar ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("top", MathVerticalPosition.Top)]
    [DataRow("bot", MathVerticalPosition.Bottom)]
    public void Bar_ReadsPosition(string token, MathVerticalPosition expected)
    {
        MathBar bar = ReadNode<MathBar>("<m:bar><m:barPr><m:pos m:val=\"" + token + "\"/></m:barPr>" + Arg("e", "x") + "</m:bar>");

        Assert.AreEqual(expected, bar.Position);
        Assert.AreEqual(expected, bar.EffectivePosition);
        Assert.AreEqual("x", TextOf(bar.Base));
    }

    [TestMethod]
    public void Bar_WithoutPosition_DefaultsToBottom()
    {
        MathBar bar = ReadNode<MathBar>("<m:bar><m:barPr/>" + Arg("e", "x") + "</m:bar>");

        Assert.IsNull(bar.Position);
        Assert.AreEqual(MathVerticalPosition.Bottom, bar.EffectivePosition);
    }

    [TestMethod]
    public void Bar_UnknownPosition_IsKeptWithPS1907()
    {
        MathBar bar = ReadNode<MathBar>("<m:bar><m:barPr><m:pos m:val=\"middle\"/></m:barPr>" + Arg("e", "x") + "</m:bar>", out RecordingDiagnosticsSink sink);

        sink.AssertCodes("PS1907");
        sink.AssertSeverity("PS1907", DiagnosticSeverity.Warning);
        Assert.AreEqual(MathVerticalPosition.Unknown, bar.Position);
        Assert.AreEqual("middle", bar.PositionToken);
        Assert.AreEqual(MathVerticalPosition.Bottom, bar.EffectivePosition);
    }

    // ---- m:borderBox ------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("hideTop")]
    [DataRow("hideBot")]
    [DataRow("hideLeft")]
    [DataRow("hideRight")]
    [DataRow("strikeH")]
    [DataRow("strikeV")]
    [DataRow("strikeBLTR")]
    [DataRow("strikeTLBR")]
    public void BorderBox_ReadsEachFlag(string name)
    {
        MathBorderBox on = ReadNode<MathBorderBox>("<m:borderBox><m:borderBoxPr><m:" + name + "/></m:borderBoxPr>" + Arg("e", "x") + "</m:borderBox>");
        MathBorderBox off = ReadNode<MathBorderBox>("<m:borderBox><m:borderBoxPr><m:" + name + " m:val=\"0\"/></m:borderBoxPr>" + Arg("e", "x") + "</m:borderBox>");

        bool?[] declaredOn = Flags(on);
        bool?[] declaredOff = Flags(off);
        string[] names = ["hideTop", "hideBot", "hideLeft", "hideRight", "strikeH", "strikeV", "strikeBLTR", "strikeTLBR"];
        for (int i = 0; i < names.Length; i++)
        {
            bool isThis = names[i] == name;
            Assert.AreEqual(isThis ? true : null, declaredOn[i], names[i]);
            Assert.AreEqual(isThis ? false : null, declaredOff[i], names[i]);
        }

        Assert.AreEqual("x", TextOf(on.Base));
    }

    [TestMethod]
    public void BorderBox_WithoutProperties_HasEveryFlagOff()
    {
        MathBorderBox box = ReadNode<MathBorderBox>("<m:borderBox>" + Arg("e", "x") + "</m:borderBox>");

        CollectionAssert.AreEqual(new bool?[8], Flags(box));
        Assert.IsFalse(box.EffectiveHideTop || box.EffectiveHideBottom || box.EffectiveHideLeft || box.EffectiveHideRight);
        Assert.IsFalse(box.EffectiveStrikeHorizontal || box.EffectiveStrikeVertical || box.EffectiveStrikeBottomLeftToTopRight || box.EffectiveStrikeTopLeftToBottomRight);
    }

    // ---- m:box ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Box_ReadsEveryProperty()
    {
        MathBox box = ReadNode<MathBox>(
            "<m:box><m:boxPr><m:opEmu/><m:noBreak m:val=\"off\"/><m:diff m:val=\"1\"/><m:brk m:alnAt=\"3\"/><m:aln/></m:boxPr>" + Arg("e", "dx") + "</m:box>");

        Assert.IsTrue(box.OperatorEmulator);
        Assert.IsFalse(box.NoBreak);
        Assert.IsTrue(box.Differential);
        Assert.AreEqual(new MathBreak(3), box.Break);
        Assert.IsTrue(box.AlignmentPoint);
        Assert.AreEqual("dx", TextOf(box.Base));
    }

    [TestMethod]
    public void Box_WithoutProperties_DefaultsToNoBreakOnAndTheRestOff()
    {
        MathBox box = ReadNode<MathBox>("<m:box>" + Arg("e", "x") + "</m:box>");

        Assert.IsNull(box.NoBreak);
        Assert.IsTrue(box.EffectiveNoBreak);
        Assert.IsFalse(box.EffectiveOperatorEmulator);
        Assert.IsFalse(box.EffectiveDifferential);
        Assert.IsFalse(box.EffectiveAlignmentPoint);
        Assert.IsNull(box.Break);
    }

    [TestMethod]
    public void Box_BreakWithoutAlignment_IsABreakWithoutAlignAt()
    {
        MathBox box = ReadNode<MathBox>("<m:box><m:boxPr><m:brk/></m:boxPr>" + Arg("e", "x") + "</m:box>");

        Assert.AreEqual(new MathBreak(null), box.Break);
    }

    [TestMethod]
    [Requirement("SR-MTH-056")]
    [DataRow("256", 255)]
    [DataRow("0", 1)]
    public void Box_BreakAlignmentOutsideTheRange_IsClampedWithPS1907(string value, int expected)
    {
        MathBox box = ReadNode<MathBox>("<m:box><m:boxPr><m:brk m:alnAt=\"" + value + "\"/></m:boxPr>" + Arg("e", "x") + "</m:box>", out RecordingDiagnosticsSink sink);

        sink.AssertCodes("PS1907");
        Assert.AreEqual(new MathBreak(expected), box.Break);
    }

    // ---- m:d --------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Delimiter_ReadsEveryPropertyAndArgument()
    {
        MathDelimiter delimiter = ReadNode<MathDelimiter>(
            "<m:d><m:dPr><m:begChr m:val=\"[\"/><m:sepChr m:val=\",\"/><m:endChr m:val=\"\u27E9\"/><m:grow m:val=\"0\"/><m:shp m:val=\"match\"/></m:dPr>"
            + Arg("e", "a") + Arg("e", "b") + Arg("e", "c") + "</m:d>");

        Assert.AreEqual("[", delimiter.BeginCharacter);
        Assert.AreEqual(",", delimiter.SeparatorCharacter);
        Assert.AreEqual("\u27E9", delimiter.EndCharacter);
        Assert.IsFalse(delimiter.Grow);
        Assert.AreEqual(MathDelimiterShape.Match, delimiter.Shape);
        Assert.HasCount(3, delimiter.Arguments);
        Assert.AreEqual("a", TextOf(delimiter.Arguments[0]));
        Assert.AreEqual("b", TextOf(delimiter.Arguments[1]));
        Assert.AreEqual("c", TextOf(delimiter.Arguments[2]));
    }

    [TestMethod]
    public void Delimiter_WithoutProperties_DefaultsToParenthesesBarGrowAndCentered()
    {
        MathDelimiter delimiter = ReadNode<MathDelimiter>("<m:d>" + Arg("e", "a") + "</m:d>");

        Assert.IsNull(delimiter.BeginCharacter);
        Assert.IsNull(delimiter.SeparatorCharacter);
        Assert.IsNull(delimiter.EndCharacter);
        Assert.AreEqual("(", delimiter.EffectiveBeginCharacter);
        Assert.AreEqual("\u007C", delimiter.EffectiveSeparatorCharacter);
        Assert.AreEqual(")", delimiter.EffectiveEndCharacter);
        Assert.IsTrue(delimiter.EffectiveGrow);
        Assert.AreEqual(MathDelimiterShape.Centered, delimiter.EffectiveShape);
        Assert.HasCount(1, delimiter.Arguments);
    }

    [TestMethod]
    public void Delimiter_EmptyValue_MeansNoCharacter()
    {
        MathDelimiter delimiter = ReadNode<MathDelimiter>(
            "<m:d><m:dPr><m:begChr m:val=\"\"/><m:sepChr m:val=\"\"/><m:endChr m:val=\"\"/></m:dPr>" + Arg("e", "a") + "</m:d>");

        Assert.AreEqual(string.Empty, delimiter.BeginCharacter);
        Assert.AreEqual(string.Empty, delimiter.SeparatorCharacter);
        Assert.AreEqual(string.Empty, delimiter.EndCharacter);
        Assert.AreEqual(string.Empty, delimiter.EffectiveBeginCharacter);
        Assert.AreEqual(string.Empty, delimiter.EffectiveEndCharacter);
    }

    [TestMethod]
    [Requirement("SR-MTH-055")]
    public void Delimiter_CharacterLongerThanOneCodePoint_KeepsTheFirstWithPS1907()
    {
        MathDelimiter delimiter = ReadNode<MathDelimiter>("<m:d><m:dPr><m:begChr m:val=\"\u2016x\"/></m:dPr>" + Arg("e", "a") + "</m:d>", out RecordingDiagnosticsSink sink);

        sink.AssertCodes("PS1907");
        Assert.AreEqual("\u2016", delimiter.BeginCharacter);
    }

    [TestMethod]
    public void Delimiter_CharacterWithoutValue_IsUndeclaredWithPS1907()
    {
        MathDelimiter delimiter = ReadNode<MathDelimiter>("<m:d><m:dPr><m:endChr/></m:dPr>" + Arg("e", "a") + "</m:d>", out RecordingDiagnosticsSink sink);

        sink.AssertCodes("PS1907");
        Assert.IsNull(delimiter.EndCharacter);
        Assert.AreEqual(")", delimiter.EffectiveEndCharacter);
    }

    [TestMethod]
    [Requirement("SR-MTH-038")]
    public void Delimiter_WithoutArgument_KeepsOneEmptyArgumentWithPS1907()
    {
        MathDelimiter delimiter = ReadNode<MathDelimiter>("<m:d><m:dPr><m:begChr m:val=\"{\"/></m:dPr></m:d>", out RecordingDiagnosticsSink sink);

        sink.AssertCodes("PS1907");
        Assert.HasCount(1, delimiter.Arguments);
        Assert.IsEmpty(delimiter.Arguments[0].Nodes);
        Assert.AreEqual("{", delimiter.BeginCharacter);
    }

    // ---- m:eqArr ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void EquationArray_ReadsEveryPropertyAndRow()
    {
        MathEquationArray array = ReadNode<MathEquationArray>(
            "<m:eqArr><m:eqArrPr><m:baseJc m:val=\"top\"/><m:maxDist/><m:objDist m:val=\"1\"/><m:rSpRule m:val=\"3\"/><m:rSp m:val=\"240\"/></m:eqArrPr>"
            + Arg("e", "a") + Arg("e", "b") + "</m:eqArr>");

        Assert.AreEqual(MathVerticalAlignment.Top, array.BaseJustification);
        Assert.IsTrue(array.MaximumDistribution);
        Assert.IsTrue(array.ObjectDistribution);
        Assert.AreEqual(MathSpacingRule.Exactly, array.RowSpacingRule);
        Assert.AreEqual(240, array.RowSpacing);
        Assert.HasCount(2, array.Rows);
        Assert.AreEqual("a", TextOf(array.Rows[0]));
        Assert.AreEqual("b", TextOf(array.Rows[1]));
    }

    [TestMethod]
    [DataRow("0", MathSpacingRule.Single)]
    [DataRow("1", MathSpacingRule.OneAndHalf)]
    [DataRow("2", MathSpacingRule.Double)]
    [DataRow("3", MathSpacingRule.Exactly)]
    [DataRow("4", MathSpacingRule.Multiple)]
    public void EquationArray_ReadsEverySpacingRule(string value, MathSpacingRule expected)
    {
        MathEquationArray array = ReadNode<MathEquationArray>("<m:eqArr><m:eqArrPr><m:rSpRule m:val=\"" + value + "\"/></m:eqArrPr>" + Arg("e", "a") + "</m:eqArr>");

        Assert.AreEqual(expected, array.RowSpacingRule);
    }

    [TestMethod]
    public void EquationArray_WithoutProperties_DefaultsToCenterOffOffSingleAndZero()
    {
        MathEquationArray array = ReadNode<MathEquationArray>("<m:eqArr>" + Arg("e", "a") + "</m:eqArr>");

        Assert.IsNull(array.BaseJustification);
        Assert.AreEqual(MathVerticalAlignment.Center, array.EffectiveBaseJustification);
        Assert.IsFalse(array.EffectiveMaximumDistribution);
        Assert.IsFalse(array.EffectiveObjectDistribution);
        Assert.AreEqual(MathSpacingRule.Single, array.EffectiveRowSpacingRule);
        Assert.AreEqual(0, array.EffectiveRowSpacing);
    }

    [TestMethod]
    public void EquationArray_SpacingRuleOutsideTheSchema_IsKeptWithPS1907()
    {
        MathEquationArray array = ReadNode<MathEquationArray>("<m:eqArr><m:eqArrPr><m:rSpRule m:val=\"7\"/></m:eqArrPr>" + Arg("e", "a") + "</m:eqArr>", out RecordingDiagnosticsSink sink);

        sink.AssertCodes("PS1907");
        Assert.AreEqual(MathSpacingRule.Unknown, array.RowSpacingRule);
        Assert.AreEqual("7", array.RowSpacingRuleToken);
        Assert.AreEqual(MathSpacingRule.Single, array.EffectiveRowSpacingRule);
    }

    [TestMethod]
    [DataRow("-5", 0, true)]
    [DataRow("abc", null, true)]
    [DataRow("0", 0, false)]
    public void EquationArray_RowSpacing_NegativeIsClampedAndMalformedIsDropped(string value, int? expected, bool reported)
    {
        MathEquationArray array = ReadNode<MathEquationArray>("<m:eqArr><m:eqArrPr><m:rSp m:val=\"" + value + "\"/></m:eqArrPr>" + Arg("e", "a") + "</m:eqArr>", out RecordingDiagnosticsSink sink);

        sink.AssertCount("PS1907", reported ? 1 : 0);
        Assert.AreEqual(expected, array.RowSpacing);
    }

    [TestMethod]
    [Requirement("SR-MTH-038")]
    public void EquationArray_WithoutRow_KeepsOneEmptyRowWithPS1907()
    {
        MathEquationArray array = ReadNode<MathEquationArray>("<m:eqArr/>", out RecordingDiagnosticsSink sink);

        sink.AssertCodes("PS1907");
        Assert.HasCount(1, array.Rows);
        Assert.IsEmpty(array.Rows[0].Nodes);
    }

    // ---- m:f --------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("bar", MathFractionKind.Bar)]
    [DataRow("skw", MathFractionKind.Skewed)]
    [DataRow("lin", MathFractionKind.Linear)]
    [DataRow("noBar", MathFractionKind.NoBar)]
    public void Fraction_ReadsKindAndArguments(string token, MathFractionKind expected)
    {
        MathFraction fraction = ReadNode<MathFraction>("<m:f><m:fPr><m:type m:val=\"" + token + "\"/></m:fPr>" + Arg("num", "1") + Arg("den", "2") + "</m:f>");

        Assert.AreEqual(expected, fraction.Kind);
        Assert.AreEqual(expected, fraction.EffectiveKind);
        Assert.AreEqual("1", TextOf(fraction.Numerator));
        Assert.AreEqual("2", TextOf(fraction.Denominator));
    }

    [TestMethod]
    public void Fraction_WithoutType_DefaultsToBar()
    {
        MathFraction fraction = ReadNode<MathFraction>("<m:f>" + Arg("num", "1") + Arg("den", "2") + "</m:f>");

        Assert.IsNull(fraction.Kind);
        Assert.AreEqual(MathFractionKind.Bar, fraction.EffectiveKind);
    }

    [TestMethod]
    public void Fraction_ArgumentsInAnotherOrder_AreReadByName()
    {
        MathFraction fraction = ReadNode<MathFraction>("<m:f>" + Arg("den", "2") + Arg("num", "1") + "</m:f>");

        Assert.AreEqual("1", TextOf(fraction.Numerator));
        Assert.AreEqual("2", TextOf(fraction.Denominator));
    }

    [TestMethod]
    [Requirement("SR-MTH-038")]
    public void Fraction_MissingDenominator_IsAnEmptyArgumentWithPS1907()
    {
        MathFraction fraction = ReadNode<MathFraction>("<m:f>" + Arg("num", "1") + "</m:f>", out RecordingDiagnosticsSink sink);

        sink.AssertCodes("PS1907");
        Assert.AreEqual("1", TextOf(fraction.Numerator));
        Assert.IsEmpty(fraction.Denominator.Nodes);
    }

    // ---- m:func -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Function_ReadsNameAndBase()
    {
        MathFunction function = ReadNode<MathFunction>("<m:func><m:funcPr><m:ctrlPr><a:rPr i=\"1\"/></m:ctrlPr></m:funcPr>" + Arg("fName", "sin") + Arg("e", "x") + "</m:func>");

        Assert.AreEqual("sin", TextOf(function.Name));
        Assert.AreEqual("x", TextOf(function.Base));
        Assert.IsTrue(function.ControlProperties!.Italic);
    }

    // ---- m:groupChr -------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void GroupCharacter_ReadsEveryProperty()
    {
        MathGroupCharacter group = ReadNode<MathGroupCharacter>(
            "<m:groupChr><m:groupChrPr><m:chr m:val=\"\u23DE\"/><m:pos m:val=\"top\"/><m:vertJc m:val=\"bot\"/></m:groupChrPr>" + Arg("e", "abc") + "</m:groupChr>");

        Assert.AreEqual("\u23DE", group.Character);
        Assert.AreEqual(MathVerticalPosition.Top, group.Position);
        Assert.AreEqual(MathVerticalPosition.Bottom, group.VerticalJustification);
        Assert.AreEqual("abc", TextOf(group.Base));
    }

    [TestMethod]
    public void GroupCharacter_WithoutProperties_DefaultsToTheBottomBraceBelowJustifiedTop()
    {
        MathGroupCharacter group = ReadNode<MathGroupCharacter>("<m:groupChr>" + Arg("e", "abc") + "</m:groupChr>");

        Assert.IsNull(group.Character);
        Assert.AreEqual("\u23DF", group.EffectiveCharacter);
        Assert.AreEqual(MathVerticalPosition.Bottom, group.EffectivePosition);
        Assert.AreEqual(MathVerticalPosition.Top, group.EffectiveVerticalJustification);
    }

    [TestMethod]
    public void GroupCharacter_UnknownVerticalJustification_IsKeptWithPS1907()
    {
        MathGroupCharacter group = ReadNode<MathGroupCharacter>(
            "<m:groupChr><m:groupChrPr><m:vertJc m:val=\"center\"/></m:groupChrPr>" + Arg("e", "abc") + "</m:groupChr>",
            out RecordingDiagnosticsSink sink);

        sink.AssertCodes("PS1907");
        Assert.AreEqual(MathVerticalPosition.Unknown, group.VerticalJustification);
        Assert.AreEqual("center", group.VerticalJustificationToken);
    }

    // ---- shared behaviour -------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("acc", "accPr", "e")]
    [DataRow("bar", "barPr", "e")]
    [DataRow("borderBox", "borderBoxPr", "e")]
    [DataRow("box", "boxPr", "e")]
    [DataRow("d", "dPr", "e")]
    [DataRow("eqArr", "eqArrPr", "e")]
    [DataRow("f", "fPr", "num den")]
    [DataRow("func", "funcPr", "fName e")]
    [DataRow("groupChr", "groupChrPr", "e")]
    public void EveryStructure_ReadsItsControlProperties(string name, string properties, string arguments)
    {
        MathNode node = ReadNode<MathNode>(
            "<m:" + name + "><m:" + properties + "><m:ctrlPr><a:rPr b=\"1\" sz=\"2000\"><a:latin typeface=\"Cambria Math\"/></a:rPr></m:ctrlPr></m:" + properties + ">"
            + string.Concat(arguments.Split(' ').Select(static argument => Arg(argument, "x"))) + "</m:" + name + ">");

        RunProperties control = node.ControlProperties!;
        Assert.IsTrue(control.Bold);
        Assert.AreEqual(254_000L, control.Size?.Emu);
        Assert.AreEqual("Cambria Math", control.Latin?.Typeface);
    }

    [TestMethod]
    [Requirement("SR-MTH-038")]
    [DataRow("acc", 1)]
    [DataRow("bar", 1)]
    [DataRow("borderBox", 1)]
    [DataRow("box", 1)]
    [DataRow("d", 1)]
    [DataRow("eqArr", 1)]
    [DataRow("f", 2)]
    [DataRow("func", 2)]
    [DataRow("groupChr", 1)]
    public void EveryStructure_WithoutArguments_IsRepairedWithOnePS1907ForEachArgument(string name, int arguments)
    {
        MathNode node = ReadNode<MathNode>("<m:" + name + "/>", out RecordingDiagnosticsSink sink);

        sink.AssertCount("PS1907", arguments);
        var collected = new List<MathArgument>();
        node.CollectArguments(collected);
        Assert.IsTrue(collected.All(static argument => argument.Nodes.Count == 0));
    }

    [TestMethod]
    public void DuplicatePropertyElementPropertyAndArgument_FirstWins_WithPS1907()
    {
        MathFraction fraction = ReadNode<MathFraction>(
            "<m:f><m:fPr><m:type m:val=\"lin\"/><m:type m:val=\"skw\"/></m:fPr><m:fPr><m:type m:val=\"noBar\"/></m:fPr>"
            + Arg("num", "1") + Arg("num", "9") + Arg("den", "2") + "</m:f>",
            out RecordingDiagnosticsSink sink);

        // type, fPr and num: one report for each element name.
        sink.AssertCount("PS1907", 3);
        Assert.AreEqual(MathFractionKind.Linear, fraction.Kind);
        Assert.AreEqual("1", TextOf(fraction.Numerator));
    }

    [TestMethod]
    [Requirement("SR-MTH-011")]
    public void UnknownChildOfAStructure_IsKeptOnItWithPS1901_BeforeTheNextArgument()
    {
        MathFraction fraction = ReadNode<MathFraction>("<m:f>" + Arg("num", "1") + "<x:note/>" + Arg("den", "2") + "</m:f>", out RecordingDiagnosticsSink sink);

        sink.AssertCodesInAnyOrder("PS0653", "PS1901");
        PreservedPayload kept = fraction.Preserved.Single();
        Assert.AreEqual("note", kept.LocalName);
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), kept.Anchor);
        Assert.AreEqual("2", TextOf(fraction.Denominator));
    }

    [TestMethod]
    public void NestedStructures_AreReadIntoTheirArguments()
    {
        MathFraction fraction = ReadNode<MathFraction>(
            "<m:f><m:num><m:d><m:e><m:acc>" + Arg("e", "a") + "</m:acc></m:e></m:d></m:num>" + Arg("den", "2") + "</m:f>");

        var delimiter = (MathDelimiter)fraction.Numerator.Nodes.Single();
        var accent = (MathAccent)delimiter.Arguments[0].Nodes.Single();
        Assert.AreEqual("a", TextOf(accent.Base));
        Assert.AreSame(fraction.Numerator, delimiter.Parent);
    }

    [TestMethod]
    [Requirement("SR-MTH-057")]
    public void StrictMathNamespace_ReadsTheStructures()
    {
        string declarations = " xmlns:a14=\"" + A14 + "\" xmlns:m=\"" + MStrict + "\" xmlns:a=\"" + A + "\"";

        MathDelimiter delimiter = ReadNode<MathDelimiter>("<m:d><m:dPr><m:begChr m:val=\"[\"/><m:grow m:val=\"false\"/></m:dPr>" + Arg("e", "a") + "</m:d>", out RecordingDiagnosticsSink sink, declarations);

        sink.AssertNone();
        Assert.AreEqual("[", delimiter.BeginCharacter);
        Assert.IsFalse(delimiter.Grow);
        Assert.AreEqual("a", TextOf(delimiter.Arguments[0]));
    }

    private static bool?[] Flags(MathBorderBox box)
    {
        return
        [
            box.HideTop, box.HideBottom, box.HideLeft, box.HideRight,
            box.StrikeHorizontal, box.StrikeVertical, box.StrikeBottomLeftToTopRight, box.StrikeTopLeftToBottomRight,
        ];
    }
}
