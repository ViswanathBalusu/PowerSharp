// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Omml;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Testing;
using static PowerSharp.Tests.Formats.Pptx.Omml.OmmlReadHarness;

namespace PowerSharp.Tests.Formats.Pptx.Omml;

/// <summary>
/// One test per row of the PowerPoint deviation register (spec 19 section 6.9, T19.02.06). The evidence is in <c>docs/research/math/powerpoint-math-storage.md</c>:
/// [MS-OI29500] entries of ECMA-376-1 section 22.1 and observations of files saved by PowerPoint 16.0 build 20625. The inputs here are written by hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-MTH-011")]
public sealed class MathDeviationTests
{
    [TestMethod]
    public void Row01_MathematicalAlphanumericsInTextAreKeptVerbatim()
    {
        // U+1D465 MATHEMATICAL ITALIC SMALL X, as PowerPoint stores a typed "x".
        MathRun run = ReadNode<MathRun>(Run("\U0001D465"));

        Assert.AreEqual("\U0001D465", run.Text);
    }

    [TestMethod]
    public void Row02_DrawingRunPropertiesAreRead()
    {
        MathRun run = ReadNode<MathRun>("<m:r><a:rPr i=\"1\"/><m:t>x</m:t></m:r>");

        Assert.IsTrue(run.DrawingProperties!.Italic);
    }

    [TestMethod]
    public void Row03_TheDrawingMathNamespaceOfTheChoiceIsUnderstoodByTheMathReader()
    {
        Assert.IsTrue(MathReader.WithMathNamespaces(PptxUnderstoodNamespaces.MceOptions).Understood.IsUnderstood(A14));
    }

    [TestMethod]
    public void Row04_AbsentLimitLocationResolvesByOperatorAndStaysUndeclared()
    {
        MathNary integral = ReadNode<MathNary>("<m:nary><m:sub/><m:sup/><m:e/></m:nary>");
        MathNary sum = ReadNode<MathNary>("<m:nary><m:naryPr><m:chr m:val=\"\u2211\"/></m:naryPr><m:sub/><m:sup/><m:e/></m:nary>");

        Assert.IsNull(integral.LimitLocation);
        Assert.IsNull(sum.LimitLocation);
        Assert.AreEqual(MathLimitLocation.SubSuperscript, integral.EffectiveLimitLocation);
        Assert.AreEqual(MathLimitLocation.UnderOver, sum.EffectiveLimitLocation);
    }

    [TestMethod]
    public void Row05_WrappingIsLayoutOnlyAndAddsNoBreakToTheModel()
    {
        MathZone zone = ReadZone(string.Concat(Enumerable.Repeat(Run("x") + Run("+"), 30)), out _);

        Assert.IsTrue(zone.Nodes.OfType<MathRun>().All(run => run.Properties.Break is null));
    }

    [TestMethod]
    public void Row06_ItalicCapitalGreekIsKeptVerbatim()
    {
        // U+1D6E4 MATHEMATICAL ITALIC CAPITAL GAMMA, as PowerPoint stores a typed capital gamma.
        MathRun run = ReadNode<MathRun>(Run("\U0001D6E4"));

        Assert.AreEqual("\U0001D6E4", run.Text);
    }

    [TestMethod]
    public void Row07_UnderOverLimitsDeclaredInAnInlineZoneAreKept()
    {
        MathNary sum = ReadNode<MathNary>("<m:nary><m:naryPr><m:chr m:val=\"\u2211\"/><m:limLoc m:val=\"undOvr\"/></m:naryPr><m:sub/><m:sup/><m:e/></m:nary>");

        Assert.AreEqual(MathLimitLocation.UnderOver, sum.LimitLocation);
    }

    [TestMethod]
    public void Row08_AbsentBarPositionIsBottom()
    {
        MathBar bar = ReadNode<MathBar>("<m:bar><m:e/></m:bar>");
        MathGroupCharacter group = ReadNode<MathGroupCharacter>("<m:groupChr><m:e/></m:groupChr>");

        Assert.AreEqual(MathVerticalPosition.Bottom, bar.EffectivePosition);
        Assert.AreEqual(MathVerticalPosition.Bottom, group.EffectivePosition);
    }

    [TestMethod]
    public void Row09_AbsentNoBreakIsOn()
    {
        MathBox box = ReadNode<MathBox>("<m:box><m:e/></m:box>");

        Assert.IsNull(box.NoBreak);
        Assert.IsTrue(box.EffectiveNoBreak);
    }

    [TestMethod]
    public void Row10_AbsentJustificationIsCenteredAsGroup()
    {
        Assert.AreEqual(MathJustification.CenterGroup, new MathParagraph().EffectiveJustification);
    }

    [TestMethod]
    public void Row11_SuperscriptObjectIsASuperscriptDespiteTheProseOfTheStandard()
    {
        MathSuperscript script = ReadNode<MathSuperscript>("<m:sSup>" + Arg("e", "x") + Arg("sup", "2") + "</m:sSup>");

        Assert.AreEqual("2", TextOf(script.Superscript));
    }

    [TestMethod]
    public void Row12_AttributesThatWordRequiresMayBeAbsent()
    {
        MathRun run = ReadNode<MathRun>("<m:r><m:rPr><m:scr/><m:sty/></m:rPr><m:t>x</m:t></m:r>", out _);

        Assert.AreEqual("x", run.Text);
        Assert.AreEqual(MathScript.Roman, run.Properties.EffectiveScript);
    }

    [TestMethod]
    public void Row13_WordColumnLimitIsNotEnforced()
    {
        string row = "<m:mr>" + string.Concat(Enumerable.Repeat(Arg("e", "1"), 65)) + "</m:mr>";

        MathMatrix matrix = ReadNode<MathMatrix>("<m:m>" + row + "</m:m>", out _);

        Assert.AreEqual(65, matrix.ColumnCount);
    }

    [TestMethod]
    public void Row14_SpacesInMathTextAreKeptWithoutXmlSpace()
    {
        MathRun run = ReadNode<MathRun>(Run(" x "), out _);

        Assert.AreEqual(" x ", run.Text);
    }

    [TestMethod]
    public void Row15_NoDocumentDefaultJustificationIsApplied()
    {
        var item = (MathItem)Read("<m:oMathPara><m:oMath>" + Run("x") + "</m:oMath></m:oMathPara>", out _);
        var paragraph = (MathParagraph)item.Content;

        Assert.IsNull(paragraph.Justification);
    }

    [TestMethod]
    public void Row16_AManualBreakOnARunThatDoesNotStartWithAnOperatorIsKept()
    {
        MathRun run = ReadNode<MathRun>("<m:r><m:rPr><m:brk/></m:rPr><m:t>x</m:t></m:r>", out _);

        Assert.IsNotNull(run.Properties.Break);
    }
}
