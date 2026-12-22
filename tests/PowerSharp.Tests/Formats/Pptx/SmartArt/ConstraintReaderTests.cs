// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.SmartArt;

namespace PowerSharp.Tests.Formats.Pptx.SmartArt;

[TestClass]
public sealed class ConstraintReaderTests
{
    [TestMethod]
    public void Constraints_LoadEveryAttributeAndTheDefaults()
    {
        LayoutNode root = DefinitionXml.ReadRoot(
            """
            <dgm:constrLst>
              <dgm:constr type="w"/>
              <dgm:constr type="h" for="ch" forName="a" ptType="node" refType="w" refFor="des" refForName="b" refPtType="sibTrans" op="lte" val="2.5" fact="0.5"/>
            </dgm:constrLst>
            """);

        var list = (ConstraintListElement)root.Children[0];
        Assert.AreEqual(new Constraint(ConstraintType.Width), list.Constraints[0]);
        Assert.AreEqual(
            new Constraint(
                ConstraintType.Height, ConstraintRelationship.Child, "a", ElementTypeFilter.Node, ConstraintType.Width,
                ConstraintRelationship.Descendant, "b", ElementTypeFilter.SiblingTransition, BoolOperator.LessThanOrEqual, 2.5, 0.5),
            list.Constraints[1]);
    }

    [TestMethod]
    public void Rules_LoadInfinityAndNaN()
    {
        LayoutNode root = DefinitionXml.ReadRoot(
            """<dgm:ruleLst><dgm:rule type="primFontSz" val="INF" fact="NaN"/><dgm:rule type="h" for="des" forName="a" ptType="asst" max="-INF" fact="2" val="oops"/></dgm:ruleLst>""");

        var list = (RuleListElement)root.Children[0];
        Assert.AreEqual(double.PositiveInfinity, list.Rules[0].Value);
        Assert.IsTrue(double.IsNaN(list.Rules[0].Factor));
        Assert.IsTrue(double.IsNaN(list.Rules[0].Max));
        Assert.AreEqual(ConstraintRelationship.Descendant, list.Rules[1].For);
        Assert.AreEqual(ElementTypeFilter.Assistant, list.Rules[1].PointType);
        Assert.AreEqual(double.NegativeInfinity, list.Rules[1].Max);
        Assert.AreEqual(2.0, list.Rules[1].Factor);
        Assert.IsTrue(double.IsNaN(list.Rules[1].Value));
        Assert.AreEqual("oops", list.Rules[1].Preservation.RawValues["val"]);
    }

    [TestMethod]
    public void Variables_AllNineAndTheirDefaults()
    {
        LayoutNode root = DefinitionXml.ReadRoot(
            """
            <dgm:varLst><dgm:orgChart val="1"/><dgm:chMax val="3"/><dgm:chPref val="2"/><dgm:bulletEnabled val="true"/><dgm:dir val="rev"/>
              <dgm:hierBranch val="hang"/><dgm:animOne val="branch"/><dgm:animLvl val="ctr"/><dgm:resizeHandles val="exact"/></dgm:varLst>
            <dgm:varLst><dgm:orgChart/><dgm:chMax/><dgm:chPref/><dgm:bulletEnabled/><dgm:dir/><dgm:hierBranch/><dgm:animOne/><dgm:animLvl/><dgm:resizeHandles/></dgm:varLst>
            <dgm:varLst><dgm:dir val="up" more="1"/></dgm:varLst>
            """);

        Assert.AreEqual(
            new LayoutVariables(true, 3, 2, true, LayoutDirection.Reversed, OrgChartBranchStyle.BothHanging, AnimateOne.Branch, AnimateLevel.Center, ResizeHandles.Exact),
            ((VariableListElement)root.Children[0]).Variables);
        Assert.AreEqual(
            new LayoutVariables(false, -1, -1, false, LayoutDirection.Normal, OrgChartBranchStyle.Standard, AnimateOne.One, AnimateLevel.None, ResizeHandles.Relative),
            ((VariableListElement)root.Children[1]).Variables);
        var third = (VariableListElement)root.Children[2];
        Assert.IsNull(third.Variables.OrgChart);
        Assert.AreEqual(LayoutDirection.Unknown, third.Variables.Direction);
        Assert.AreEqual("up", third.Preservation.RawValues["dir/val"]);
        Assert.HasCount(1, third.Preservation.Payloads);
        Assert.AreEqual("more", third.Preservation.Payloads[0].LocalName);
    }
}
