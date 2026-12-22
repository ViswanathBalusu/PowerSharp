// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.SmartArt;
using PowerSharp.Tests.Formats.Pptx.SmartArt;

namespace PowerSharp.Tests.SmartArt.Definitions;

[TestClass]
public sealed class DefinitionValidationTests
{
    private static DefinitionValidationFinding Single(string children)
    {
        DefinitionValidationResult result = DefinitionXml.Read("<dgm:layoutNode name=\"root\">" + children + "</dgm:layoutNode>")!.Validate();
        Assert.IsFalse(result.IsValid);
        Assert.HasCount(1, result.Findings);
        return result.Findings[0];
    }

    [TestMethod]
    public void CleanDefinition_HasNoFindings()
    {
        DefinitionValidationResult result = DefinitionXml.Read(
            """
            <dgm:layoutNode name="root">
              <dgm:alg type="lin"><dgm:param type="linDir" val="fromR"/></dgm:alg>
              <dgm:constrLst><dgm:constr type="w" for="ch" forName="box" refType="w" refForName="root"/></dgm:constrLst>
              <dgm:forEach name="items"><dgm:layoutNode name="gap"/></dgm:forEach>
              <dgm:choose>
                <dgm:if func="cnt" op="equ" val="1"><dgm:layoutNode name="box"/></dgm:if>
                <dgm:else><dgm:layoutNode name="box"/></dgm:else>
              </dgm:choose>
              <dgm:forEach ref="items"/>
            </dgm:layoutNode>
            """)!.Validate();

        Assert.IsTrue(result.IsValid, result.Findings.Count > 0 ? result.Findings[0].Message : null);
    }

    [TestMethod]
    public void UnresolvedReference()
    {
        DefinitionValidationFinding finding = Single("<dgm:forEach ref=\"nothing\"/>");

        Assert.AreEqual(DefinitionValidationKind.UnresolvedForEachReference, finding.Kind);
        Assert.AreEqual("layoutDef/layoutNode[@name='root']/forEach[1]", finding.Path);
    }

    [TestMethod]
    public void DuplicateName()
    {
        DefinitionValidationFinding finding = Single(
            "<dgm:choose><dgm:if func=\"cnt\" op=\"equ\" val=\"1\"><dgm:layoutNode name=\"a\"/></dgm:if></dgm:choose><dgm:layoutNode name=\"a\"/>");

        Assert.AreEqual(DefinitionValidationKind.DuplicateLayoutNodeName, finding.Kind);
        Assert.AreEqual("layoutDef/layoutNode[@name='root']/layoutNode[@name='a']", finding.Path);
    }

    [TestMethod]
    public void UnknownAlgorithm()
    {
        DefinitionValidationFinding finding = Single("<dgm:alg type=\"spiral\"/>");

        Assert.AreEqual(DefinitionValidationKind.UnknownAlgorithm, finding.Kind);
        Assert.AreEqual("layoutDef/layoutNode[@name='root']/alg[1]", finding.Path);
    }

    [TestMethod]
    [DataRow("grDir")]
    [DataRow("notAParameter")]
    public void InvalidParameter(string parameter)
    {
        DefinitionValidationFinding finding = Single("<dgm:alg type=\"lin\"><dgm:param type=\"" + parameter + "\" val=\"tL\"/></dgm:alg>");

        Assert.AreEqual(DefinitionValidationKind.InvalidParameter, finding.Kind);
        Assert.AreEqual("layoutDef/layoutNode[@name='root']/alg[1]/param[1]", finding.Path);
        StringAssert.Contains(finding.Message, parameter);
    }

    [TestMethod]
    [DataRow("<dgm:constrLst><dgm:constr type=\"w\" forName=\"gone\"/></dgm:constrLst>", "constrLst[1]/constr[1]/@forName")]
    [DataRow("<dgm:constrLst><dgm:constr type=\"w\" refForName=\"gone\"/></dgm:constrLst>", "constrLst[1]/constr[1]/@refForName")]
    [DataRow("<dgm:ruleLst><dgm:rule type=\"w\" forName=\"gone\"/></dgm:ruleLst>", "ruleLst[1]/rule[1]/@forName")]
    public void UnknownName(string xml, string path)
    {
        DefinitionValidationFinding finding = Single(xml);

        Assert.AreEqual(DefinitionValidationKind.UnknownConstraintName, finding.Kind);
        Assert.AreEqual("layoutDef/layoutNode[@name='root']/" + path, finding.Path);
    }
}
