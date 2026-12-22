// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.SmartArt;

/// <summary>Injects unknown content at every place of small definitions of the three kinds; the write must give it back where it was (FR-SMA-075, SR-SMA-063).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-SMA-075")]
[Requirement("SR-SMA-063")]
public sealed class DefinitionPreservationTests
{
    internal const string Header = "<dgm:title val=\"T\"/><dgm:title lang=\"de-DE\" val=\"U\"/><dgm:desc val=\"D\"/><dgm:catLst><dgm:cat type=\"list\" pri=\"1\"/><dgm:cat type=\"x\" pri=\"2\"/></dgm:catLst>";

    internal const string Layout = Header
        + "<dgm:sampData useDef=\"1\"><dgm:dataModel><dgm:ptLst/><dgm:bg/><dgm:whole/></dgm:dataModel></dgm:sampData><dgm:styleData/><dgm:clrData/>"
        + "<dgm:layoutNode name=\"root\" styleLbl=\"node1\" chOrder=\"t\" moveWith=\"root\"><dgm:varLst><dgm:orgChart val=\"1\"/><dgm:chMax val=\"7\"/><dgm:chPref val=\"3\"/><dgm:bulletEnabled val=\"1\"/><dgm:dir val=\"rev\"/><dgm:hierBranch val=\"hang\"/><dgm:animOne val=\"branch\"/><dgm:animLvl val=\"lvl\"/><dgm:resizeHandles val=\"exact\"/></dgm:varLst>"
        + "<dgm:alg type=\"lin\" rev=\"2\"><dgm:param type=\"linDir\" val=\"fromR\"/></dgm:alg><dgm:shape rot=\"45.5\" type=\"rect\" r:blip=\"rId1\" zOrderOff=\"-1\" hideGeom=\"1\" lkTxEntry=\"1\" blipPhldr=\"1\"><dgm:adjLst><dgm:adj idx=\"1\" val=\"0.25\"/><dgm:adj idx=\"2\" val=\"INF\"/></dgm:adjLst></dgm:shape>"
        + "<dgm:presOf axis=\"ch desOrSelf\" ptType=\"node all\" hideLastTrans=\"0 1\" st=\"2\" cnt=\"1 0\" step=\"-1\"/>"
        + "<dgm:constrLst><dgm:constr type=\"w\" for=\"ch\" forName=\"n\" ptType=\"node\" refType=\"h\" refFor=\"des\" refForName=\"m\" refPtType=\"asst\" op=\"equ\" val=\"1.5\" fact=\"0.4\"/></dgm:constrLst><dgm:ruleLst><dgm:rule type=\"primFontSz\" for=\"des\" forName=\"n\" ptType=\"node\" val=\"5\" fact=\"NaN\" max=\"INF\"/></dgm:ruleLst>"
        + "<dgm:forEach name=\"f\" ref=\"g\" axis=\"ch\" ptType=\"node\"><dgm:choose name=\"c\"><dgm:if name=\"i\" axis=\"ch\" func=\"var\" arg=\"dir\" op=\"equ\" val=\"norm\"><dgm:layoutNode name=\"a\"/></dgm:if><dgm:else name=\"e\"><dgm:alg type=\"sp\"/></dgm:else></dgm:choose></dgm:forEach></dgm:layoutNode>";

    internal const string Colors = Header
        + "<dgm:styleLbl name=\"node1\"><dgm:fillClrLst meth=\"cycle\" hueDir=\"ccw\"><a:schemeClr val=\"accent1\"><a:tint val=\"1000\"/></a:schemeClr><a:srgbClr val=\"FF0000\"/></dgm:fillClrLst><dgm:linClrLst/><dgm:effectClrLst/><dgm:txLinClrLst meth=\"repeat\"/><dgm:txFillClrLst/><dgm:txEffectClrLst/></dgm:styleLbl><dgm:styleLbl name=\"node2\"/>";

    internal const string QuickStyle = Header
        + "<dgm:scene3d><a:camera prst=\"orthographicFront\"/><a:lightRig rig=\"threePt\" dir=\"t\"/></dgm:scene3d>"
        + "<dgm:styleLbl name=\"node1\"><dgm:scene3d><a:camera prst=\"orthographicFront\"/><a:lightRig rig=\"threePt\" dir=\"t\"/></dgm:scene3d><dgm:sp3d z=\"5\" prstMaterial=\"plastic\"><a:bevelT w=\"1\" h=\"2\"/></dgm:sp3d>"
        + "<dgm:txPr><a:sp3d z=\"4\"/></dgm:txPr><dgm:style><a:lnRef idx=\"2\"><a:scrgbClr r=\"0\" g=\"0\" b=\"0\"/></a:lnRef><a:fillRef idx=\"1\"/><a:effectRef idx=\"0\"/><a:fontRef idx=\"minor\"/></dgm:style></dgm:styleLbl>"
        + "<dgm:styleLbl name=\"node2\"><dgm:txPr><a:flatTx z=\"3\"/></dgm:txPr></dgm:styleLbl>";

    private static readonly XNamespace s_dgm = SmartArtDeck.Dgm;
    private static readonly XNamespace s_test = "urn:test:x";

    [TestMethod]
    [DataRow("layoutDef", Layout)]
    [DataRow("colorsDef", Colors)]
    [DataRow("styleDef", QuickStyle)]
    public void UnknownContent_IsWrittenWhereItWas(string root, string content)
    {
        var part = XElement.Parse(DefinitionXml.Root(root, content, "uniqueId=\"urn:test:d\" minVer=\"v\""));
        int count = Places(part).Count;
        Assert.IsGreaterThan(10, count);
        Check(part, "nothing added");
        for (int i = 0; i < count; i++)
        {
            var changed = new XElement(part);
            XElement element = Places(changed)[i];
            element.SetAttributeValue(s_test + "kept", "1");
            element.SetAttributeValue("later", "2");
            Check(changed, "attributes of " + element.Name.LocalName);

            int children = element.Elements().Count();
            // The 3D records keep what they do not know at the end of their element, like those of every other part.
            for (int position = element.Name.LocalName is "scene3d" or "sp3d" ? children : 0; position <= children; position++)
            {
                var added = new XElement(part);
                XElement parent = Places(added)[i];
                var unknown = new XElement(s_test + "unknown", new XAttribute("at", position), new XElement(s_dgm + "future"));
                if (position == children)
                {
                    parent.Add(unknown);
                }
                else
                {
                    parent.Elements().ElementAt(position).AddBeforeSelf(unknown);
                }

                Check(added, "child " + position + " of " + parent.Name.LocalName);
            }

            var extended = new XElement(part);
            Places(extended)[i].Add(XElement.Parse("<dgm:extLst xmlns:dgm=\"" + SmartArtDeck.Dgm + "\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"><a:ext uri=\"{A}\"><b xmlns=\"urn:test:b\"/></a:ext></dgm:extLst>"));
            Check(extended, "extension list of " + element.Name.LocalName);
        }
    }

    [TestMethod]
    [DataRow("layoutDef", "<dgm:catLst/><dgm:sampData useDef=\"0\"/><dgm:layoutNode name=\"\" styleLbl=\"\" chOrder=\"b\" moveWith=\"\"><dgm:alg type=\"future\" rev=\"0\"/><dgm:shape rot=\"0\" type=\"none\" r:blip=\"\" zOrderOff=\"0\" hideGeom=\"0\"><dgm:adjLst/></dgm:shape><dgm:presOf axis=\"none\" cnt=\"0\"/><dgm:presOf/><dgm:shape rot=\"0.0000001\" zOrderOff=\"x\"/><dgm:varLst><dgm:chMax val=\"-1\"/><dgm:dir/><dgm:hierBranch val=\"std\"/></dgm:varLst><dgm:constrLst><dgm:constr type=\"none\" for=\"self\" op=\"none\" val=\"0\" fact=\"1\"/></dgm:constrLst><dgm:ruleLst><dgm:rule type=\"w\" val=\"NaN\"/></dgm:ruleLst><dgm:choose name=\"\"><dgm:if func=\"later\" op=\"equ\" arg=\"none\" val=\"\" cnt=\"4294967295\"/></dgm:choose></dgm:layoutNode>")]
    [DataRow("colorsDef", "<dgm:title lang=\"\" val=\"\"/><dgm:catLst/><dgm:styleLbl name=\"a\"><dgm:fillClrLst meth=\"span\" hueDir=\"cw\"/><dgm:linClrLst meth=\"later\"/></dgm:styleLbl>")]
    [DataRow("styleDef", "<dgm:catLst/><dgm:styleLbl name=\"a\"><dgm:txPr/></dgm:styleLbl><dgm:styleLbl name=\"b\"><dgm:txPr><a:flatTx/></dgm:txPr></dgm:styleLbl>")]
    public void DeclaredDefaultsEmptyElementsAndUnknownTokens_AreWrittenAsTheyWere(string root, string content)
    {
        Check(XElement.Parse(DefinitionXml.Root(root, content, "uniqueId=\"\"")), root);
    }

    // The elements of the diagram namespace, whose unknown content the definitions keep. The sample data is kept whole.
    private static List<XElement> Places(XElement part)
    {
        return [.. part.DescendantsAndSelf().Where(static element => element.Name.Namespace == s_dgm && !element.Ancestors(s_dgm + "sampData").Any())];
    }

    private static void Check(XElement part, string what)
    {
        Assert.AreEqual(DataModelWriterTests.Normalize(part), DataModelWriterTests.Normalize(DefinitionXml.RoundTrip(part.ToString(System.Xml.Linq.SaveOptions.DisableFormatting))), what);
    }
}
