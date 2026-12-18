// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Equations;
using PowerSharp.Formats.Pptx.Omml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using static PowerSharp.Tests.Formats.Pptx.Omml.OmmlReadHarness;

namespace PowerSharp.Tests.Formats.Pptx.Omml;

/// <summary>
/// Tests of the readers of the structures from limits to scripts and of their repairs (<see cref="StructureReadersB"/>, T19.02.03). The fixtures are written by hand
/// from <c>CT_LimLow</c>, <c>CT_LimUpp</c>, <c>CT_M</c>, <c>CT_MR</c>, <c>CT_MCS</c>, <c>CT_Nary</c>, <c>CT_Phant</c>, <c>CT_Rad</c>, <c>CT_SPre</c>, <c>CT_SSub</c>,
/// <c>CT_SSup</c> and <c>CT_SSubSup</c> of ECMA-376-1 section 22.1.2 and from spec 19 sections 5.2 and 6.1; the expected values come from those definitions.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-MTH-029")]
[Requirement("SR-MTH-030")]
[Requirement("SR-MTH-031")]
[Requirement("SR-MTH-032")]
[Requirement("SR-MTH-033")]
[Requirement("SR-MTH-034")]
[Requirement("SR-MTH-035")]
[Requirement("SR-MTH-036")]
[Requirement("SR-MTH-038")]
public sealed class StructureReadTestsB
{
    // ---- m:limLow, m:limUpp -----------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void LowerLimit_ReadsBaseLimitAndControlProperties()
    {
        MathLowerLimit limit = ReadNode<MathLowerLimit>("<m:limLow><m:limLowPr><m:ctrlPr><a:rPr i=\"1\"/></m:ctrlPr></m:limLowPr>" + Arg("e", "lim") + Arg("lim", "n") + "</m:limLow>");

        Assert.AreEqual("lim", TextOf(limit.Base));
        Assert.AreEqual("n", TextOf(limit.Limit));
        Assert.IsTrue(limit.ControlProperties!.Italic);
    }

    [TestMethod]
    public void UpperLimit_ReadsBaseLimitAndControlProperties()
    {
        MathUpperLimit limit = ReadNode<MathUpperLimit>("<m:limUpp><m:limUppPr><m:ctrlPr><a:rPr b=\"1\"/></m:ctrlPr></m:limUppPr>" + Arg("e", "x") + Arg("lim", "def") + "</m:limUpp>");

        Assert.AreEqual("x", TextOf(limit.Base));
        Assert.AreEqual("def", TextOf(limit.Limit));
        Assert.IsTrue(limit.ControlProperties!.Bold);
    }

    // ---- m:m --------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Matrix_ReadsEveryPropertyAndTheGrid()
    {
        MathMatrix matrix = ReadNode<MathMatrix>(
            "<m:m><m:mPr><m:baseJc m:val=\"bot\"/><m:plcHide/><m:rSpRule m:val=\"4\"/><m:cGpRule m:val=\"3\"/><m:rSp m:val=\"100\"/><m:cSp m:val=\"300\"/><m:cGp m:val=\"200\"/>"
            + "<m:mcs><m:mc><m:mcPr><m:count m:val=\"2\"/><m:mcJc m:val=\"left\"/></m:mcPr></m:mc><m:mc><m:mcPr><m:count m:val=\"1\"/><m:mcJc m:val=\"right\"/></m:mcPr></m:mc></m:mcs>"
            + "<m:ctrlPr><a:rPr b=\"1\"/></m:ctrlPr></m:mPr>"
            + "<m:mr>" + Arg("e", "a") + Arg("e", "b") + Arg("e", "c") + "</m:mr>"
            + "<m:mr>" + Arg("e", "d") + Arg("e", "e") + Arg("e", "f") + "</m:mr></m:m>");

        Assert.AreEqual(MathVerticalAlignment.Bottom, matrix.BaseJustification);
        Assert.IsTrue(matrix.HidePlaceholders);
        Assert.AreEqual(MathSpacingRule.Multiple, matrix.RowSpacingRule);
        Assert.AreEqual(MathSpacingRule.Exactly, matrix.ColumnGapRule);
        Assert.AreEqual(100, matrix.RowSpacing);
        Assert.AreEqual(300, matrix.MinColumnWidth);
        Assert.AreEqual(200, matrix.ColumnGap);
        Assert.IsTrue(matrix.ControlProperties!.Bold);
        Assert.AreEqual(2, matrix.RowCount);
        Assert.AreEqual(3, matrix.ColumnCount);
        string[] expected = ["a", "b", "c", "d", "e", "f"];
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], TextOf(matrix[i / 3, i % 3]));
        }

        Assert.AreEqual(MathHorizontalAlignment.Left, matrix.GetDeclaredColumnAlignment(0));
        Assert.AreEqual(MathHorizontalAlignment.Left, matrix.GetDeclaredColumnAlignment(1));
        Assert.AreEqual(MathHorizontalAlignment.Right, matrix.GetDeclaredColumnAlignment(2));
    }

    [TestMethod]
    public void Matrix_WithoutProperties_DefaultsToCenterOffSingleZeroAndCenteredColumns()
    {
        MathMatrix matrix = ReadNode<MathMatrix>("<m:m><m:mr>" + Arg("e", "a") + Arg("e", "b") + "</m:mr></m:m>");

        Assert.IsNull(matrix.BaseJustification);
        Assert.AreEqual(MathVerticalAlignment.Center, matrix.EffectiveBaseJustification);
        Assert.IsFalse(matrix.EffectiveHidePlaceholders);
        Assert.AreEqual(MathSpacingRule.Single, matrix.EffectiveRowSpacingRule);
        Assert.AreEqual(MathSpacingRule.Single, matrix.EffectiveColumnGapRule);
        Assert.AreEqual(0, matrix.EffectiveRowSpacing);
        Assert.AreEqual(0, matrix.EffectiveColumnGap);
        Assert.AreEqual(0, matrix.EffectiveMinColumnWidth);
        Assert.IsNull(matrix.GetDeclaredColumnAlignment(0));
        Assert.AreEqual(MathHorizontalAlignment.Center, matrix.GetColumnAlignment(1));
    }

    [TestMethod]
    public void Matrix_ColumnWithoutCount_CoversOneColumn()
    {
        MathMatrix matrix = ReadNode<MathMatrix>(
            "<m:m><m:mPr><m:mcs><m:mc><m:mcPr><m:mcJc m:val=\"right\"/></m:mcPr></m:mc><m:mc><m:mcPr><m:count m:val=\"1\"/></m:mcPr></m:mc></m:mcs></m:mPr>"
            + "<m:mr>" + Arg("e", "a") + Arg("e", "b") + "</m:mr></m:m>");

        Assert.AreEqual(MathHorizontalAlignment.Right, matrix.GetDeclaredColumnAlignment(0));
        Assert.IsNull(matrix.GetDeclaredColumnAlignment(1));
    }

    [TestMethod]
    public void Matrix_RaggedRows_ArePaddedWithEmptyCellsWithPS1907()
    {
        MathMatrix matrix = ReadNode<MathMatrix>(
            "<m:m><m:mr>" + Arg("e", "a") + "</m:mr><m:mr>" + Arg("e", "b") + Arg("e", "c") + Arg("e", "d") + "</m:mr><m:mr>" + Arg("e", "e") + Arg("e", "f") + "</m:mr></m:m>",
            out RecordingDiagnosticsSink sink);

        sink.AssertCodes("PS1907");
        Assert.AreEqual(3, matrix.RowCount);
        Assert.AreEqual(3, matrix.ColumnCount);
        Assert.AreEqual("a", TextOf(matrix[0, 0]));
        Assert.IsEmpty(matrix[0, 1].Nodes);
        Assert.IsEmpty(matrix[0, 2].Nodes);
        Assert.AreEqual("b", TextOf(matrix[1, 0]));
        Assert.AreEqual("d", TextOf(matrix[1, 2]));
        Assert.AreEqual("f", TextOf(matrix[2, 1]));
        Assert.IsEmpty(matrix[2, 2].Nodes);
    }

    [TestMethod]
    public void Matrix_RowWithoutCells_IsPaddedWithPS1907()
    {
        MathMatrix matrix = ReadNode<MathMatrix>("<m:m><m:mr>" + Arg("e", "a") + Arg("e", "b") + "</m:mr><m:mr/></m:m>", out RecordingDiagnosticsSink sink);

        sink.AssertCodes("PS1907");
        Assert.AreEqual(2, matrix.RowCount);
        Assert.AreEqual(2, matrix.ColumnCount);
        Assert.IsEmpty(matrix[1, 0].Nodes);
        Assert.IsEmpty(matrix[1, 1].Nodes);
    }

    [TestMethod]
    public void Matrix_WithoutRows_KeepsOneEmptyCellWithPS1907()
    {
        MathMatrix matrix = ReadNode<MathMatrix>("<m:m><m:mPr><m:baseJc m:val=\"top\"/></m:mPr></m:m>", out RecordingDiagnosticsSink sink);

        sink.AssertCodes("PS1907");
        Assert.AreEqual(1, matrix.RowCount);
        Assert.AreEqual(1, matrix.ColumnCount);
        Assert.IsEmpty(matrix[0, 0].Nodes);
        Assert.AreEqual(MathVerticalAlignment.Top, matrix.BaseJustification);
    }

    [TestMethod]
    public void Matrix_ColumnCountsBelowTheColumnCount_LeaveTheRestUndeclaredWithPS1907()
    {
        MathMatrix matrix = ReadNode<MathMatrix>(
            "<m:m><m:mPr><m:mcs><m:mc><m:mcPr><m:count m:val=\"1\"/><m:mcJc m:val=\"left\"/></m:mcPr></m:mc></m:mcs></m:mPr>"
            + "<m:mr>" + Arg("e", "a") + Arg("e", "b") + Arg("e", "c") + "</m:mr></m:m>",
            out RecordingDiagnosticsSink sink);

        sink.AssertCodes("PS1907");
        Assert.AreEqual(MathHorizontalAlignment.Left, matrix.GetDeclaredColumnAlignment(0));
        Assert.IsNull(matrix.GetDeclaredColumnAlignment(1));
        Assert.IsNull(matrix.GetDeclaredColumnAlignment(2));
    }

    [TestMethod]
    public void Matrix_ColumnCountsBeyondTheColumnCount_AreDroppedWithPS1907()
    {
        MathMatrix matrix = ReadNode<MathMatrix>(
            "<m:m><m:mPr><m:mcs><m:mc><m:mcPr><m:count m:val=\"1\"/><m:mcJc m:val=\"right\"/></m:mcPr></m:mc>"
            + "<m:mc><m:mcPr><m:count m:val=\"4\"/><m:mcJc m:val=\"left\"/></m:mcPr></m:mc></m:mcs></m:mPr>"
            + "<m:mr>" + Arg("e", "a") + Arg("e", "b") + "</m:mr></m:m>",
            out RecordingDiagnosticsSink sink);

        sink.AssertCodes("PS1907");
        Assert.AreEqual(2, matrix.ColumnCount);
        Assert.AreEqual(MathHorizontalAlignment.Right, matrix.GetDeclaredColumnAlignment(0));
        Assert.AreEqual(MathHorizontalAlignment.Left, matrix.GetDeclaredColumnAlignment(1));
    }

    [TestMethod]
    public void Matrix_UnknownColumnAlignment_IsKeptWithPS1907()
    {
        MathMatrix matrix = ReadNode<MathMatrix>(
            "<m:m><m:mPr><m:mcs><m:mc><m:mcPr><m:count m:val=\"1\"/><m:mcJc m:val=\"justify\"/></m:mcPr></m:mc></m:mcs></m:mPr><m:mr>" + Arg("e", "a") + "</m:mr></m:m>",
            out RecordingDiagnosticsSink sink);

        sink.AssertCodes("PS1907");
        Assert.AreEqual(MathHorizontalAlignment.Unknown, matrix.GetDeclaredColumnAlignment(0));
        Assert.AreEqual("justify", matrix.GetColumnAlignmentToken(0));
        Assert.AreEqual(MathHorizontalAlignment.Center, matrix.GetColumnAlignment(0));
    }

    [TestMethod]
    [Requirement("FR-MTH-230")]
    public void Matrix_BeyondTheCellLimit_IsKeptAsPreservedInlineWithPS1904()
    {
        // 101 rows of 100 columns is 10,100 cells, more than Math.MaxMatrixCells (10,000).
        var content = new StringBuilder("<m:oMath><m:m>");
        string row = "<m:mr>" + string.Concat(Enumerable.Repeat("<m:e/>", 100)) + "</m:mr>";
        for (int i = 0; i < 101; i++)
        {
            content.Append(row);
        }

        content.Append("</m:m></m:oMath>");

        InlineItem item = Read(content.ToString(), out RecordingDiagnosticsSink sink);

        Assert.IsInstanceOfType<PreservedInline>(item);
        sink.AssertCodes("PS1904");
    }

    [TestMethod]
    [Requirement("FR-MTH-230")]
    public void Matrix_AtTheCellLimit_IsRead()
    {
        var content = new StringBuilder("<m:m>");
        string row = "<m:mr>" + string.Concat(Enumerable.Repeat("<m:e/>", 100)) + "</m:mr>";
        for (int i = 0; i < 100; i++)
        {
            content.Append(row);
        }

        content.Append("</m:m>");

        MathMatrix matrix = ReadNode<MathMatrix>(content.ToString());

        Assert.AreEqual(100, matrix.RowCount);
        Assert.AreEqual(100, matrix.ColumnCount);
    }

    // ---- m:nary -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Nary_ReadsEveryPropertyAndArgument()
    {
        MathNary nary = ReadNode<MathNary>(
            "<m:nary><m:naryPr><m:chr m:val=\"\u2211\"/><m:limLoc m:val=\"subSup\"/><m:grow/><m:subHide m:val=\"1\"/><m:supHide m:val=\"on\"/></m:naryPr>"
            + Arg("sub", "i") + Arg("sup", "n") + Arg("e", "x") + "</m:nary>");

        Assert.AreEqual("\u2211", nary.Operator);
        Assert.AreEqual(MathLimitLocation.SubSuperscript, nary.LimitLocation);
        Assert.IsTrue(nary.Grow);
        Assert.IsTrue(nary.HideSubscript);
        Assert.IsTrue(nary.HideSuperscript);
        Assert.AreEqual("i", TextOf(nary.Subscript));
        Assert.AreEqual("n", TextOf(nary.Superscript));
        Assert.AreEqual("x", TextOf(nary.Base));
    }

    [TestMethod]
    public void Nary_WithoutProperties_IsAnIntegralWithLimitsAsScripts()
    {
        MathNary nary = ReadNode<MathNary>("<m:nary>" + Arg("sub", "0") + Arg("sup", "1") + Arg("e", "f") + "</m:nary>");

        Assert.IsNull(nary.Operator);
        Assert.IsNull(nary.LimitLocation);
        Assert.AreEqual("\u222B", nary.EffectiveOperator);
        Assert.AreEqual(MathLimitLocation.SubSuperscript, nary.EffectiveLimitLocation);
        Assert.IsFalse(nary.EffectiveGrow);
        Assert.IsFalse(nary.EffectiveHideSubscript);
        Assert.IsFalse(nary.EffectiveHideSuperscript);
    }

    [TestMethod]
    public void Nary_SumWithoutLimitLocation_HasItsLimitsUnderAndOver()
    {
        MathNary nary = ReadNode<MathNary>("<m:nary><m:naryPr><m:chr m:val=\"\u2211\"/></m:naryPr>" + Arg("sub", "i") + Arg("sup", "n") + Arg("e", "x") + "</m:nary>");

        Assert.IsNull(nary.LimitLocation);
        Assert.AreEqual(MathLimitLocation.UnderOver, nary.EffectiveLimitLocation);
    }

    [TestMethod]
    public void Nary_UnknownLimitLocation_IsKeptWithPS1907()
    {
        MathNary nary = ReadNode<MathNary>("<m:nary><m:naryPr><m:limLoc m:val=\"side\"/></m:naryPr>" + Arg("sub", "i") + Arg("sup", "n") + Arg("e", "x") + "</m:nary>", out RecordingDiagnosticsSink sink);

        sink.AssertCodes("PS1907");
        Assert.AreEqual(MathLimitLocation.Unknown, nary.LimitLocation);
        Assert.AreEqual("side", nary.LimitLocationToken);
    }

    // ---- m:phant ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Phantom_ReadsEveryFlag()
    {
        MathPhantom phantom = ReadNode<MathPhantom>(
            "<m:phant><m:phantPr><m:show m:val=\"0\"/><m:zeroWid/><m:zeroAsc m:val=\"true\"/><m:zeroDesc m:val=\"1\"/><m:transp/></m:phantPr>" + Arg("e", "x") + "</m:phant>");

        Assert.IsFalse(phantom.Show);
        Assert.IsTrue(phantom.ZeroWidth);
        Assert.IsTrue(phantom.ZeroAscent);
        Assert.IsTrue(phantom.ZeroDescent);
        Assert.IsTrue(phantom.Transparent);
        Assert.AreEqual("x", TextOf(phantom.Base));
    }

    [TestMethod]
    public void Phantom_WithoutProperties_IsShownAndTheRestOff()
    {
        MathPhantom phantom = ReadNode<MathPhantom>("<m:phant>" + Arg("e", "x") + "</m:phant>");

        Assert.IsNull(phantom.Show);
        Assert.IsTrue(phantom.EffectiveShow);
        Assert.IsFalse(phantom.EffectiveZeroWidth || phantom.EffectiveZeroAscent || phantom.EffectiveZeroDescent || phantom.EffectiveTransparent);
    }

    // ---- m:rad ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Radical_ReadsHideDegreeDegreeAndBase()
    {
        MathRadical radical = ReadNode<MathRadical>("<m:rad><m:radPr><m:degHide m:val=\"1\"/></m:radPr><m:deg/>" + Arg("e", "2") + "</m:rad>");

        Assert.IsTrue(radical.HideDegree);
        Assert.IsEmpty(radical.Degree.Nodes);
        Assert.AreEqual("2", TextOf(radical.Base));
    }

    [TestMethod]
    public void Radical_WithoutProperties_ShowsItsDegree()
    {
        MathRadical radical = ReadNode<MathRadical>("<m:rad>" + Arg("deg", "3") + Arg("e", "x") + "</m:rad>");

        Assert.IsNull(radical.HideDegree);
        Assert.IsFalse(radical.EffectiveHideDegree);
        Assert.AreEqual("3", TextOf(radical.Degree));
    }

    // ---- scripts ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void PreSubSuperscript_ReadsItsArguments()
    {
        MathPreSubSuperscript scripts = ReadNode<MathPreSubSuperscript>("<m:sPre><m:sPrePr><m:ctrlPr><a:rPr i=\"1\"/></m:ctrlPr></m:sPrePr>" + Arg("sub", "1") + Arg("sup", "2") + Arg("e", "X") + "</m:sPre>");

        Assert.AreEqual("1", TextOf(scripts.Subscript));
        Assert.AreEqual("2", TextOf(scripts.Superscript));
        Assert.AreEqual("X", TextOf(scripts.Base));
        Assert.IsTrue(scripts.ControlProperties!.Italic);
    }

    [TestMethod]
    public void Subscript_ReadsItsArguments()
    {
        MathSubscript script = ReadNode<MathSubscript>("<m:sSub><m:sSubPr><m:ctrlPr><a:rPr b=\"1\"/></m:ctrlPr></m:sSubPr>" + Arg("e", "x") + Arg("sub", "i") + "</m:sSub>");

        Assert.AreEqual("x", TextOf(script.Base));
        Assert.AreEqual("i", TextOf(script.Subscript));
        Assert.IsTrue(script.ControlProperties!.Bold);
    }

    [TestMethod]
    public void Superscript_ReadsItsArguments()
    {
        MathSuperscript script = ReadNode<MathSuperscript>("<m:sSup><m:sSupPr><m:ctrlPr><a:rPr b=\"1\"/></m:ctrlPr></m:sSupPr>" + Arg("e", "x") + Arg("sup", "2") + "</m:sSup>");

        Assert.AreEqual("x", TextOf(script.Base));
        Assert.AreEqual("2", TextOf(script.Superscript));
        Assert.IsTrue(script.ControlProperties!.Bold);
    }

    [TestMethod]
    public void SubSuperscript_ReadsAlignScriptsAndItsArguments()
    {
        MathSubSuperscript scripts = ReadNode<MathSubSuperscript>("<m:sSubSup><m:sSubSupPr><m:alnScr/></m:sSubSupPr>" + Arg("e", "x") + Arg("sub", "i") + Arg("sup", "2") + "</m:sSubSup>");

        Assert.IsTrue(scripts.AlignScripts);
        Assert.AreEqual("x", TextOf(scripts.Base));
        Assert.AreEqual("i", TextOf(scripts.Subscript));
        Assert.AreEqual("2", TextOf(scripts.Superscript));
    }

    [TestMethod]
    public void SubSuperscript_WithoutProperties_DoesNotAlignScripts()
    {
        MathSubSuperscript scripts = ReadNode<MathSubSuperscript>("<m:sSubSup>" + Arg("e", "x") + Arg("sub", "i") + Arg("sup", "2") + "</m:sSubSup>");

        Assert.IsNull(scripts.AlignScripts);
        Assert.IsFalse(scripts.EffectiveAlignScripts);
    }

    // ---- repairs and shared behaviour -------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("limLow", "e lim")]
    [DataRow("limUpp", "e lim")]
    [DataRow("nary", "sub sup e")]
    [DataRow("phant", "e")]
    [DataRow("rad", "deg e")]
    [DataRow("sPre", "sub sup e")]
    [DataRow("sSub", "e sub")]
    [DataRow("sSup", "e sup")]
    [DataRow("sSubSup", "e sub sup")]
    public void EveryStructure_MissingEachArgument_IsRepairedWithAnEmptyArgumentAndPS1907(string name, string arguments)
    {
        string[] names = arguments.Split(' ');
        for (int missing = 0; missing < names.Length; missing++)
        {
            string present = string.Concat(names.Where((_, i) => i != missing).Select(static argument => Arg(argument, "x")));

            MathNode node = ReadNode<MathNode>("<m:" + name + ">" + present + "</m:" + name + ">", out RecordingDiagnosticsSink sink);

            sink.AssertCodes("PS1907");
            sink.AssertSeverity("PS1907", DiagnosticSeverity.Warning);
            var collected = new List<MathArgument>();
            node.CollectArguments(collected);
            Assert.HasCount(names.Length, collected);
            Assert.AreEqual(names.Length - 1, collected.Count(static argument => argument.Nodes.Count == 1), name + " without m:" + names[missing]);
        }
    }

    [TestMethod]
    [DataRow("limLow", 2)]
    [DataRow("limUpp", 2)]
    [DataRow("m", 1)]
    [DataRow("nary", 3)]
    [DataRow("phant", 1)]
    [DataRow("rad", 2)]
    [DataRow("sPre", 3)]
    [DataRow("sSub", 2)]
    [DataRow("sSup", 2)]
    [DataRow("sSubSup", 3)]
    public void EveryStructure_Empty_IsRepairedWithOnePS1907ForEachArgument(string name, int reports)
    {
        _ = ReadNode<MathNode>("<m:" + name + "/>", out RecordingDiagnosticsSink sink);

        sink.AssertCount("PS1907", reports);
    }

    [TestMethod]
    [Requirement("FR-MTH-008")]
    public void StructuresBeyondTheNestingLimit_AreKeptAsPreservedInlineWithPS1904()
    {
        // 65 nested radicals: one level more than Math.MaxNestingDepth (64).
        string xml = string.Concat(Enumerable.Repeat("<m:rad><m:deg/><m:e>", 65)) + Run("x") + string.Concat(Enumerable.Repeat("</m:e></m:rad>", 65));

        InlineItem item = Read("<m:oMath>" + xml + "</m:oMath>", out RecordingDiagnosticsSink sink);

        Assert.IsInstanceOfType<PreservedInline>(item);
        sink.AssertCodes("PS1904");
    }

    [TestMethod]
    [Requirement("FR-MTH-008")]
    public void StructuresAtTheNestingLimit_AreRead_WithTheirRuns()
    {
        string xml = string.Concat(Enumerable.Repeat("<m:sSub><m:e>", 64)) + Run("x") + string.Concat(Enumerable.Repeat("</m:e><m:sub/></m:sSub>", 64));

        MathNode node = ReadNode<MathNode>(xml);

        int depth = 0;
        while (node is MathSubscript script)
        {
            depth++;
            node = script.Base.Nodes.Single();
        }

        Assert.AreEqual(64, depth);
        Assert.AreEqual("x", ((MathRun)node).Text);
    }
}
