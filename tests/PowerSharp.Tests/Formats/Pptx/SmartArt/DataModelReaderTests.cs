// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Formats.Pptx.SmartArt;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-SMA-020")]
[Requirement("SR-SMA-021")]
[Requirement("SR-SMA-022")]
[Requirement("SR-SMA-023")]
[Requirement("SR-SMA-024")]
[Requirement("SR-SMA-025")]
[Requirement("SR-SMA-026")]
[Requirement("SR-SMA-027")]
public sealed class DataModelReaderTests
{
    [TestMethod]
    public void PropertySet_HasEveryAttribute()
    {
        PointPropertySet set = ReadPoint(
            "<dgm:prSet presAssocID=\"{A}\" presName=\"node\" presStyleLbl=\"node1\" presStyleIdx=\"2\" presStyleCnt=\"5\" loTypeId=\"lo\" loCatId=\"list\" qsTypeId=\"qs\" qsCatId=\"simple\""
            + " csTypeId=\"cs\" csCatId=\"accent1\" coherent3DOff=\"1\" phldrT=\"[Text]\" phldr=\"0\" custAng=\"5400000\" custFlipVert=\"1\" custFlipHor=\"0\" custSzX=\"100\" custSzY=\"-200\""
            + " custScaleX=\"150000\" custScaleY=\"50%\" custT=\"1\" custLinFactX=\"1\" custLinFactY=\"-2\" custLinFactNeighborX=\"3\" custLinFactNeighborY=\"-4\" custRadScaleRad=\"99000\""
            + " custRadScaleInc=\"-6\"/>").PropertySet!;

        Assert.AreEqual(("{A}", "node", "node1", 2, 5), (set.PresentationAssociationId, set.PresentationName, set.StyleLabel, set.StyleIndex, set.StyleCount));
        Assert.AreEqual(("lo", "list", "qs", "simple", "cs", "accent1"), (set.LayoutTypeId, set.LayoutCategoryId, set.QuickStyleTypeId, set.QuickStyleCategoryId, set.ColorsTypeId, set.ColorsCategoryId));
        Assert.AreEqual((true, "[Text]", false), (set.Coherent3DOff, set.PlaceholderText, set.IsPlaceholder));
        Assert.AreEqual(
            new PointCustomPlacement
            {
                Angle = 5_400_000,
                FlipVertical = true,
                FlipHorizontal = false,
                SizeX = 100,
                SizeY = -200,
                ScaleX = 150_000,
                ScaleY = 50_000,
                CustomText = true,
                LinearFactorX = 1,
                LinearFactorY = -2,
                NeighborFactorX = 3,
                NeighborFactorY = -4,
                RadialScale = 99_000,
                RadialIncrement = -6,
            },
            set.CustomPlacement);
        Assert.IsFalse(set.HasPreserved);
    }

    [TestMethod]
    public void AbsentAttributes_StayAbsent_AndInvalidOnesAreKept()
    {
        SmartArtPoint point = ReadPoint("<dgm:prSet presStyleIdx=\"many\" future=\"1\"/>");
        PointPropertySet set = point.PropertySet!;

        Assert.IsNull(set.StyleIndex);
        Assert.IsNull(set.StyleCount);
        Assert.IsNull(set.IsPlaceholder);
        Assert.IsNull(set.CustomPlacement);
        Assert.AreEqual("future presStyleIdx", string.Join(' ', set.Preserved.Select(static payload => payload.LocalName).Order()));
        Assert.IsNull(point.TypeToken);
        Assert.IsNull(point.ConnectionId);
        Assert.IsNull(point.ShapeProperties);
        Assert.IsNull(point.TextBody);
    }

    [TestMethod]
    public void LayoutVariablesAndStyle_AreRead()
    {
        PointPropertySet set = ReadPoint(
            "<dgm:prSet><dgm:presLayoutVars><dgm:orgChart val=\"1\"/><dgm:chMax/><dgm:dir val=\"rev\"/><x:other/></dgm:presLayoutVars>"
            + "<dgm:style><a:lnRef idx=\"2\"><a:schemeClr val=\"accent1\"/></a:lnRef><a:fillRef idx=\"1\"/><a:effectRef idx=\"0\"/><a:fontRef idx=\"minor\"/></dgm:style></dgm:prSet>").PropertySet!;

        Assert.AreEqual("orgChart=1 chMax= dir=rev", string.Join(' ', set.LayoutVariables!.Variables.Select(static variable => variable.Name + "=" + variable.Value)));
        Assert.HasCount(1, set.LayoutVariables.Preserved);
        Assert.AreEqual(2, set.Style!.Line.Index);
        Assert.AreEqual(ThemeFontCollectionIndex.Minor, set.Style.Font.Collection);
    }

    [TestMethod]
    public void ShapePropertiesAndText_AreRead()
    {
        SmartArtPoint point = ReadPoint(
            "<dgm:spPr bwMode=\"auto\"><a:xfrm rot=\"60000\"><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/></a:xfrm><a:prstGeom prst=\"ellipse\"><a:avLst/></a:prstGeom>"
            + "<a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill><a:ln w=\"12700\"/><x:other/></dgm:spPr>"
            + "<dgm:t><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>Alpha</a:t></a:r></a:p></dgm:t><dgm:extLst><a:ext uri=\"urn:x\"><x:ext/></a:ext></dgm:extLst>",
            "type=\"asst\" cxnId=\"9\"");

        SmartArtShapeProperties shape = point.ShapeProperties!;
        Assert.AreEqual((1L, 4L), (shape.Transform!.Offset!.Value.X.Emu, shape.Transform.Extent!.Value.Height.Emu));
        Assert.IsInstanceOfType<PresetGeometry>(shape.Geometry);
        Assert.AreEqual(BlackWhiteMode.Automatic, shape.BlackWhiteMode);
        Assert.IsInstanceOfType<SolidFill>(shape.Fill);
        Assert.AreEqual(12_700, shape.Line!.Width!.Value.Emu);
        Assert.HasCount(1, shape.Format.Preserved);
        Assert.AreEqual("Alpha", point.TextBody!.GetPlainText());
        Assert.AreEqual((PointType.Assistant, "9"), (point.Type, point.ConnectionId));
        Assert.AreEqual("urn:x", point.Preserved.Single().ExtensionUri);
    }

    [TestMethod]
    public void EmptyTextBody_IsEmptyText_AndNotAbsent()
    {
        SmartArtPoint point = ReadPoint("<dgm:t><a:bodyPr/><a:lstStyle/><a:p><a:endParaRPr lang=\"en-US\"/></a:p></dgm:t>");

        Assert.AreEqual(string.Empty, point.TextBody!.GetPlainText());
        Assert.HasCount(1, point.TextBody.Paragraphs);
    }

    [TestMethod]
    public void UnknownPointType_KeepsItsToken_AndIsNoNode()
    {
        SmartArtDiagram diagram = Load("<dgm:ptLst><dgm:pt modelId=\"0\" type=\"doc\"/><dgm:pt modelId=\"1\" type=\"future\"/><x:between/><dgm:pt modelId=\"2\"/></dgm:ptLst>");
        SmartArtPoint point = diagram.Data.Points[1];

        Assert.AreEqual((PointType.Unknown, "future"), (point.Type, point.TypeToken));
        Assert.IsEmpty(diagram.Nodes);
        Assert.AreEqual(PreservedAnchor.BeforeChild(2), diagram.Data.PointList.Preserved.Single().Anchor);
    }

    [TestMethod]
    public void DamagedModel_LosesNothing()
    {
        SmartArtDiagram diagram = Load("<dgm:ptLst><dgm:pt/><dgm:pt modelId=\"1\"/><dgm:pt modelId=\"1\"/></dgm:ptLst><dgm:ptLst><dgm:pt modelId=\"4\"/></dgm:ptLst><x:other/>");

        Assert.AreEqual(",1,1", string.Join(',', diagram.Data.Points.Select(static point => point.ModelId)));
        Assert.HasCount(2, diagram.Data.Preserved);
        Assert.IsFalse(diagram.Data.ConnectionList.IsDeclared);
    }

    [TestMethod]
    public void MorePointsThanTheLimit_KeepTheFrameOpaque()
    {
        string points = string.Concat(Enumerable.Range(0, 20_001).Select(static id => "<dgm:pt modelId=\"" + id + "\" type=\"pres\"/>"));
        var deck = new SmartArtDeck { Data = "<dgm:ptLst>" + points + "</dgm:ptLst>" };
        using Presentation presentation = deck.Load();

        Assert.AreEqual(PowerSharp.Shapes.ShapeKind.UnknownGraphicFrame, presentation.Slides[0].Shapes.Shapes[0].Kind);
        Assert.AreEqual("PS1808", deck.SmartArtCodes);
    }

    [TestMethod]
    public void MoreNodesThanTheLimitOfTheLoad_KeepTheFrameOpaque()
    {
        var options = new LoadOptions { Limits = ResourceLimits.Server with { MaxSmartArtNodes = 1 } };
        var deck = new SmartArtDeck { Data = "<dgm:ptLst><dgm:pt modelId=\"1\"/><dgm:pt modelId=\"2\"/></dgm:ptLst>" };
        using Presentation presentation = deck.Load(options);

        Assert.AreEqual("PS1808", deck.SmartArtCodes);
    }

    private static SmartArtPoint ReadPoint(string content, string attributes = "")
    {
        return Load("<dgm:ptLst><dgm:pt modelId=\"1\" " + attributes + ">" + content + "</dgm:pt></dgm:ptLst>").Data.Points[0];
    }

    // The model stays readable after the presentation is disposed.
    private static SmartArtDiagram Load(string data)
    {
        SmartArtDiagram diagram = new SmartArtDeck { Data = data }.LoadDiagram(out Presentation presentation);
        presentation.Dispose();
        return diagram;
    }
}
