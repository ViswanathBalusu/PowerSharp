// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.SmartArt;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-SMA-028")]
[Requirement("SR-SMA-029")]
[Requirement("SR-SMA-030")]
[Requirement("SR-SMA-031")]
public sealed class ConnectionReaderTests
{
    [TestMethod]
    public void Connections_HaveEveryAttribute()
    {
        SmartArtDataModel data = Load(
            "<dgm:ptLst/><dgm:cxnLst><dgm:cxn modelId=\"1\" srcId=\"a\" destId=\"b\" srcOrd=\"3\" destOrd=\"4294967295\" parTransId=\"p\" sibTransId=\"s\" presId=\"urn:layout\"/>"
            + "<dgm:cxn modelId=\"2\" type=\"presOf\" srcId=\"missing\" destId=\"b\" srcOrd=\"0\" destOrd=\"0\"><dgm:extLst><a:ext uri=\"urn:x\"><x:ext/></a:ext></dgm:extLst></dgm:cxn>"
            + "<dgm:cxn modelId=\"3\" type=\"presParOf\" srcId=\"a\" destId=\"b\" srcOrd=\"0\" destOrd=\"0\"/><dgm:cxn modelId=\"4\" type=\"unknownRelationship\" srcId=\"a\" destId=\"b\" srcOrd=\"0\" destOrd=\"0\"/>"
            + "<dgm:cxn modelId=\"5\" type=\"future\" srcId=\"a\" destId=\"b\" srcOrd=\"-1\" destOrd=\"last\"/></dgm:cxnLst>");

        SmartArtConnection first = data.Connections[0];
        Assert.AreEqual(("1", "a", "b", 3u, uint.MaxValue), (first.ModelId, first.SourceId, first.DestinationId, first.SourceOrder, first.DestinationOrder));
        Assert.AreEqual(("p", "s", "urn:layout"), (first.ParentTransitionId, first.SiblingTransitionId, first.PresentationId));
        Assert.IsNull(first.TypeToken);
        Assert.IsNull(data.Connections[1].ParentTransitionId);
        CollectionAssert.AreEqual(
            new[] { ConnectionType.ParentOf, ConnectionType.PresentationOf, ConnectionType.PresentationParentOf, ConnectionType.UnknownRelationship, ConnectionType.Unknown },
            data.Connections.Select(static connection => connection.Type).ToArray());
        Assert.AreEqual("missing", data.Connections[1].SourceId);
        Assert.AreEqual("urn:x", data.Connections[1].Preserved.Single().ExtensionUri);
        Assert.AreEqual(0u, data.Connections[4].SourceOrder, "A number out of range is moved into it.");
        Assert.AreEqual("destOrd", data.Connections[4].Preserved.Single().LocalName, "What is no number is kept.");
    }

    [TestMethod]
    public void BackgroundAndWhole_AreRead()
    {
        SmartArtDiagram diagram = new SmartArtDeck
        {
            Data = "<dgm:ptLst/><dgm:bg><a:solidFill><a:srgbClr val=\"00FF00\"/></a:solidFill><a:effectLst/><x:other/></dgm:bg><dgm:whole><a:ln w=\"25400\"/></dgm:whole>",
        }.LoadDiagram(out Presentation presentation);
        using (presentation)
        {
            Assert.IsInstanceOfType<SolidFill>(diagram.Background.Fill);
            Assert.IsNotNull(diagram.Background.Effects);
            Assert.AreEqual(25_400, diagram.Background.Line!.Width!.Value.Emu);
            Assert.IsNull(diagram.Background.LineEffects);
            Assert.HasCount(1, diagram.Data.Background.Area.Preserved);
            Assert.AreEqual((true, true), (diagram.Data.Background.IsAreaDeclared, diagram.Data.Background.IsWholeDeclared));
            Assert.AreEqual(SmartArtDrawingState.Fresh, diagram.DrawingState, "Reading the background is no edit.");
        }
    }

    [TestMethod]
    public void DrawingLink_IsRead_AndOtherExtensionsAreKept()
    {
        SmartArtDataModel data = Load(
            "<dgm:ptLst/><dgm:cxnLst/><dgm:extLst><a:ext uri=\"urn:before\"><x:one/></a:ext><a:ext uri=\"" + SmartArtDeck.Dsp + "\"><dsp:dataModelExt relId=\"rId35\" minVer=\"v\"/></a:ext>"
            + "<a:ext uri=\"urn:after\"/></dgm:extLst>");

        Assert.AreEqual(new SmartArtDrawingLink("rId35", "v"), data.DrawingLink);
        Assert.AreEqual("urn:before urn:after", string.Join(' ', data.Preserved.Select(static payload => payload.ExtensionUri)));
        Assert.HasCount(3, data.ExtensionLayout!.Entries);
        Assert.IsTrue(data.ConnectionList.IsDeclared);
    }

    private static SmartArtDataModel Load(string content)
    {
        SmartArtDiagram diagram = new SmartArtDeck { Data = content }.LoadDiagram(out Presentation presentation);
        presentation.Dispose();
        return diagram.Data;
    }
}
