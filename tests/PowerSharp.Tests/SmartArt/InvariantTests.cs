// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.SmartArt;

namespace PowerSharp.Tests.SmartArt;

/// <summary>The invariants I1 to I9 of spec 18 section 3.1, each with a data model that breaks it.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-400")]
[Requirement("FR-SMA-402")]
[Requirement("TR-SMA-001")]
public sealed class InvariantTests
{
    // Document d with the nodes a and b, and presentation points for all three.
    private const string Points = Doc + NodeA + NodeB + Transitions + Pres;
    private const string Connections = ToA + ToB + PresConnections;
    private const string Doc = "<dgm:pt modelId=\"d\" type=\"doc\"/>";
    private const string NodeA = "<dgm:pt modelId=\"a\"/>";
    private const string NodeB = "<dgm:pt modelId=\"b\" type=\"asst\"/>";
    private const string TransitionB = "<dgm:pt modelId=\"bs\" type=\"sibTrans\" cxnId=\"cb\"/>";
    private const string Transitions = "<dgm:pt modelId=\"ap\" type=\"parTrans\" cxnId=\"ca\"/><dgm:pt modelId=\"as\" type=\"sibTrans\" cxnId=\"ca\"/><dgm:pt modelId=\"bp\" type=\"parTrans\" cxnId=\"cb\"/>" + TransitionB;
    private const string PresB = "<dgm:pt modelId=\"pb\" type=\"pres\"><dgm:prSet presAssocID=\"b\"/><dgm:t><a:bodyPr/><a:lstStyle/><a:p/></dgm:t></dgm:pt>";
    private const string Pres = "<dgm:pt modelId=\"pd\" type=\"pres\"><dgm:prSet presAssocID=\"d\"/></dgm:pt><dgm:pt modelId=\"pa\" type=\"pres\"><dgm:prSet presAssocID=\"a\"/></dgm:pt>" + PresB;
    private const string ToA = "<dgm:cxn modelId=\"ca\" srcId=\"d\" destId=\"a\" srcOrd=\"0\" destOrd=\"0\" parTransId=\"ap\" sibTransId=\"as\"/>";
    private const string ToB = "<dgm:cxn modelId=\"cb\" srcId=\"d\" destId=\"b\" srcOrd=\"1\" destOrd=\"0\" parTransId=\"bp\" sibTransId=\"bs\"/>";
    private const string PresOfB = "<dgm:cxn modelId=\"x4\" type=\"presOf\" srcId=\"b\" destId=\"pb\" srcOrd=\"0\" destOrd=\"0\"/>";
    private const string PresParentOfB = "<dgm:cxn modelId=\"x3\" type=\"presParOf\" srcId=\"pd\" destId=\"pb\" srcOrd=\"1\" destOrd=\"0\"/>";
    private const string PresConnections = "<dgm:cxn modelId=\"x1\" type=\"presOf\" srcId=\"d\" destId=\"pd\" srcOrd=\"0\" destOrd=\"0\"/><dgm:cxn modelId=\"x2\" type=\"presParOf\" srcId=\"pd\" destId=\"pa\" srcOrd=\"0\" destOrd=\"0\"/>" + PresParentOfB + PresOfB;

    [TestMethod]
    [DataRow("", "", "", DisplayName = "valid")]
    [DataRow("", "<dgm:pt modelId=\"e\" type=\"doc\"/>", "I1[d,e][]", DisplayName = "two document points")]
    [DataRow(PresB, "", "I6[pd,pb][x3] I6[b,pb][x4]", DisplayName = "connections to a missing presentation point")]
    [DataRow(ToB, "", "I2[b][]", DisplayName = "orphan node")]
    [DataRow("", "<dgm:cxn modelId=\"c2\" srcId=\"a\" destId=\"b\" srcOrd=\"0\" destOrd=\"0\" parTransId=\"bp\" sibTransId=\"bs\"/>", "I2[b][cb,c2] I4[bp,bs][c2]", DisplayName = "two parents")]
    [DataRow("", "<dgm:cxn modelId=\"c2\" srcId=\"a\" destId=\"d\" srcOrd=\"0\" destOrd=\"0\"/>", "I2[d][c2] I4[][c2]", DisplayName = "document point with a parent")]
    [DataRow(NodeB, "", "I2[b][cb] I6[b,pb][x4]", DisplayName = "connection to a missing node")]
    [DataRow("srcId=\"d\" destId=\"b\" srcOrd=\"1\"", "srcId=\"b\" destId=\"b\" srcOrd=\"0\"", "I2[b][cb]", DisplayName = "cycle")]
    [DataRow("destId=\"b\" srcOrd=\"1\"", "destId=\"b\" srcOrd=\"2\"", "I3[d][ca,cb]", DisplayName = "gap in the sibling order")]
    [DataRow("destId=\"b\" srcOrd=\"1\"", "destId=\"b\" srcOrd=\"0\"", "I3[d][ca,cb]", DisplayName = "same sibling order twice")]
    [DataRow(TransitionB, "", "I4[bp,bs][cb]", DisplayName = "missing transition point")]
    [DataRow("modelId=\"bs\" type=\"sibTrans\" cxnId=\"cb\"", "modelId=\"bs\" type=\"sibTrans\" cxnId=\"ca\"", "I4[bp,bs][cb]", DisplayName = "transition point of another connection")]
    [DataRow("", "<dgm:pt modelId=\"AP\" type=\"sibTrans\" cxnId=\"ca\"/>", "I5[ap][]", DisplayName = "ID of two points")]
    [DataRow("", "<dgm:pt modelId=\"ca\" type=\"sibTrans\" cxnId=\"ca\"/>", "I5[ca][ca]", DisplayName = "ID of a point and a connection")]
    [DataRow(PresParentOfB, "", "I6[pb][]", DisplayName = "presentation point outside the tree")]
    [DataRow("type=\"presOf\" srcId=\"b\"", "type=\"presOf\" srcId=\"pa\"", "I6[pa,pb][x4]", DisplayName = "presOf from a presentation point")]
    [DataRow("type=\"presParOf\" srcId=\"pd\" destId=\"pb\"", "type=\"presParOf\" srcId=\"pb\" destId=\"pb\"", "I6[pb][]", DisplayName = "cycle of presentation points")]
    [DataRow("<dgm:prSet presAssocID=\"d\"/>", "<dgm:prSet presAssocID=\"a\"/>", "I6[pd][] I6[pa][] I6[pb][]", DisplayName = "no presentation point of the document")]
    [DataRow("<a:p/></dgm:t>", "<a:p><a:r><a:t>Text</a:t></a:r></a:p></dgm:t>", "I7[pb][]", DisplayName = "text on a presentation point")]
    public void Check_NamesTheInvariantAndTheItems(string remove, string add, string expected)
    {
        string data = "<dgm:ptLst>" + Points + "</dgm:ptLst><dgm:cxnLst>" + Connections + "</dgm:cxnLst>";
        if (remove.Length > 0)
        {
            Assert.Contains(remove, data);
            data = data.Replace(remove, add, System.StringComparison.Ordinal);
        }
        else
        {
            string list = add.StartsWith("<dgm:pt", System.StringComparison.Ordinal) ? "</dgm:ptLst>" : "</dgm:cxnLst>";
            data = data.Replace(list, add + list, System.StringComparison.Ordinal);
        }

        SmartArtDiagram diagram = new SmartArtDeck { Data = data }.LoadDiagram(out Presentation presentation);
        using (presentation)
        {
            Assert.AreEqual(expected, Format(SmartArtInvariants.Check(diagram)));
        }
    }

    [TestMethod]
    public void NewDiagram_HasNoDocumentPointAndNoDefinitions()
    {
        Assert.AreEqual("I1[][] I8[][]", Format(SmartArtInvariants.Check(new SmartArtDiagram())));
    }

    [TestMethod]
    public void NodesWithOneKey_AreReported()
    {
        SmartArtDiagram diagram = new SmartArtDeck { Data = "<dgm:ptLst>" + Points + "</dgm:ptLst><dgm:cxnLst>" + Connections + "</dgm:cxnLst>" }.LoadDiagram(out Presentation presentation);
        using (presentation)
        {
            var found = new List<SmartArtViolation>();
            SmartArtInvariants.CheckKeys(diagram.GetAllNodes(), static _ => new SmartArtNodeKey(1), found);

            Assert.AreEqual("I9[a,b][]", Format(found));
        }
    }

    private static string Format(IReadOnlyList<SmartArtViolation> violations)
    {
        return string.Join(' ', violations.Select(static violation =>
            "I" + (int)violation.Invariant + "[" + string.Join(',', violation.PointIds) + "][" + string.Join(',', violation.ConnectionIds) + "]"));
    }
}
