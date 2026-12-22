// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.SmartArt;

namespace PowerSharp.Tests.SmartArt.Definitions;

[TestClass]
public sealed class DefinitionEnumTests
{
    [TestMethod]
    public void EveryToken_OfTheSchema_RoundTrips()
    {
        Check<AlgorithmType>("composite conn cycle hierChild hierRoot pyra lin sp tx snake");
        Check<ChildOrder>("b t");
        Check<OutputShapeType>("none conn");
        Check<ParameterId>("horzAlign vertAlign chDir chAlign secChAlign linDir secLinDir stElem bendPt connRout begSty endSty dim rotPath ctrShpMap nodeHorzAlign nodeVertAlign fallback txDir pyraAcctPos pyraAcctTxMar txBlDir txAnchorHorz txAnchorVert txAnchorHorzCh txAnchorVertCh parTxLTRAlign parTxRTLAlign shpTxLTRAlignCh shpTxRTLAlignCh autoTxRot grDir flowDir contDir bkpt off hierAlign bkPtFixedVal stBulletLvl stAng spanAng ar lnSpPar lnSpAfParP lnSpCh lnSpAfChP rtShortDist alignTx pyraLvlNode pyraAcctBkgdNode pyraAcctTxNode srcNode dstNode begPts endPts");
        Check<ConstraintType>("none alignOff begMarg bendDist begPad b bMarg bOff ctrX ctrXOff ctrY ctrYOff connDist diam endMarg endPad h hArH hOff l lMarg lOff r rMarg rOff primFontSz pyraAcctRatio secFontSz sibSp secSibSp sp stemThick t tMarg tOff userA userB userC userD userE userF userG userH userI userJ userK userL userM userN userO userP userQ userR userS userT userU userV userW userX userY userZ w wArH wOff");
        Check<ConstraintRelationship>("self ch des");
        Check<BoolOperator>("none equ gte lte");
        Check<AxisType>("self ch des desOrSelf par ancst ancstOrSelf followSib precedSib follow preced root none");
        Check<ElementTypeFilter>("all doc node norm nonNorm asst nonAsst parTrans pres sibTrans");
        Check<FunctionType>("cnt pos revPos posEven posOdd var depth maxDepth");
        Check<FunctionOperator>("equ neq gt lt gte lte");
        Check<LayoutVariableKind>("none orgChart chMax chPref bulEnabled dir hierBranch animOne animLvl resizeHandles");
        Check<LayoutDirection>("norm rev");
        Check<OrgChartBranchStyle>("std hang l r init");
        Check<AnimateOne>("none one branch");
        Check<AnimateLevel>("none lvl ctr");
        Check<ResizeHandles>("exact rel");
        Check<DiagramHorizontalAlignment>("l ctr r none");
        Check<DiagramVerticalAlignment>("t mid b none");
        Check<DiagramChildDirection>("horz vert");
        Check<DiagramChildAlignment>("t b l r");
        Check<DiagramSecondaryChildAlignment>("none t b l r");
        Check<DiagramLinearDirection>("fromL fromR fromT fromB");
        Check<DiagramSecondaryLinearDirection>("none fromL fromR fromT fromB");
        Check<DiagramStartingElement>("node trans");
        Check<DiagramRotationPath>("none alongPath");
        Check<DiagramCenterShapeMapping>("none fNode");
        Check<DiagramBendPoint>("beg def end");
        Check<DiagramConnectorRouting>("stra bend curve longCurve");
        Check<DiagramArrowheadStyle>("auto arr noArr");
        Check<DiagramConnectorDimension>("1D 2D cust");
        Check<DiagramConnectorPoint>("auto bCtr ctr midL midR tCtr bL bR tL tR radial");
        Check<DiagramNodeHorizontalAlignment>("l ctr r");
        Check<DiagramNodeVerticalAlignment>("t mid b");
        Check<DiagramFallbackDimension>("1D 2D");
        Check<DiagramTextDirection>("fromT fromB");
        Check<DiagramPyramidAccentPosition>("bef aft");
        Check<DiagramPyramidAccentTextMargin>("step stack");
        Check<DiagramTextBlockDirection>("horz vert");
        Check<DiagramTextAnchorHorizontal>("none ctr");
        Check<DiagramTextAnchorVertical>("t mid b");
        Check<DiagramTextAlignment>("l ctr r");
        Check<DiagramAutoTextRotation>("none upr grav");
        Check<DiagramGrowDirection>("tL tR bL bR");
        Check<DiagramFlowDirection>("row col");
        Check<DiagramContinueDirection>("revDir sameDir");
        Check<DiagramBreakpoint>("endCnv bal fixed");
        Check<DiagramOffset>("ctr off");
        Check<DiagramHierarchyAlignment>("tL tR tCtrCh tCtrDes bL bR bCtrCh bCtrDes lT lB lCtrCh lCtrDes rT rB rCtrCh rCtrDes");
        Check<ColorApplicationMethod>("span cycle repeat");
        Check<HueDirection>("cw ccw");
    }

    [TestMethod]
    [DataRow("notAToken")]
    [DataRow("Composite")]
    [DataRow("COMPOSITE")]
    [DataRow(" composite")]
    [DataRow("")]
    public void UnknownToken_OrOtherCasing_IsUnknown(string token)
    {
        Assert.AreEqual(AlgorithmType.Unknown, DiagramTokens.Parse<AlgorithmType>(token));
    }

    [TestMethod]
    public void UnknownMember_HasNoToken()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DiagramTokens.ToToken(AxisType.Unknown));
    }

    [TestMethod]
    public void List_KeepsOneEntryPerStep()
    {
        CollectionAssert.AreEqual(
            new[] { AxisType.Child, AxisType.Unknown, AxisType.Self },
            DiagramTokens.ParseList<AxisType>(" ch  Ch\tself "));
    }

    private static void Check<TEnum>(string tokens)
        where TEnum : unmanaged, Enum
    {
        string[] expected = tokens.Split(' ');
        TEnum[] members = Enum.GetValues<TEnum>();
        Assert.HasCount(expected.Length + 1, members, typeof(TEnum).Name);
        Assert.AreEqual("Unknown", members[^1].ToString());
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(members[i], DiagramTokens.Parse<TEnum>(expected[i]), expected[i]);
            Assert.AreEqual(expected[i], DiagramTokens.ToToken(members[i]));
        }
    }
}
