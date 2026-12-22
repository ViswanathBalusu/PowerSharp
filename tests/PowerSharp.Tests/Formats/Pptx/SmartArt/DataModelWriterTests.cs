// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.SmartArt;

[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("SR-SMA-020")]
[Requirement("SR-SMA-031")]
[Requirement("SR-SMA-033")]
[Requirement("SR-SMA-034")]
[Requirement("SR-SMA-123")]
[Requirement("FR-SMA-010")]
public sealed class DataModelWriterTests
{
    private static readonly XNamespace s_dgm = SmartArtDeck.Dgm;

    [TestMethod]
    [DataRow("<dgm:ptLst><dgm:pt modelId=\"0\" type=\"doc\"/><dgm:pt modelId=\"{aBcDeF01-0000-0000-0000-00000000000a}\"/><dgm:pt modelId=\"-7\" type=\"node\" cxnId=\"0\"/></dgm:ptLst><dgm:cxnLst/>", DisplayName = "IDs and declared defaults")]
    [DataRow("<dgm:ptLst><dgm:pt modelId=\"1\" type=\"future\" x:note=\"n\"/></dgm:ptLst><dgm:cxnLst><dgm:cxn modelId=\"2\" type=\"presParOf\" srcId=\"1\" destId=\"9\" srcOrd=\"3\" destOrd=\"4294967295\" parTransId=\"\" sibTransId=\"0\" presId=\"urn:l\"/></dgm:cxnLst>", DisplayName = "Connection attributes")]
    [DataRow("<dgm:ptLst><dgm:pt modelId=\"1\"><dgm:prSet/><dgm:spPr/><dgm:t><a:bodyPr/><a:lstStyle/><a:p><a:endParaRPr lang=\"en-US\"/></a:p></dgm:t></dgm:pt></dgm:ptLst><dgm:cxnLst/><dgm:bg/><dgm:whole/>", DisplayName = "Empty elements")]
    [DataRow("<dgm:ptLst><dgm:pt modelId=\"1\"><dgm:prSet presAssocID=\"1\" presName=\"n\" presStyleLbl=\"l\" presStyleIdx=\"-1\" presStyleCnt=\"5\" loTypeId=\"a\" loCatId=\"b\" qsTypeId=\"c\" qsCatId=\"d\" csTypeId=\"e\" csCatId=\"f\" coherent3DOff=\"1\" phldrT=\"[Text]\" phldr=\"0\" custAng=\"5400000\" custFlipVert=\"1\" custFlipHor=\"0\" custSzX=\"100\" custSzY=\"-200\" custScaleX=\"150000\" custScaleY=\"50000\" custT=\"1\" custLinFactX=\"1\" custLinFactY=\"-2\" custLinFactNeighborX=\"3\" custLinFactNeighborY=\"-4\" custRadScaleRad=\"99000\" custRadScaleInc=\"-6\"><dgm:presLayoutVars><dgm:orgChart val=\"1\"/><dgm:dir/></dgm:presLayoutVars><dgm:style><a:lnRef idx=\"2\"><a:schemeClr val=\"accent1\"/></a:lnRef><a:fillRef idx=\"1\"/><a:effectRef idx=\"0\"/><a:fontRef idx=\"minor\"/></dgm:style></dgm:prSet></dgm:pt></dgm:ptLst><dgm:cxnLst/>", DisplayName = "Property set")]
    [DataRow("<dgm:ptLst><dgm:pt modelId=\"1\"><dgm:spPr bwMode=\"gray\"><a:xfrm rot=\"60000\"><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/></a:xfrm><a:prstGeom prst=\"ellipse\"><a:avLst/></a:prstGeom><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill><a:ln w=\"12700\"><a:noFill/></a:ln><a:effectLst/></dgm:spPr></dgm:pt></dgm:ptLst><dgm:cxnLst/><dgm:bg><a:noFill/><a:effectLst/></dgm:bg><dgm:whole><a:ln w=\"9525\"/></dgm:whole>", DisplayName = "Shape properties")]
    [DataRow("<x:first/><dgm:ptLst><x:before/><dgm:pt modelId=\"1\"><x:in/><dgm:prSet future=\"1\"><x:set/></dgm:prSet><dgm:extLst><a:ext uri=\"{A}\"><x:e/></a:ext></dgm:extLst></dgm:pt><x:between/><dgm:pt modelId=\"2\"/></dgm:ptLst><dgm:cxnLst><dgm:cxn modelId=\"3\" srcId=\"1\" destId=\"2\" srcOrd=\"0\" destOrd=\"0\"><dgm:extLst><a:ext uri=\"{B}\"/></dgm:extLst></dgm:cxn><x:after/></dgm:cxnLst><dgm:bg/><dgm:whole/><dgm:extLst><a:ext uri=\"{C}\"><x:c/></a:ext><a:ext uri=\"http://schemas.microsoft.com/office/drawing/2008/diagram\"><dsp:dataModelExt relId=\"rId35\" minVer=\"http://schemas.openxmlformats.org/drawingml/2006/diagram\"/></a:ext></dgm:extLst>", DisplayName = "Unknown content and extensions")]
    [DataRow("<dgm:ptLst><dgm:pt modelId=\"1\"><dgm:t><a:bodyPr anchor=\"ctr\"/><a:lstStyle/><a:p><a:pPr lvl=\"1\"/><a:r><a:rPr lang=\"en-US\" sz=\"1200\" b=\"1\"/><a:t>One</a:t></a:r><a:br/><a:r><a:t>Two</a:t></a:r></a:p></dgm:t></dgm:pt></dgm:ptLst><dgm:cxnLst/>", DisplayName = "Text")]
    public void LoadedModel_IsWrittenAsItWasRead(string data)
    {
        SmartArtDiagram diagram = new SmartArtDeck { Data = data }.LoadAsRead(out Presentation presentation);
        using (presentation)
        {
            Assert.AreEqual(Normalize(Parse(data)), Normalize(Write(diagram.Data)));
        }
    }

    [TestMethod]
    public void Edits_KeepTheOrder_AndNewItemsComeLast()
    {
        SmartArtDiagram diagram = new SmartArtDeck
        {
            Data = "<dgm:ptLst><dgm:pt modelId=\"5\"/><dgm:pt modelId=\"0\" type=\"doc\"/></dgm:ptLst><dgm:cxnLst><dgm:cxn modelId=\"2\" srcId=\"0\" destId=\"5\" srcOrd=\"0\" destOrd=\"0\"/></dgm:cxnLst>",
        }.LoadAsRead(out Presentation presentation);
        using (presentation)
        {
            diagram.Data.PointList.Items.AttachLast(new SmartArtPoint("6", PointType.Node));
            diagram.Data.PointList.Items.AttachLast(new SmartArtPoint("7", PointType.ParentTransition) { ConnectionId = "8" });
            diagram.Data.ConnectionList.Items.AttachLast(new SmartArtConnection("8", ConnectionType.ParentOf, "0", "6", 1) { ParentTransitionId = "7" });
            diagram.Data.Points[0].ModelId = "{5}";

            Assert.AreEqual(
                Normalize(Parse("<dgm:ptLst><dgm:pt modelId=\"{5}\"/><dgm:pt modelId=\"0\" type=\"doc\"/><dgm:pt modelId=\"6\"/><dgm:pt modelId=\"7\" type=\"parTrans\" cxnId=\"8\"/></dgm:ptLst>"
                    + "<dgm:cxnLst><dgm:cxn modelId=\"2\" srcId=\"0\" destId=\"5\" srcOrd=\"0\" destOrd=\"0\"/><dgm:cxn modelId=\"8\" srcId=\"0\" destId=\"6\" srcOrd=\"1\" destOrd=\"0\" parTransId=\"7\"/></dgm:cxnLst>")),
                Normalize(Write(diagram.Data)));
        }
    }

    [TestMethod]
    public void EditedFormattingAndText_AreWritten()
    {
        SmartArtDiagram diagram = new SmartArtDeck
        {
            Data = "<dgm:ptLst><dgm:pt modelId=\"0\" type=\"doc\"/><dgm:pt modelId=\"1\"/></dgm:ptLst><dgm:cxnLst><dgm:cxn modelId=\"2\" srcId=\"0\" destId=\"1\" srcOrd=\"0\" destOrd=\"0\"/></dgm:cxnLst>",
        }.LoadAsRead(out Presentation presentation);
        using (presentation)
        {
            diagram.Nodes[0].Text.SetText("New");
            diagram.Background.Fill = Fill.None;

            XElement written = Write(diagram.Data);
            Assert.AreEqual("New", written.Descendants(s_dgm + "t").Single().Value);
            Assert.AreEqual("noFill", written.Element(s_dgm + "bg")!.Elements().Single().Name.LocalName);
            Assert.IsNull(written.Element(s_dgm + "whole"));
        }
    }

    [TestMethod]
    public void NewModel_IsWrittenInTheOrderOfTheNodeTree()
    {
        // Two nodes, the second created first, and presentation points between them.
        var model = new SmartArtDataModel();
        Add("d", PointType.Document);
        Add("pd", PointType.Presentation);
        AddNode("b", "d", 1);
        AddNode("a", "d", 0);
        AddNode("a1", "a", 0);
        Add("pa", PointType.Presentation);
        model.ConnectionList.Items.AttachLast(new SmartArtConnection("x1", ConnectionType.PresentationParentOf, "pd", "pa"));
        model.ConnectionList.Items.AttachLast(new SmartArtConnection("x2", ConnectionType.PresentationOf, "a", "pa"));

        XElement written = Write(model);
        Assert.AreEqual("d a a-p a-s a1 a1-p a1-s b b-p b-s pd pa", Ids(written, "pt"));
        Assert.AreEqual("a-c a1-c b-c x1 x2", Ids(written, "cxn"));

        void Add(string id, PointType type, string? connection = null)
        {
            model.PointList.Items.AttachLast(new SmartArtPoint(id, type) { ConnectionId = connection });
        }

        void AddNode(string id, string parent, uint order)
        {
            Add(id, PointType.Node);
            Add(id + "-p", PointType.ParentTransition, id + "-c");
            Add(id + "-s", PointType.SiblingTransition, id + "-c");
            model.ConnectionList.Items.AttachLast(
                new SmartArtConnection(id + "-c", ConnectionType.ParentOf, parent, id, order) { ParentTransitionId = id + "-p", SiblingTransitionId = id + "-s" });
        }
    }

    private static string Ids(XElement model, string name)
    {
        return string.Join(' ', model.Descendants(s_dgm + name).Select(static item => (string?)item.Attribute("modelId")));
    }

    internal static XElement Write(SmartArtDataModel model)
    {
        using var output = new MemoryStream();
        using (var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null)))
        using (var writer = new PptxXmlWriter(output, scope, "/ppt/diagrams/data1.xml"))
        {
            DataModelWriter.Write(writer, model, CanonicalNodeWriter.ImageHost.Instance, TextBodyWriter.CanonicalHyperlinkHost.Instance, model.DrawingLink);
            writer.Complete();
        }

        output.Position = 0;
        return XElement.Load(output);
    }

    internal static XElement Parse(string data)
    {
        return XElement.Parse("<dgm:dataModel xmlns:dgm=\"" + SmartArtDeck.Dgm + "\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:dsp=\"" + SmartArtDeck.Dsp + "\" xmlns:x=\"urn:test:x\">" + data + "</dgm:dataModel>");
    }

    // Names with their namespaces, attributes in the order of their names, no declarations.
    internal static string Normalize(XElement element)
    {
        return new XElement(
            element.Name.LocalName + "." + element.Name.NamespaceName.Split('/', ':')[^1],
            element.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration).OrderBy(static attribute => attribute.Name.ToString(), StringComparer.Ordinal),
            element.Nodes().Select(static node => node is XElement child ? XElement.Parse(Normalize(child)) : node)).ToString();
    }
}
