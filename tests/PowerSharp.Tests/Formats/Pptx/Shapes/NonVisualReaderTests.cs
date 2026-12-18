// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Shapes;

/// <summary>
/// Tests of the readers of the non-visual properties and of the lock elements (T09.02.04, SR-SHP-020 to SR-SHP-027, SR-SHP-030 to SR-SHP-035, FR-SHP-028, FR-SHP-040): every attribute of
/// <c>p:cNvPr</c>, <c>p:cNvSpPr</c> and <c>p:nvPr</c>, the creation ID and the decorative flag, the six lock elements, and what is kept of everything else. The documents are written by hand and
/// the expected values come from ECMA-376 Part 1 and the attribute tables of spec 09 section 5, not from the reader.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-SHP-020")]
[Requirement("SR-SHP-021")]
[Requirement("SR-SHP-022")]
[Requirement("SR-SHP-023")]
[Requirement("SR-SHP-024")]
[Requirement("SR-SHP-025")]
[Requirement("SR-SHP-026")]
[Requirement("SR-SHP-030")]
[Requirement("SR-SHP-031")]
[Requirement("SR-SHP-032")]
[Requirement("SR-SHP-033")]
[Requirement("SR-SHP-034")]
[Requirement("SR-SHP-035")]
[Requirement("FR-SHP-028")]
[Requirement("FR-SHP-040")]
public sealed class NonVisualReaderTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string A14 = "http://schemas.microsoft.com/office/drawing/2010/main";
    private const string A16 = "http://schemas.microsoft.com/office/drawing/2014/main";
    private const string Adec = "http://schemas.microsoft.com/office/drawing/2017/decorative";
    private const string HyperlinkType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink";

    private const string UnknownA = "{11111111-2222-3333-4444-555555555555}";
    private const string UnknownB = "{AAAAAAAA-2222-3333-4444-555555555555}";
    private const string CreationIdUri = "{FF2B5EF4-FFF2-40B4-BE49-F238E27FC236}";
    private const string DecorativeUri = "{C183D7F6-B498-43B3-948B-1728B52AA6E4}";

    // ---- harness ----

    private sealed class Run
    {
        public required ShapeTree Tree { get; init; }

        public required NonVisualPropertiesReader Reader { get; init; }

        public required string[] Codes { get; init; }

        public Shape this[int index] => Tree.Shapes[index];
    }

    private static Run Read(string treeContent, Action<NonVisualPropertiesReader>? configure = null, IHyperlinkReadHost? hyperlinks = null)
    {
        string xml = "<p:sld xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:a14=\"" + A14 + "\" xmlns:a16=\"" + A16 + "\" xmlns:adec=\"" + Adec + "\">"
            + "<p:cSld><p:spTree>" + treeContent + "</p:spTree></p:cSld></p:sld>";
        var sink = new CollectingDiagnosticsSink();
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope);
        var tree = new ShapeTree();
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, tree, scope);
        while (reader.Read() && !(reader.NodeType == XmlNodeType.Element && reader.LocalName == "spTree"))
        {
        }

        var nonVisual = new NonVisualPropertiesReader(hyperlinks);
        configure?.Invoke(nonVisual);
        var seams = new ShapeTreeSeams();
        nonVisual.Register(seams);
        _ = new ShapeTreeReader(context, reader, recorder, preserver: null, seams).Read(tree);
        while (reader.Read())
        {
        }

        recorder.Complete();
        return new Run { Tree = tree, Reader = nonVisual, Codes = [.. sink.Diagnostics.Select(static d => d.Code.Value)] };
    }

    private static string Sp(string cNvPr = "<p:cNvPr id=\"2\" name=\"S\"/>", string cNvSpPr = "<p:cNvSpPr/>", string nvPr = "<p:nvPr/>", string attributes = "")
    {
        return "<p:sp><p:nvSpPr" + attributes + ">" + cNvPr + cNvSpPr + nvPr + "</p:nvSpPr><p:spPr/></p:sp>";
    }

    private static NonVisualPreservation Preservation(Run run, int index)
    {
        Assert.IsTrue(run.Reader.TryGetPreservation(run[index], out NonVisualPreservation? preservation), "The shape has something preserved.");
        return preservation;
    }

    private static string Ext(string uri, string content = "<x:k xmlns:x=\"urn:x\"/>")
    {
        return "<a:ext uri=\"" + uri + "\">" + content + "</a:ext>";
    }

    private static string[] LocalNames(IEnumerable<PreservedPayload> payloads)
    {
        return [.. payloads.Select(static payload => payload.LocalName)];
    }

    // ---- p:cNvPr ----

    [TestMethod]
    public void CNvPr_Attributes_MapToTheShape()
    {
        Run run = Read(Sp("<p:cNvPr id=\"42\" name=\"Title 1\" descr=\"A cat on a mat\" hidden=\"1\" title=\"Cat\"/>"));

        var shape = (AutoShape)run[0];
        Assert.AreEqual(42u, shape.Id);
        Assert.AreEqual("Title 1", shape.Name);
        Assert.AreEqual("A cat on a mat", shape.AltText);
        Assert.AreEqual("Cat", shape.AltTextTitle);
        Assert.IsTrue(shape.IsHidden);
        AssertNoDiagnostics(run.Codes);
    }

    [TestMethod]
    public void CNvPr_AbsentDescriptionAndTitle_AreNullAndEmptyOnesAreEmptyText()
    {
        Run run = Read(
            Sp("<p:cNvPr id=\"2\" name=\"Absent\"/>")
            + Sp("<p:cNvPr id=\"3\" name=\"Empty\" descr=\"\" title=\"\"/>")
            + Sp("<p:cNvPr id=\"4\" name=\"\"/>"));

        Assert.IsNull(run[0].AltText);
        Assert.IsNull(run[0].AltTextTitle);
        Assert.AreEqual(string.Empty, run[1].AltText);
        Assert.AreEqual(string.Empty, run[1].AltTextTitle);
        Assert.AreEqual(string.Empty, run[2].Name, "An empty name is a valid name.");
        AssertNoDiagnostics(run.Codes);
    }

    [TestMethod]
    public void CNvPr_Hidden_ReadsTheBooleanForms()
    {
        Run run = Read(
            Sp("<p:cNvPr id=\"2\" name=\"a\"/>")
            + Sp("<p:cNvPr id=\"3\" name=\"b\" hidden=\"0\"/>")
            + Sp("<p:cNvPr id=\"4\" name=\"c\" hidden=\"true\"/>")
            + Sp("<p:cNvPr id=\"5\" name=\"d\" hidden=\"false\"/>"));

        AssertSequence(run.Tree.Shapes.Select(static shape => shape.IsHidden), false, false, true, false);
        AssertNoDiagnostics(run.Codes);
    }

    [TestMethod]
    public void CNvPr_TextWithEscapes_IsDecoded()
    {
        // ST_Xstring: _x0041_ is U+0041; U+0000 cannot be in the model, so the replacement character stands for it.
        Run run = Read(Sp("<p:cNvPr id=\"2\" name=\"a_x0041_b\" descr=\"x_x0000_y\"/>"));

        Assert.AreEqual("aAb", run[0].Name);
        Assert.AreEqual("x\uFFFDy", run[0].AltText);
    }

    [TestMethod]
    public void CNvPr_MissingIdOrBadBoolean_IsReported()
    {
        Run run = Read(Sp("<p:cNvPr name=\"No id\" hidden=\"maybe\"/>"));

        Assert.AreNotEqual(0u, run[0].Id, "The tree gives the shape an ID when the file has none.");
        Assert.IsFalse(run[0].IsHidden);
        AssertSequence(run.Codes, "PS0410", "PS0414");
    }

    [TestMethod]
    public void CNvPr_UnknownAttributesAndChildren_AreKeptInTheirOwnElement()
    {
        Run run = Read(Sp("<p:cNvPr id=\"2\" name=\"S\" other=\"1\"><f:before xmlns:f=\"urn:f\"/><a:extLst/></p:cNvPr>"));

        NonVisualPreservation kept = Preservation(run, 0);
        AssertSequence(LocalNames(kept.CommonProperties), "other", "before");
        Assert.AreEqual(PreservedAnchor.BeforeChild(0), kept.CommonProperties[1].Anchor);
        Assert.IsEmpty(kept.ShapeProperties);
        Assert.IsEmpty(kept.Application);
        Assert.IsEmpty(kept.Container);
    }

    // ---- the extensions of p:cNvPr ----

    [TestMethod]
    public void CNvPr_CreationIdExtension_MapsToTheShape()
    {
        Run run = Read(Sp(
            "<p:cNvPr id=\"2\" name=\"S\"><a:extLst>"
            + Ext(CreationIdUri, "<a16:creationId id=\"{6A9C2D3E-1B4F-4C5A-8E7D-9F0A1B2C3D4E}\"/>")
            + "</a:extLst></p:cNvPr>"));

        Assert.AreEqual(new Guid("6A9C2D3E-1B4F-4C5A-8E7D-9F0A1B2C3D4E"), run[0].CreationId);
        AssertNoDiagnostics(run.Codes);
    }

    [TestMethod]
    public void CNvPr_DecorativeExtension_KeepsTheDeclaredValue()
    {
        Run run = Read(
            Sp("<p:cNvPr id=\"2\" name=\"on\"><a:extLst>" + Ext(DecorativeUri, "<adec:decorative val=\"1\"/>") + "</a:extLst></p:cNvPr>")
            + Sp("<p:cNvPr id=\"3\" name=\"off\"><a:extLst>" + Ext(DecorativeUri, "<adec:decorative val=\"0\"/>") + "</a:extLst></p:cNvPr>")
            + Sp("<p:cNvPr id=\"4\" name=\"none\"/>"));

        Assert.IsTrue(run[0].IsDecorative);
        Assert.AreEqual(true, run[0].DeclaredDecorative);
        Assert.IsFalse(run[1].IsDecorative);
        Assert.AreEqual(false, run[1].DeclaredDecorative, "An explicit val=\"0\" is declared and written back.");
        Assert.IsFalse(run[2].IsDecorative);
        Assert.IsNull(run[2].DeclaredDecorative);
        Assert.IsFalse(run.Codes.Contains("PS0410"), "No value is faulty. (The adec namespace is not understood until its rows have a writer, so PS0653 may appear.)");
    }

    [TestMethod]
    public void CNvPr_UnknownExtensions_StayInOrderAroundTheKnownOnes()
    {
        Run run = Read(Sp(
            "<p:cNvPr id=\"2\" name=\"S\"><a:extLst>"
            + Ext(UnknownA)
            + Ext(CreationIdUri, "<a16:creationId id=\"{6A9C2D3E-1B4F-4C5A-8E7D-9F0A1B2C3D4E}\"/>")
            + Ext(UnknownB)
            + Ext(DecorativeUri, "<adec:decorative val=\"1\"/>")
            + "</a:extLst></p:cNvPr>"));

        NonVisualPreservation kept = Preservation(run, 0);
        ExtensionListLayout layout = kept.CommonPropertiesExtensions!;
        Assert.AreEqual(4, layout.Entries.Length);
        Assert.AreEqual(UnknownA, layout.Entries[0].Payload!.ExtensionUri);
        Assert.IsTrue(layout.Entries[1].IsHandedToOwner);
        Assert.AreEqual("a16:creationId", layout.Entries[1].Row!.Element);
        Assert.AreEqual(UnknownB, layout.Entries[2].Payload!.ExtensionUri);
        Assert.IsTrue(layout.Entries[3].IsHandedToOwner);
        Assert.AreEqual("adec:decorative", layout.Entries[3].Row!.Element);
        AssertSequence(kept.CommonProperties.Select(static payload => payload.ExtensionUri), UnknownA, UnknownB);
        Assert.IsTrue(kept.CommonProperties.All(static payload => payload.Kind == PreservedKind.Extension));
        Assert.IsTrue(run[0].IsDecorative);
        Assert.IsNotNull(run[0].CreationId);
    }

    // ---- the hyperlinks ----

    [TestMethod]
    public void CNvPr_HyperlinksWithoutAHost_AreKeptVerbatim()
    {
        Run run = Read(Sp("<p:cNvPr id=\"2\" name=\"S\"><a:hlinkClick r:id=\"rId1\"/><a:hlinkHover r:id=\"rId1\"/></p:cNvPr>"));

        Assert.IsNull(run[0].ClickAction);
        Assert.IsNull(run[0].HoverAction);
        AssertSequence(LocalNames(Preservation(run, 0).CommonProperties), "hlinkClick", "hlinkHover");
    }

    [TestMethod]
    public void CNvPr_HyperlinksWithAHost_MapToTheActionsAndKeepTheirExtensions()
    {
        var relationships = new RelationshipCollection(PartName.Parse(SlidePart));
        _ = relationships.Add(HyperlinkType, "https://example.org/click", TargetMode.External, "rId1");
        _ = relationships.Add(HyperlinkType, "https://example.org/hover", TargetMode.External, "rId2");
        var host = new RelationshipHyperlinkHost(relationships);

        Run run = Read(
            Sp(
                "<p:cNvPr id=\"2\" name=\"S\">"
                + "<a:hlinkClick r:id=\"rId1\" tooltip=\"Go\"><a:extLst>" + Ext(UnknownA) + "</a:extLst></a:hlinkClick>"
                + "<a:hlinkHover r:id=\"rId2\"/>"
                + "</p:cNvPr>"),
            hyperlinks: host);

        Assert.AreEqual("https://example.org/click", run[0].ClickAction!.Url);
        Assert.AreEqual("Go", run[0].ClickAction!.Tooltip);
        Assert.AreEqual("https://example.org/hover", run[0].HoverAction!.Url);
        NonVisualPreservation kept = Preservation(run, 0);
        Assert.AreEqual(1, kept.ClickExtensions.Length);
        Assert.Contains(UnknownA, kept.ClickExtensions[0]);
        Assert.IsEmpty(kept.HoverExtensions);
        Assert.IsEmpty(kept.CommonProperties);
    }

    // ---- p:cNvSpPr ----

    [TestMethod]
    public void CNvSpPr_TxBox_SetsTheTextBoxKind()
    {
        Run run = Read(
            Sp(cNvSpPr: "<p:cNvSpPr txBox=\"1\"/>")
            + Sp("<p:cNvPr id=\"3\" name=\"b\"/>", "<p:cNvSpPr txBox=\"0\"/>")
            + Sp("<p:cNvPr id=\"4\" name=\"c\"/>", "<p:cNvSpPr/>"));

        AssertSequence(run.Tree.Shapes.Select(static shape => shape.Kind), ShapeKind.TextBox, ShapeKind.AutoShape, ShapeKind.AutoShape);
        Assert.IsTrue(((AutoShape)run[0]).IsTextBox);
        AssertNoDiagnostics(run.Codes);
    }

    [TestMethod]
    public void CNvSpPr_UnknownAttributesAndExtensions_AreKeptInTheirOwnElement()
    {
        Run run = Read(Sp(cNvSpPr: "<p:cNvSpPr txBox=\"1\" later=\"x\"><a:extLst>" + Ext(UnknownA) + "</a:extLst></p:cNvSpPr>"));

        NonVisualPreservation kept = Preservation(run, 0);
        Assert.AreEqual(2, kept.ShapeProperties.Length);
        Assert.AreEqual(PreservedKind.Attribute, kept.ShapeProperties[0].Kind);
        Assert.AreEqual("later", kept.ShapeProperties[0].LocalName);
        Assert.AreEqual(PreservedKind.Extension, kept.ShapeProperties[1].Kind);
        Assert.AreEqual(UnknownA, kept.ShapeProperties[1].ExtensionUri);
        Assert.AreEqual(1, kept.ShapePropertiesExtensions!.Entries.Length);
        Assert.IsEmpty(kept.CommonProperties);
        Assert.IsEmpty(kept.Application);
    }

    [TestMethod]
    public void CNvCxnSpPr_Connections_MapToTheEndsOfTheConnector()
    {
        Run run = Read(
            "<p:cxnSp><p:nvCxnSpPr><p:cNvPr id=\"7\" name=\"Line\"/><p:cNvCxnSpPr><a:cxnSpLocks noMove=\"1\"/><a:stCxn id=\"2\" idx=\"3\"/><a:endCxn id=\"5\" idx=\"0\"/></p:cNvCxnSpPr><p:nvPr/></p:nvCxnSpPr><p:spPr/></p:cxnSp>");

        var connector = (Connector)run[0];
        Assert.AreEqual(new ConnectionEnd(2, 3), connector.Start);
        Assert.AreEqual(new ConnectionEnd(5, 0), connector.End);
        Assert.AreEqual(ShapeLockFlags.Move, connector.Locks);
        Assert.AreEqual(7u, connector.Id);
        AssertNoDiagnostics(run.Codes);
    }

    // ---- p:nvPr ----

    [TestMethod]
    public void NvPr_IsPhotoAndUserDrawn_MapToTheShape()
    {
        Run run = Read(
            Sp(nvPr: "<p:nvPr isPhoto=\"1\" userDrawn=\"1\"/>")
            + Sp("<p:cNvPr id=\"3\" name=\"b\"/>", nvPr: "<p:nvPr isPhoto=\"0\" userDrawn=\"true\"/>")
            + Sp("<p:cNvPr id=\"4\" name=\"c\"/>"));

        AssertSequence(run.Tree.Shapes.Select(static shape => shape.IsPhoto), true, false, false);
        AssertSequence(run.Tree.Shapes.Select(static shape => shape.IsUserDrawn), true, true, false);
        AssertNoDiagnostics(run.Codes);
    }

    [TestMethod]
    public void NvPr_PlaceholderMarker_IsReadAndItsPreservationRecorded()
    {
        Run run = Read(Sp(nvPr: "<p:nvPr><p:ph type=\"title\" idx=\"1\" later=\"x\"/><p:extLst>" + Ext(UnknownA).Replace("a:ext", "p:ext") + "</p:extLst></p:nvPr>"));

        Placeholder marker = run[0].Placeholder!.Value;
        Assert.AreEqual(PlaceholderType.Title, marker.Type);
        Assert.AreEqual(1u, marker.Index);
        NonVisualPreservation kept = Preservation(run, 0);
        AssertSequence(LocalNames(kept.Placeholder.Payloads), "later");
        AssertSequence(LocalNames(kept.Application), "ext");
        Assert.AreEqual(1, kept.ApplicationExtensions!.Entries.Length);
        Assert.AreEqual(UnknownA, kept.Application[0].ExtensionUri);
    }

    [TestMethod]
    public void NvPr_UnknownAttributesChildrenAndExtensions_AreKept()
    {
        Run run = Read(Sp(
            nvPr: "<p:nvPr later=\"1\"><f:thing xmlns:f=\"urn:f\"/><p:extLst><p:ext uri=\"" + UnknownA + "\"><x:k xmlns:x=\"urn:x\"/></p:ext>"
            + "<p:ext uri=\"" + UnknownB + "\"><x:l xmlns:x=\"urn:x\"/></p:ext></p:extLst></p:nvPr>"));

        NonVisualPreservation kept = Preservation(run, 0);
        Assert.AreEqual(4, kept.Application.Length);
        Assert.AreEqual(PreservedKind.Attribute, kept.Application[0].Kind);
        Assert.AreEqual("thing", kept.Application[1].LocalName);
        Assert.AreEqual(PreservedAnchor.BeforeChild(0), kept.Application[1].Anchor);
        Assert.AreEqual(UnknownA, kept.Application[2].ExtensionUri);
        Assert.AreEqual(UnknownB, kept.Application[3].ExtensionUri);
        Assert.AreEqual(2, kept.ApplicationExtensions!.Entries.Length);
    }

    [TestMethod]
    public void NvPr_MediaAndCustomData_AreDelegatedToTheirOwners()
    {
        var media = new List<string>();
        var customData = new List<string>();
        Run run = Read(
            Sp(nvPr: "<p:nvPr><a:audioFile r:link=\"rId3\"/><p:custDataLst><p:tags r:id=\"rId4\"/></p:custDataLst></p:nvPr>"),
            configure: reader =>
            {
                reader.MediaReader = (services, partReader, shape) =>
                {
                    media.Add(partReader.LocalName + ":" + shape.GetType().Name);
                    return true;
                };
                reader.CustomDataReader = (services, partReader, shape) =>
                {
                    customData.Add(partReader.LocalName + ":" + shape.GetType().Name);
                    return true;
                };
            });

        AssertSequence(media, "audioFile:AutoShape");
        AssertSequence(customData, "custDataLst:AutoShape");
        Assert.IsFalse(run.Reader.TryGetPreservation(run[0], out _), "Nothing is left to keep when the owners take the children.");
    }

    [TestMethod]
    public void NvPr_MediaAndCustomDataWithoutOwners_AreKeptVerbatim()
    {
        Run run = Read(Sp(nvPr: "<p:nvPr><a:videoFile r:link=\"rId3\"/><p:custDataLst><p:tags r:id=\"rId4\"/></p:custDataLst></p:nvPr>"));

        NonVisualPreservation kept = Preservation(run, 0);
        AssertSequence(LocalNames(kept.Application), "videoFile", "custDataLst");
        Assert.AreEqual(PreservedAnchor.BeforeChild(0), kept.Application[0].Anchor);
        Assert.AreEqual(PreservedAnchor.BeforeChild(0), kept.Application[1].Anchor);
    }

    // ---- the container ----

    [TestMethod]
    public void Container_UnknownAttributesAndChildren_AreAnchoredAmongTheKnownChildren()
    {
        Run run = Read(Sp(
            "<p:cNvPr id=\"2\" name=\"S\"/><f:one xmlns:f=\"urn:f\"/>",
            "<p:cNvSpPr/><f:two xmlns:f=\"urn:f\"/>",
            "<p:nvPr/>",
            " later=\"1\""));

        NonVisualPreservation kept = Preservation(run, 0);
        AssertSequence(LocalNames(kept.Container), "later", "one", "two");
        Assert.AreEqual(PreservedKind.Attribute, kept.Container[0].Kind);
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), kept.Container[1].Anchor, "One known child, p:cNvPr, comes first.");
        Assert.AreEqual(PreservedAnchor.BeforeChild(2), kept.Container[2].Anchor, "Two known children come before it.");
        Assert.IsEmpty(kept.CommonProperties);
        Assert.IsEmpty(kept.ShapeProperties);
    }

    [TestMethod]
    public void Container_WithNothingToKeep_HasNoPreservation()
    {
        Run run = Read(Sp());

        Assert.IsFalse(run.Reader.TryGetPreservation(run[0], out _));
        Assert.IsFalse(run[0].Preserved.Any(static payload => payload.LocalName == "nvSpPr"));
    }

    [TestMethod]
    public void Container_RepeatedChildren_AreKeptAfterTheFirst()
    {
        Run run = Read(Sp("<p:cNvPr id=\"2\" name=\"First\"/><p:cNvPr id=\"3\" name=\"Second\"/>"));

        Assert.AreEqual("First", run[0].Name);
        Assert.AreEqual(2u, run[0].Id);
        AssertSequence(LocalNames(Preservation(run, 0).Container), "cNvPr");
    }

    [TestMethod]
    public void Read_ForAKindWithoutAContainer_DeclinesBeforeReading()
    {
        var sink = new CollectingDiagnosticsSink();
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope);
        var tree = new ShapeTree();
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes("<p:nvPr xmlns:p=\"" + P + "\"/>")), SlidePart, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, tree, scope);
        _ = reader.Read();
        var services = new ShapeReadServices(context, recorder, preserver: null);

        bool read = new NonVisualPropertiesReader().Read(ShapeElementKind.SpTree, services, reader, new AutoShape());

        Assert.IsFalse(read);
    }

    [TestMethod]
    public void TransferPreservation_MovesWhatWasKeptToTheOtherShape()
    {
        Run run = Read(Sp("<p:cNvPr id=\"2\" name=\"S\" later=\"1\"/>"));
        var replacement = new AutoShape();

        run.Reader.TransferPreservation(run[0], replacement);

        Assert.IsFalse(run.Reader.TryGetPreservation(run[0], out _));
        Assert.IsTrue(run.Reader.TryGetPreservation(replacement, out NonVisualPreservation? kept));
        AssertSequence(LocalNames(kept.CommonProperties), "later");
    }

    // ---- the containers of the other kinds ----

    [TestMethod]
    public void Containers_OfGroupsAndGraphicFrames_AreRead()
    {
        Run run = Read(
            "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"3\" name=\"Group\" descr=\"g\"/><p:cNvGrpSpPr><a:grpSpLocks noUngrp=\"1\"/></p:cNvGrpSpPr><p:nvPr userDrawn=\"1\"/></p:nvGrpSpPr><p:grpSpPr/>"
            + Sp("<p:cNvPr id=\"4\" name=\"Inner\"/>")
            + "</p:grpSp>"
            + "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"9\" name=\"Frame\" hidden=\"1\"/><p:cNvGraphicFramePr><a:graphicFrameLocks noDrilldown=\"1\" noGrp=\"1\"/></p:cNvGraphicFramePr><p:nvPr/></p:nvGraphicFramePr>"
            + "<a:graphic><a:graphicData uri=\"urn:example\"/></a:graphic></p:graphicFrame>");

        var group = (GroupShape)run[0];
        Assert.AreEqual(3u, group.Id);
        Assert.AreEqual("Group", group.Name);
        Assert.AreEqual("g", group.AltText);
        Assert.AreEqual(ShapeLockFlags.Ungrouping, group.Locks);
        Assert.IsTrue(group.IsUserDrawn);
        Assert.AreEqual("Inner", group.Shapes[0].Name);
        Shape frame = run[1];
        Assert.AreEqual(9u, frame.Id);
        Assert.IsTrue(frame.IsHidden);
        Assert.AreEqual(ShapeLockFlags.Drilldown | ShapeLockFlags.Grouping, frame.Locks);
        AssertNoDiagnostics(run.Codes);
    }

    // ---- the lock elements ----

    // The attributes of each lock element and the flag each sets, written out from SR-SHP-030 to SR-SHP-033.
    private static readonly (string Name, ShapeLockFlags Flag)[] s_spLocks =
    [
        ("noGrp", ShapeLockFlags.Grouping),
        ("noSelect", ShapeLockFlags.Select),
        ("noRot", ShapeLockFlags.Rotate),
        ("noChangeAspect", ShapeLockFlags.AspectRatio),
        ("noMove", ShapeLockFlags.Move),
        ("noResize", ShapeLockFlags.Resize),
        ("noEditPoints", ShapeLockFlags.EditPoints),
        ("noAdjustHandles", ShapeLockFlags.AdjustHandles),
        ("noChangeArrowheads", ShapeLockFlags.ChangeArrowheads),
        ("noChangeShapeType", ShapeLockFlags.ChangeShapeType),
        ("noTextEdit", ShapeLockFlags.EditText),
    ];

    private static readonly (string Name, ShapeLockFlags Flag)[] s_grpSpLocks =
    [
        ("noGrp", ShapeLockFlags.Grouping),
        ("noUngrp", ShapeLockFlags.Ungrouping),
        ("noSelect", ShapeLockFlags.Select),
        ("noRot", ShapeLockFlags.Rotate),
        ("noChangeAspect", ShapeLockFlags.AspectRatio),
        ("noMove", ShapeLockFlags.Move),
        ("noResize", ShapeLockFlags.Resize),
    ];

    private static readonly (string Name, ShapeLockFlags Flag)[] s_graphicFrameLocks =
    [
        ("noGrp", ShapeLockFlags.Grouping),
        ("noDrilldown", ShapeLockFlags.Drilldown),
        ("noSelect", ShapeLockFlags.Select),
        ("noChangeAspect", ShapeLockFlags.AspectRatio),
        ("noMove", ShapeLockFlags.Move),
        ("noResize", ShapeLockFlags.Resize),
    ];

    private static readonly (string Name, ShapeLockFlags Flag)[] s_cxnSpLocks =
    [
        ("noGrp", ShapeLockFlags.Grouping),
        ("noSelect", ShapeLockFlags.Select),
        ("noRot", ShapeLockFlags.Rotate),
        ("noChangeAspect", ShapeLockFlags.AspectRatio),
        ("noMove", ShapeLockFlags.Move),
        ("noResize", ShapeLockFlags.Resize),
        ("noEditPoints", ShapeLockFlags.EditPoints),
        ("noAdjustHandles", ShapeLockFlags.AdjustHandles),
        ("noChangeArrowheads", ShapeLockFlags.ChangeArrowheads),
        ("noChangeShapeType", ShapeLockFlags.ChangeShapeType),
    ];

    private static readonly (string Name, ShapeLockFlags Flag)[] s_picLocks = [.. s_cxnSpLocks, ("noCrop", ShapeLockFlags.Crop)];

    // The shape element of a kind with the content of its lock element, and the shape that results.
    private static string ShapeWithLock(ShapeElementKind kind, string lockElement)
    {
        return kind switch
        {
            ShapeElementKind.Sp => Sp(cNvSpPr: "<p:cNvSpPr>" + lockElement + "</p:cNvSpPr>"),
            ShapeElementKind.GrpSp =>
                "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"2\" name=\"G\"/><p:cNvGrpSpPr>" + lockElement + "</p:cNvGrpSpPr><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/></p:grpSp>",
            ShapeElementKind.CxnSp =>
                "<p:cxnSp><p:nvCxnSpPr><p:cNvPr id=\"2\" name=\"C\"/><p:cNvCxnSpPr>" + lockElement + "</p:cNvCxnSpPr><p:nvPr/></p:nvCxnSpPr><p:spPr/></p:cxnSp>",
            _ =>
                "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"2\" name=\"F\"/><p:cNvGraphicFramePr>" + lockElement + "</p:cNvGraphicFramePr><p:nvPr/></p:nvGraphicFramePr>"
                + "<a:graphic><a:graphicData uri=\"urn:example\"/></a:graphic></p:graphicFrame>",
        };
    }

    private static void AssertEveryAttribute(ShapeElementKind kind, string elementName, (string Name, ShapeLockFlags Flag)[] attributes)
    {
        ShapeLockFlags all = ShapeLockFlags.None;
        foreach ((string name, ShapeLockFlags flag) in attributes)
        {
            Run set = Read(ShapeWithLock(kind, "<a:" + elementName + " " + name + "=\"1\"/>"));
            Assert.AreEqual(flag, set[0].Locks, elementName + "@" + name + "=1");
            Assert.IsEmpty(set.Codes);

            Run clear = Read(ShapeWithLock(kind, "<a:" + elementName + " " + name + "=\"0\"/>"));
            Assert.AreEqual(ShapeLockFlags.None, clear[0].Locks, elementName + "@" + name + "=0");

            Run text = Read(ShapeWithLock(kind, "<a:" + elementName + " " + name + "=\"true\"/>"));
            Assert.AreEqual(flag, text[0].Locks, elementName + "@" + name + "=true");
            all |= flag;
        }

        string every = string.Join(" ", attributes.Select(static attribute => attribute.Name + "=\"1\""));
        Run combined = Read(ShapeWithLock(kind, "<a:" + elementName + " " + every + "/>"));
        Assert.AreEqual(all, combined[0].Locks);
        Assert.AreEqual(all, combined[0].SupportedLocks, "Every attribute of the element is a supported flag of the kind.");
    }

    [TestMethod]
    public void SpLocks_MapEveryAttribute()
    {
        AssertEveryAttribute(ShapeElementKind.Sp, "spLocks", s_spLocks);
    }

    [TestMethod]
    public void GrpSpLocks_MapEveryAttribute()
    {
        AssertEveryAttribute(ShapeElementKind.GrpSp, "grpSpLocks", s_grpSpLocks);
    }

    [TestMethod]
    public void GraphicFrameLocks_MapEveryAttribute()
    {
        AssertEveryAttribute(ShapeElementKind.GraphicFrame, "graphicFrameLocks", s_graphicFrameLocks);
    }

    [TestMethod]
    public void CxnSpLocks_MapEveryAttribute()
    {
        AssertEveryAttribute(ShapeElementKind.CxnSp, "cxnSpLocks", s_cxnSpLocks);
    }

    [TestMethod]
    public void PicLocksAndCpLocks_MapTheirAttributes()
    {
        AssertFlagsOfStandaloneElement(ShapeElementKind.Pic, "<a:picLocks xmlns:a=\"" + A + "\"", s_picLocks);
        AssertFlagsOfStandaloneElement(ShapeElementKind.ContentPart, "<a14:cpLocks xmlns:a14=\"" + A14 + "\"", s_cxnSpLocks);
    }

    private static void AssertFlagsOfStandaloneElement(ShapeElementKind kind, string elementStart, (string Name, ShapeLockFlags Flag)[] attributes)
    {
        ShapeLockFlags all = ShapeLockFlags.None;
        foreach ((string name, ShapeLockFlags flag) in attributes)
        {
            Assert.AreEqual(flag, ReadFlags(kind, elementStart + " " + name + "=\"1\"/>"), elementStart + " " + name);
            Assert.AreEqual(ShapeLockFlags.None, ReadFlags(kind, elementStart + " " + name + "=\"0\"/>"), elementStart + " " + name + "=0");
            all |= flag;
        }

        string every = string.Join(" ", attributes.Select(static attribute => attribute.Name + "=\"1\""));
        Assert.AreEqual(all, ReadFlags(kind, elementStart + " " + every + "/>"));
    }

    private static ShapeLockFlags ReadFlags(ShapeElementKind kind, string element)
    {
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(element)), SlidePart, ownsStream: true);
        _ = reader.Read();
        return LockReader.ReadFlags(context, reader, kind);
    }

    [TestMethod]
    public void LockReader_ElementNames_FollowTheKinds()
    {
        Assert.IsTrue(LockReader.IsLockElement(ShapeElementKind.Sp, A, "spLocks"));
        Assert.IsTrue(LockReader.IsLockElement(ShapeElementKind.GrpSp, A, "grpSpLocks"));
        Assert.IsTrue(LockReader.IsLockElement(ShapeElementKind.GraphicFrame, A, "graphicFrameLocks"));
        Assert.IsTrue(LockReader.IsLockElement(ShapeElementKind.CxnSp, A, "cxnSpLocks"));
        Assert.IsTrue(LockReader.IsLockElement(ShapeElementKind.Pic, A, "picLocks"));
        Assert.IsTrue(LockReader.IsLockElement(ShapeElementKind.ContentPart, A14, "cpLocks"));
        Assert.IsFalse(LockReader.IsLockElement(ShapeElementKind.Sp, A, "cxnSpLocks"));
        Assert.IsFalse(LockReader.IsLockElement(ShapeElementKind.ContentPart, A, "cpLocks"));
        Assert.IsFalse(LockReader.IsLockElement(ShapeElementKind.SpTree, A, "spLocks"));
    }

    [TestMethod]
    public void LockElement_WithoutFlags_IsRememberedAsPresent()
    {
        Run run = Read(
            ShapeWithLock(ShapeElementKind.Sp, "<a:spLocks/>")
            + Sp("<p:cNvPr id=\"3\" name=\"none\"/>", "<p:cNvSpPr/>"));

        Assert.AreEqual(ShapeLockFlags.None, run[0].Locks);
        Assert.IsTrue(Preservation(run, 0).HasLockElement, "FR-SHP-044: the element is written back although it sets no flag.");
        Assert.IsFalse(run.Reader.TryGetPreservation(run[1], out _));
    }

    [TestMethod]
    public void LockElement_AttributesOfAnotherKind_AreKeptNotMapped()
    {
        Run run = Read(ShapeWithLock(ShapeElementKind.Sp, "<a:spLocks noMove=\"1\" noUngrp=\"1\" noCrop=\"1\" later=\"x\"/>"));

        Assert.AreEqual(ShapeLockFlags.Move, run[0].Locks);
        NonVisualPreservation kept = Preservation(run, 0);
        AssertSequence(LocalNames(kept.Locks), "noUngrp", "noCrop", "later");
        Assert.IsTrue(kept.Locks.All(static payload => payload.Kind == PreservedKind.Attribute));
        Assert.IsEmpty(kept.ShapeProperties, "The payloads of the lock element are not listed with the element that holds it.");
        AssertNoDiagnostics(run.Codes);
    }

    [TestMethod]
    public void LockElement_ExtensionListAndChildren_AreKeptInTheirOwnElement()
    {
        Run run = Read(ShapeWithLock(
            ShapeElementKind.Sp,
            "<a:spLocks noRot=\"1\"><f:first xmlns:f=\"urn:f\"/><a:extLst>" + Ext(UnknownA) + Ext(UnknownB) + "</a:extLst></a:spLocks>"));

        Assert.AreEqual(ShapeLockFlags.Rotate, run[0].Locks);
        NonVisualPreservation kept = Preservation(run, 0);
        Assert.AreEqual(3, kept.Locks.Length);
        Assert.AreEqual("first", kept.Locks[0].LocalName);
        Assert.AreEqual(UnknownA, kept.Locks[1].ExtensionUri);
        Assert.AreEqual(UnknownB, kept.Locks[2].ExtensionUri);
        Assert.AreEqual(2, kept.LocksExtensions!.Entries.Length);
        Assert.IsEmpty(kept.ShapeProperties);
    }

    [TestMethod]
    public void LockElement_InvalidBoolean_IsReported()
    {
        Run run = Read(ShapeWithLock(ShapeElementKind.Sp, "<a:spLocks noMove=\"sometimes\" noRot=\"1\"/>"));

        Assert.AreEqual(ShapeLockFlags.Rotate, run[0].Locks);
        AssertSequence(run.Codes, "PS0414");
    }

    [TestMethod]
    public void LockElement_InAnotherNamespace_IsNotALockElement()
    {
        Run run = Read(Sp(cNvSpPr: "<p:cNvSpPr><p:spLocks noMove=\"1\"/></p:cNvSpPr>"));

        Assert.AreEqual(ShapeLockFlags.None, run[0].Locks);
        Assert.IsFalse(Preservation(run, 0).HasLockElement);
        AssertSequence(LocalNames(Preservation(run, 0).ShapeProperties), "spLocks");
    }

    // ---- helpers ----

    private static void AssertSequence<T>(IEnumerable<T> actual, params T[] expected)
    {
        T[] values = actual.ToArray();
        CollectionAssert.AreEqual(expected, values, "Actual: " + string.Join(", ", values));
    }

    private static void AssertNoDiagnostics(string[] codes)
    {
        Assert.AreEqual(0, codes.Length, "Diagnostics: " + string.Join(", ", codes));
    }
}
