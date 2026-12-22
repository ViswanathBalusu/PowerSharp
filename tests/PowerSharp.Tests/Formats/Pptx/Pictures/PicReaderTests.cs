// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Pictures;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Pictures;

/// <summary>
/// Tests of the reader of <c>p:pic</c> and of the non-visual picture properties (T14.01.03, SR-IMG-001 to SR-IMG-005, SR-IMG-009, FR-IMG-022, FR-IMG-023): the mapping of the children, the eleven
/// <c>a:picLocks</c> attributes, <c>preferRelativeResize</c> and <c>isPhoto</c> with their defaults, the missing <c>p:blipFill</c> with PS1423, and the extension lists. The documents are written by
/// hand and the expected values come from ECMA-376 Part 1 (the attribute tables of <c>CT_PictureLocking</c>, <c>CT_NonVisualPictureProperties</c> and <c>CT_ApplicationNonVisualDrawingProps</c>),
/// not from the reader. One pixel at 96 DPI is 9,525 EMU, so a 200 by 100 pixel PNG without resolution is 1,905,000 by 952,500 EMU.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-IMG-001")]
[Requirement("SR-IMG-002")]
[Requirement("SR-IMG-003")]
[Requirement("SR-IMG-004")]
[Requirement("SR-IMG-005")]
[Requirement("SR-IMG-009")]
[Requirement("FR-IMG-022")]
[Requirement("FR-IMG-023")]
public sealed class PicReaderTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
    private const string ImageType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";
    private const string UnknownA = "{11111111-2222-3333-4444-555555555555}";
    private const string UnknownB = "{AAAAAAAA-2222-3333-4444-555555555555}";
    private const string MediaUri = "{DAA4B4D4-6D71-4841-9C94-3DE7FCFB9230}";
    private const string ImagePart = "/ppt/media/image1.png";

    private static readonly Guid s_seed = new("7a1c4e92-5b3d-4f08-9c6a-2d8e1f0b3a47");

    private static readonly (string Attribute, PictureLocks Expected)[] s_lockAttributes =
    [
        ("noGrp", new PictureLocks(NoGrouping: true)),
        ("noSelect", new PictureLocks(NoSelect: true)),
        ("noRot", new PictureLocks(NoRotation: true)),
        ("noChangeAspect", new PictureLocks(NoChangeAspect: true)),
        ("noMove", new PictureLocks(NoMove: true)),
        ("noResize", new PictureLocks(NoResize: true)),
        ("noEditPoints", new PictureLocks(NoEditPoints: true)),
        ("noAdjustHandles", new PictureLocks(NoAdjustHandles: true)),
        ("noChangeArrowheads", new PictureLocks(NoChangeArrowheads: true)),
        ("noChangeShapeType", new PictureLocks(NoChangeShapeType: true)),
        ("noCrop", new PictureLocks(NoCrop: true)),
    ];

    // ---- harness ----

    private sealed class Run
    {
        public required ShapeTree Tree { get; init; }

        public required NonVisualPropertiesReader NonVisual { get; init; }

        public required PicReader Pictures { get; init; }

        public required string[] Codes { get; init; }

        public required Presentation Presentation { get; init; }

        public required BlobId ImageId { get; init; }

        public Shape this[int index] => Tree.Shapes[index];

        public PictureFrame Frame(int index)
        {
            return (PictureFrame)Tree.Shapes[index];
        }

        public PicPreservation Kept(int index)
        {
            Assert.IsTrue(Pictures.TryGetPreservation(Tree.Shapes[index], out PicPreservation? preservation), "The picture was read by the reader.");
            return preservation;
        }

        public NonVisualPreservation NonVisualKept(int index)
        {
            Assert.IsTrue(NonVisual.TryGetPreservation(Tree.Shapes[index], out NonVisualPreservation? preservation), "The picture has non-visual content kept.");
            return preservation;
        }
    }

    // A PNG header: signature, IHDR (8-bit RGBA) and IEND. The sniffer does not check CRCs.
    private static byte[] Png(int width, int height)
    {
        var bytes = new List<byte>([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        byte[] ihdr = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(ihdr, (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(ihdr.AsSpan(4), (uint)height);
        ihdr[8] = 8;
        ihdr[9] = 6;
        AddChunk(bytes, "IHDR", ihdr);
        AddChunk(bytes, "IEND", []);
        return [.. bytes];
    }

    private static void AddChunk(List<byte> bytes, string type, byte[] body)
    {
        byte[] length = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(length, (uint)body.Length);
        bytes.AddRange(length);
        bytes.AddRange(Encoding.ASCII.GetBytes(type));
        bytes.AddRange(body);
        bytes.AddRange(new byte[4]);
    }

    private static Run Read(string treeContent, Action<ShapeTreeSeams>? configure = null, Action<PicReader>? configureReader = null, Action<NonVisualPropertiesReader>? configureNonVisual = null)
    {
        string xml = "<p:sld xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:p14=\"" + P14 + "\">"
            + "<p:cSld><p:spTree>" + treeContent + "</p:spTree></p:cSld></p:sld>";
        var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        BlobId imageId = presentation.Blobs.Add(Png(200, 100));
        var relationships = new RelationshipCollection(PartName.Parse(SlidePart));
        _ = relationships.Add(ImageType, "../media/image1.png", TargetMode.Internal, "rId2");
        _ = relationships.Add(ImageType, "../media/missing.png", TargetMode.Internal, "rId9");
        var host = new RelationshipBlipHost(
            relationships,
            part => string.Equals(part.Value, ImagePart, StringComparison.Ordinal) ? new ImageReference(imageId, "image/png", ImagePart) : null);

        var sink = new CollectingDiagnosticsSink();
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope);
        var tree = new ShapeTree();
        tree.AttachTo(presentation);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, tree, scope);
        while (reader.Read() && !(reader.NodeType == XmlNodeType.Element && reader.LocalName == "spTree"))
        {
        }

        var nonVisual = new NonVisualPropertiesReader();
        var pictures = new PicReader(nonVisual, host);
        configureReader?.Invoke(pictures);
        configureNonVisual?.Invoke(nonVisual);
        var seams = new ShapeTreeSeams();
        nonVisual.Register(seams);
        pictures.Register(seams);
        configure?.Invoke(seams);
        _ = new ShapeTreeReader(context, reader, recorder, preserver: null, seams).Read(tree);
        while (reader.Read())
        {
        }

        recorder.Complete();
        return new Run
        {
            Tree = tree,
            NonVisual = nonVisual,
            Pictures = pictures,
            Presentation = presentation,
            ImageId = imageId,
            Codes = [.. sink.Diagnostics.Select(static d => d.Code.Value)],
        };
    }

    private static string Fill(string content = "<a:blip r:embed=\"rId2\"/><a:stretch><a:fillRect/></a:stretch>")
    {
        return "<p:blipFill>" + content + "</p:blipFill>";
    }

    private static string NvPicPr(string cNvPr = "<p:cNvPr id=\"4\" name=\"Picture 3\"/>", string cNvPicPr = "<p:cNvPicPr/>", string nvPr = "<p:nvPr/>")
    {
        return "<p:nvPicPr>" + cNvPr + cNvPicPr + nvPr + "</p:nvPicPr>";
    }

    private static string Pic(string? nonVisual = null, string? fill = null, string spPr = "<p:spPr/>", string extra = "", string attributes = "")
    {
        return "<p:pic" + attributes + ">" + (nonVisual ?? NvPicPr()) + (fill ?? Fill()) + spPr + extra + "</p:pic>";
    }

    private static string Ext(string uri, string content = "<x:k xmlns:x=\"urn:x\"/>", string prefix = "a")
    {
        return "<" + prefix + ":ext uri=\"" + uri + "\">" + content + "</" + prefix + ":ext>";
    }

    private static string[] LocalNames(IEnumerable<PreservedPayload> payloads)
    {
        return [.. payloads.Select(static payload => payload.LocalName)];
    }

    private static Size2D Emu(long width, long height)
    {
        return new Size2D(new Length(width), new Length(height));
    }

    private static void AssertCodes(Run run, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, run.Codes);
    }

    private static void AssertNoDiagnostics(Run run)
    {
        Assert.AreEqual(0, run.Codes.Length, "Diagnostics: " + string.Join(", ", run.Codes));
    }

    // ---- SR-IMG-001: the element and its children ----

    [TestMethod]
    public void Pic_WithAllChildren_IsAPictureFrameWithItsValues()
    {
        Run run = Read(Pic(
            NvPicPr("<p:cNvPr id=\"4\" name=\"Picture 3\" descr=\"A cat\"/>"),
            Fill("<a:blip r:embed=\"rId2\"/><a:srcRect l=\"10000\" t=\"20000\"/><a:stretch><a:fillRect/></a:stretch>"),
            "<p:spPr><a:xfrm><a:off x=\"100\" y=\"200\"/><a:ext cx=\"3810000\" cy=\"1905000\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr>"));

        Assert.AreEqual(1, run.Tree.Shapes.Count);
        PictureFrame frame = run.Frame(0);
        Assert.AreEqual(ShapeKind.Picture, frame.Kind);
        Assert.AreEqual(4u, frame.Id);
        Assert.AreEqual("Picture 3", frame.Name);
        Assert.AreEqual("A cat", frame.AltText);
        Assert.AreEqual(new ImageReference(run.ImageId, "image/png", ImagePart), frame.Image);
        Assert.AreEqual(run.ImageId, frame.Fill.Blip.Image!.Value.Id);
        Assert.AreEqual(new RelativeRect(new Ratio(10_000), new Ratio(20_000), Ratio.Zero, Ratio.Zero), frame.Fill.SourceRect);
        Assert.IsInstanceOfType<StretchMode>(frame.Fill.Mode);
        Assert.AreEqual(Emu(1_905_000, 952_500), frame.NaturalSize);
        AssertNoDiagnostics(run);
    }

    [TestMethod]
    public void Pic_ChildrenInAnyOrder_AreReadByName()
    {
        Run run = Read("<p:pic><p:spPr/>" + Fill() + NvPicPr("<p:cNvPr id=\"7\" name=\"Late\"/>") + "</p:pic>");

        PictureFrame frame = run.Frame(0);
        Assert.AreEqual(7u, frame.Id);
        Assert.AreEqual("Late", frame.Name);
        Assert.AreEqual(run.ImageId, frame.Image!.Value.Id);
        Assert.AreEqual(0, run.Codes.Length);
    }

    [TestMethod]
    public void Pic_NeighbouringShapes_AreReadInTheirOwnTurn()
    {
        Run run = Read(
            "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"S\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>"
            + Pic(NvPicPr("<p:cNvPr id=\"3\" name=\"P1\"/>"))
            + Pic(NvPicPr("<p:cNvPr id=\"4\" name=\"P2\"/>")));

        Assert.AreEqual(3, run.Tree.Shapes.Count);
        Assert.IsInstanceOfType<AutoShape>(run[0]);
        Assert.AreEqual("P1", run.Frame(1).Name);
        Assert.AreEqual("P2", run.Frame(2).Name);
    }

    [TestMethod]
    public void Pic_UnknownChildAndAttribute_AreKeptVerbatim()
    {
        Run run = Read(Pic(extra: "<f:later xmlns:f=\"urn:f\"/>", attributes: " f:note=\"1\" xmlns:f=\"urn:f\""));

        PictureFrame frame = run.Frame(0);
        Assert.IsTrue(frame.Preserved.Any(static payload => payload.Kind == PreservedKind.Attribute && payload.LocalName == "note"));
        PreservedPayload later = frame.Preserved.Single(static payload => payload.LocalName == "later");
        // nvPicPr, blipFill (known) and the spPr that nobody reads (kept): the unknown child follows three children of the element, two of them known.
        Assert.AreEqual(PreservedAnchor.BeforeChild(2), later.Anchor);
    }

    [TestMethod]
    public void Pic_RepeatedBlipFill_KeepsTheFirstAndPreservesTheSecond()
    {
        string other = "<p:blipFill><a:blip r:embed=\"rId9\"/><a:stretch/></p:blipFill>";
        Run run = Read(Pic(extra: other));

        PictureFrame frame = run.Frame(0);
        Assert.AreEqual(run.ImageId, frame.Image!.Value.Id);
        Assert.AreEqual(1, frame.Preserved.Count(static payload => payload.LocalName == "blipFill"));
        Assert.IsFalse(run.Kept(0).IsBlipFillMissing);
    }

    // ---- SR-IMG-002: the missing p:blipFill ----

    [TestMethod]
    public void MissingBlipFill_IsAnEmptyFillWithPs1423()
    {
        Run run = Read("<p:pic>" + NvPicPr() + "<p:spPr/></p:pic>");

        PictureFrame frame = run.Frame(0);
        Assert.IsNull(frame.Image);
        Assert.IsNull(frame.Fill.Blip.Image);
        Assert.IsNull(frame.NaturalSize);
        Assert.IsTrue(run.Kept(0).IsBlipFillMissing);
        AssertCodes(run, "PS1423");
        Assert.AreEqual(4u, frame.Id);
    }

    [TestMethod]
    public void EmptyPicElement_IsAFrameWithAnEmptyFillAndPs1423()
    {
        Run run = Read("<p:pic/>");

        Assert.AreEqual(1, run.Tree.Shapes.Count);
        Assert.IsInstanceOfType<PictureFrame>(run[0]);
        Assert.IsTrue(run.Kept(0).IsBlipFillMissing);
        AssertCodes(run, "PS1423");
    }

    [TestMethod]
    public void EachPicWithoutBlipFill_ReportsItsOwnPs1423()
    {
        Run run = Read("<p:pic>" + NvPicPr("<p:cNvPr id=\"7\" name=\"w\"/>") + "</p:pic>" + Pic() + "<p:pic>" + NvPicPr("<p:cNvPr id=\"8\" name=\"x\"/>") + "</p:pic>");

        AssertCodes(run, "PS1423", "PS1423");
        Assert.IsTrue(run.Kept(0).IsBlipFillMissing);
        Assert.IsFalse(run.Kept(1).IsBlipFillMissing);
        Assert.IsTrue(run.Kept(2).IsBlipFillMissing);
    }

    [TestMethod]
    public void PresentBlipFill_ReportsNothing()
    {
        Run run = Read(Pic());

        Assert.IsFalse(run.Kept(0).IsBlipFillMissing);
        AssertNoDiagnostics(run);
    }

    [TestMethod]
    public void BlipFill_WithADanglingRelationship_KeepsItsDetailsForTheWriter()
    {
        Run run = Read(Pic(fill: Fill("<a:blip r:embed=\"rId9\"/><a:stretch/>")));

        Assert.IsNull(run.Frame(0).Image);
        Assert.AreEqual("rId9", run.Kept(0).FillDetails.Blip!.DanglingEmbedId);
        AssertCodes(run, "PS1003");
    }

    // ---- SR-IMG-003: preferRelativeResize ----

    [TestMethod]
    public void PreferRelativeResize_Absent_IsTrueAndNotDeclared()
    {
        Run run = Read(Pic());

        Assert.IsTrue(run.Frame(0).PreferRelativeResize);
        Assert.IsFalse(run.NonVisual.TryGetPreservation(run[0], out NonVisualPreservation? kept) && kept.DeclaredAttributes.HasFlag(NonVisualAttributes.PreferRelativeResize));
    }

    [TestMethod]
    [DataRow("0")]
    [DataRow("false")]
    public void PreferRelativeResize_False_IsFalseAndDeclared(string value)
    {
        Run run = Read(Pic(NvPicPr(cNvPicPr: "<p:cNvPicPr preferRelativeResize=\"" + value + "\"/>")));

        Assert.IsFalse(run.Frame(0).PreferRelativeResize);
        Assert.IsTrue(run.NonVisualKept(0).DeclaredAttributes.HasFlag(NonVisualAttributes.PreferRelativeResize));
        AssertNoDiagnostics(run);
    }

    [TestMethod]
    [DataRow("1")]
    [DataRow("true")]
    public void PreferRelativeResize_ExplicitTrue_IsTrueAndDeclaredSoThatTheWriterKeepsIt(string value)
    {
        Run run = Read(Pic(NvPicPr(cNvPicPr: "<p:cNvPicPr preferRelativeResize=\"" + value + "\"/>")));

        Assert.IsTrue(run.Frame(0).PreferRelativeResize);
        Assert.IsTrue(run.NonVisualKept(0).DeclaredAttributes.HasFlag(NonVisualAttributes.PreferRelativeResize));
        Assert.AreEqual(0, run.NonVisualKept(0).ShapeProperties.Length, "The attribute is mapped, not kept as unknown.");
    }

    [TestMethod]
    public void PreferRelativeResize_Invalid_IsTheDefaultWithPs0414()
    {
        Run run = Read(Pic(NvPicPr(cNvPicPr: "<p:cNvPicPr preferRelativeResize=\"maybe\"/>")));

        Assert.IsTrue(run.Frame(0).PreferRelativeResize);
        AssertCodes(run, "PS0414");
    }

    [TestMethod]
    public void CNvPicPr_UnknownAttribute_IsKeptWithoutTheKnownOne()
    {
        Run run = Read(Pic(NvPicPr(cNvPicPr: "<p:cNvPicPr preferRelativeResize=\"0\" f:later=\"1\" xmlns:f=\"urn:f\"/>")));

        Assert.IsFalse(run.Frame(0).PreferRelativeResize);
        NonVisualPreservation kept = run.NonVisualKept(0);
        Assert.AreEqual(1, kept.ShapeProperties.Length);
        Assert.AreEqual(PreservedKind.Attribute, kept.ShapeProperties[0].Kind);
        Assert.AreEqual("later", kept.ShapeProperties[0].LocalName);
    }

    // ---- SR-IMG-004: a:picLocks ----

    [TestMethod]
    public void PicLocks_Absent_AreAllFalse()
    {
        Run run = Read(Pic());

        Assert.AreEqual(default, run.Frame(0).Locks);
        Assert.IsFalse(run.Frame(0).Locks.HasAny);
        Assert.IsFalse(run.NonVisual.TryGetPreservation(run[0], out NonVisualPreservation? kept) && kept.HasLockElement);
    }

    [TestMethod]
    public void PicLocks_EmptyElement_IsAllFalseAndTheElementIsRemembered()
    {
        Run run = Read(Pic(NvPicPr(cNvPicPr: "<p:cNvPicPr><a:picLocks/></p:cNvPicPr>")));

        Assert.AreEqual(default, run.Frame(0).Locks);
        Assert.IsTrue(run.NonVisualKept(0).HasLockElement);
    }

    [TestMethod]
    public void PicLocks_EachAttributeAlone_SetsOnlyItsMember()
    {
        Assert.AreEqual(11, s_lockAttributes.Length);
        foreach ((string attribute, PictureLocks expected) in s_lockAttributes)
        {
            Run run = Read(Pic(NvPicPr(cNvPicPr: "<p:cNvPicPr><a:picLocks " + attribute + "=\"1\"/></p:cNvPicPr>")));

            Assert.AreEqual(expected, run.Frame(0).Locks, attribute);
            Assert.AreEqual(0, run.Codes.Length, attribute);
        }
    }

    [TestMethod]
    public void PicLocks_AllEleven_AreAllTrue()
    {
        string attributes = string.Join(" ", s_lockAttributes.Select(static pair => pair.Attribute + "=\"true\""));
        Run run = Read(Pic(NvPicPr(cNvPicPr: "<p:cNvPicPr><a:picLocks " + attributes + "/></p:cNvPicPr>")));

        var all = new PictureLocks(true, true, true, true, true, true, true, true, true, true, true);
        Assert.AreEqual(all, run.Frame(0).Locks);
    }

    [TestMethod]
    public void PicLocks_ExplicitFalse_IsFalseAndDeclared()
    {
        Run run = Read(Pic(NvPicPr(cNvPicPr: "<p:cNvPicPr><a:picLocks noChangeAspect=\"0\" noCrop=\"1\"/></p:cNvPicPr>")));

        Assert.AreEqual(new PictureLocks(NoCrop: true), run.Frame(0).Locks);
        Assert.AreEqual(ShapeLockFlags.AspectRatio | ShapeLockFlags.Crop, run.NonVisualKept(0).DeclaredLockAttributes);
    }

    [TestMethod]
    public void PicLocks_SeenThroughShapeLocks_AreTheSameFlags()
    {
        Run run = Read(Pic(NvPicPr(cNvPicPr: "<p:cNvPicPr><a:picLocks noGrp=\"1\" noRot=\"1\" noCrop=\"1\"/></p:cNvPicPr>")));

        Assert.AreEqual(ShapeLockFlags.Grouping | ShapeLockFlags.Rotate | ShapeLockFlags.Crop, run[0].Locks);
        Assert.AreEqual(new PictureLocks(NoGrouping: true, NoRotation: true, NoCrop: true), run.Frame(0).Locks);
    }

    [TestMethod]
    public void PicLocks_UnknownAttributeAndChild_AreKeptInTheirOwnElement()
    {
        Run run = Read(Pic(NvPicPr(cNvPicPr: "<p:cNvPicPr><a:picLocks noMove=\"1\" noUngrp=\"1\"><f:first xmlns:f=\"urn:f\"/></a:picLocks></p:cNvPicPr>")));

        Assert.AreEqual(new PictureLocks(NoMove: true), run.Frame(0).Locks);
        NonVisualPreservation kept = run.NonVisualKept(0);
        Assert.AreEqual(2, kept.Locks.Length);
        Assert.AreEqual("noUngrp", kept.Locks[0].LocalName);
        Assert.AreEqual("first", kept.Locks[1].LocalName);
    }

    [TestMethod]
    public void PicLocksReader_Standalone_ReadsTheSameAttributes()
    {
        foreach ((string attribute, PictureLocks expected) in s_lockAttributes)
        {
            Assert.AreEqual(expected, ReadStandalone("<a:picLocks xmlns:a=\"" + A + "\" " + attribute + "=\"1\"/>"), attribute);
        }

        Assert.AreEqual(default, ReadStandalone("<a:picLocks xmlns:a=\"" + A + "\"/>"));
        Assert.AreEqual(new PictureLocks(NoCrop: true), ReadStandalone("<a:picLocks xmlns:a=\"" + A + "\" noCrop=\"1\" noMove=\"0\"/>"));
    }

    [TestMethod]
    public void PicLocksReader_OnAnotherElement_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => ReadStandalone("<a:spLocks xmlns:a=\"" + A + "\"/>"));
    }

    private static PictureLocks ReadStandalone(string xml)
    {
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
        while (reader.Read() && reader.NodeType != XmlNodeType.Element)
        {
        }

        return PicLocksReader.Read(context, reader);
    }

    // ---- SR-IMG-005: isPhoto ----

    [TestMethod]
    public void IsPhoto_Absent_IsFalse()
    {
        Run run = Read(Pic());

        Assert.IsFalse(run.Frame(0).IsPhoto);
    }

    [TestMethod]
    [DataRow("1", true)]
    [DataRow("true", true)]
    [DataRow("0", false)]
    [DataRow("false", false)]
    public void IsPhoto_Present_MapsAndIsDeclared(string value, bool expected)
    {
        Run run = Read(Pic(NvPicPr(nvPr: "<p:nvPr isPhoto=\"" + value + "\"/>")));

        Assert.AreEqual(expected, run.Frame(0).IsPhoto);
        Assert.IsTrue(run.NonVisualKept(0).DeclaredAttributes.HasFlag(NonVisualAttributes.IsPhoto));
        AssertNoDiagnostics(run);
    }

    [TestMethod]
    public void NvPr_Placeholder_IsReadForAPicture()
    {
        Run run = Read(Pic(NvPicPr(nvPr: "<p:nvPr><p:ph type=\"pic\" idx=\"13\"/></p:nvPr>")));

        Placeholder marker = run.Frame(0).Placeholder!.Value;
        Assert.AreEqual(PlaceholderType.Picture, marker.Type);
        Assert.AreEqual(13u, marker.Index);
    }

    // ---- FR-IMG-022: extension lists ----

    [TestMethod]
    public void CNvPicPr_ExtensionList_IsPreservedInOrder()
    {
        Run run = Read(Pic(NvPicPr(cNvPicPr: "<p:cNvPicPr><a:extLst>" + Ext(UnknownA) + Ext(UnknownB) + "</a:extLst></p:cNvPicPr>")));

        NonVisualPreservation kept = run.NonVisualKept(0);
        Assert.AreEqual(2, kept.ShapePropertiesExtensions!.Entries.Length);
        Assert.AreEqual(UnknownA, kept.ShapeProperties[0].ExtensionUri);
        Assert.AreEqual(UnknownB, kept.ShapeProperties[1].ExtensionUri);
        Assert.IsTrue(kept.ShapeProperties.All(static payload => payload.Kind == PreservedKind.Extension));
    }

    [TestMethod]
    public void PicLocks_ExtensionList_IsPreservedAndTheFlagsStillMap()
    {
        Run run = Read(Pic(NvPicPr(cNvPicPr: "<p:cNvPicPr><a:picLocks noChangeAspect=\"1\"><a:extLst>" + Ext(UnknownA) + "</a:extLst></a:picLocks></p:cNvPicPr>")));

        Assert.AreEqual(new PictureLocks(NoChangeAspect: true), run.Frame(0).Locks);
        NonVisualPreservation kept = run.NonVisualKept(0);
        Assert.AreEqual(1, kept.LocksExtensions!.Entries.Length);
        Assert.AreEqual(UnknownA, kept.Locks.Single().ExtensionUri);
    }

    [TestMethod]
    public void NvPr_ExtensionContent_IsPreserved()
    {
        Run run = Read(Pic(NvPicPr(nvPr: "<p:nvPr isPhoto=\"1\"><p:extLst>" + Ext(UnknownA, prefix: "p") + "</p:extLst></p:nvPr>")));

        Assert.IsTrue(run.Frame(0).IsPhoto);
        NonVisualPreservation kept = run.NonVisualKept(0);
        Assert.AreEqual(UnknownA, kept.Application.Single().ExtensionUri);
        Assert.AreEqual(1, kept.ApplicationExtensions!.Entries.Length);
    }

    [TestMethod]
    public void PicExtensionList_IsPreservedWithItsLayout()
    {
        Run run = Read(Pic(extra: "<p:extLst>" + Ext(UnknownA, prefix: "p") + Ext(UnknownB, prefix: "p") + "</p:extLst>"));

        PicPreservation kept = run.Kept(0);
        Assert.AreEqual(2, kept.Extensions!.Entries.Length);
        Assert.AreEqual(UnknownA, kept.Extensions.Entries[0].Payload!.ExtensionUri);
        Assert.AreEqual(UnknownB, kept.Extensions.Entries[1].Payload!.ExtensionUri);
        Assert.AreEqual(2, run.Frame(0).Preserved.Count(static payload => payload.Kind == PreservedKind.Extension && payload.Anchor.Equals(PreservedAnchor.ExtensionList)));
    }

    [TestMethod]
    public void NoExtensionLists_LeaveNothingKept()
    {
        Run run = Read(Pic());

        Assert.IsNull(run.Kept(0).Extensions);
        Assert.IsFalse(run.Frame(0).Preserved.Any(static payload => payload.Kind == PreservedKind.Extension));
    }

    // ---- FR-IMG-023: media ----

    [TestMethod]
    [DataRow("<a:audioCd><a:st track=\"1\"/><a:end track=\"2\"/></a:audioCd>", "Audio")]
    [DataRow("<a:wavAudioFile r:embed=\"rId2\"/>", "Audio")]
    [DataRow("<a:audioFile r:link=\"rId2\"/>", "Audio")]
    [DataRow("<a:videoFile r:link=\"rId2\"/>", "Video")]
    [DataRow("<a:quickTimeFile r:link=\"rId2\"/>", "Video")]
    public void LegacyMediaElement_SelectsTheMediaKind(string element, string expected)
    {
        Run run = Read(Pic(NvPicPr(nvPr: "<p:nvPr>" + element + "</p:nvPr>")));

        Assert.AreEqual(Enum.Parse<PictureMediaKind>(expected), run.Kept(0).Media);
        Assert.IsInstanceOfType<PictureFrame>(run[0]);
    }

    [TestMethod]
    public void MediaExtension_WithoutALegacyElement_IsUnspecifiedMedia()
    {
        string media = "<p14:media r:embed=\"rId2\"/>";
        Run run = Read(Pic(NvPicPr(nvPr: "<p:nvPr><p:extLst>" + Ext(MediaUri, media, "p") + "</p:extLst></p:nvPr>")));

        Assert.AreEqual(PictureMediaKind.Unspecified, run.Kept(0).Media);
        Assert.AreEqual(MediaUri, run.NonVisualKept(0).Application.Single().ExtensionUri);
    }

    [TestMethod]
    public void MediaExtension_WithALegacyElement_TheLegacyElementDecides()
    {
        string extension = "<p:extLst>" + Ext(MediaUri, "<p14:media r:embed=\"rId2\"/>", "p") + "</p:extLst>";
        Run run = Read(Pic(NvPicPr(nvPr: "<p:nvPr><a:videoFile r:link=\"rId2\"/>" + extension + "</p:nvPr>")));

        Assert.AreEqual(PictureMediaKind.Video, run.Kept(0).Media);
    }

    [TestMethod]
    public void PlainPicture_IsNotMedia()
    {
        Run run = Read(Pic(NvPicPr(nvPr: "<p:nvPr><p:extLst>" + Ext(UnknownA, prefix: "p") + "</p:extLst></p:nvPr>")));

        Assert.AreEqual(PictureMediaKind.None, run.Kept(0).Media);
    }

    [TestMethod]
    public void MediaElement_KeepsItsPosterFillAndIsKeptVerbatimWithoutAnOwnerReader()
    {
        Run run = Read(Pic(NvPicPr(nvPr: "<p:nvPr><a:videoFile r:link=\"rId2\"/></p:nvPr>")));

        PictureFrame frame = run.Frame(0);
        Assert.AreEqual(run.ImageId, frame.Image!.Value.Id);
        AssertSequence(LocalNames(run.NonVisualKept(0).Application), "videoFile");
    }

    [TestMethod]
    public void MediaElement_TakenByAnOwnerReader_StillMakesTheFrameMedia()
    {
        Run run = Read(
            Pic(NvPicPr(nvPr: "<p:nvPr><a:videoFile r:link=\"rId2\"/></p:nvPr>")),
            configureNonVisual: nonVisual => nonVisual.MediaReader = (_, reader, _) =>
            {
                _ = reader.ReadOuterXml();
                return true;
            });

        Assert.AreEqual(PictureMediaKind.Video, run.Kept(0).Media);
        Assert.IsFalse(run.NonVisual.TryGetPreservation(run[0], out _), "The owner took the element, so nothing of it is kept.");
    }

    [TestMethod]
    public void MediaFrameFactory_IsAskedOnceForMediaAndItsFrameTakesThePlace()
    {
        var created = new List<PictureMediaKind>();
        PictureFrame? replacement = null;
        Run run = Read(
            Pic(NvPicPr(nvPr: "<p:nvPr><a:audioFile r:link=\"rId2\"/></p:nvPr>")) + Pic(NvPicPr("<p:cNvPr id=\"9\" name=\"plain\"/>")),
            configureReader: reader => reader.MediaFrameFactory = (_, _, staging, kind) =>
            {
                created.Add(kind);
                replacement = new PictureFrame { Fill = staging.Fill };
                return replacement;
            });

        CollectionAssert.AreEqual(new[] { PictureMediaKind.Audio }, created);
        Assert.AreSame(replacement, run[0]);
        Assert.AreEqual(PictureMediaKind.Audio, run.Kept(0).Media);
        Assert.AreEqual(PictureMediaKind.None, run.Kept(1).Media);
        Assert.AreEqual(run.ImageId, run.Frame(0).Image!.Value.Id);
    }

    [TestMethod]
    public void MediaFrameFactory_DecliningKeepsThePictureFrame()
    {
        Run run = Read(
            Pic(NvPicPr(nvPr: "<p:nvPr><a:videoFile r:link=\"rId2\"/></p:nvPr>")),
            configureReader: reader => reader.MediaFrameFactory = static (_, _, _, _) => null);

        Assert.AreEqual("Picture 3", run.Frame(0).Name);
        Assert.AreEqual(PictureMediaKind.Video, run.Kept(0).Media);
    }

    // ---- the frame extent until the model has a transform ----

    [TestMethod]
    public void RelativeScale_UsesTheExtentOfTheTransform()
    {
        Run run = Read(Pic(spPr: "<p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"3810000\" cy=\"1905000\"/></a:xfrm></p:spPr>"));

        // The natural size is 1,905,000 by 952,500 EMU, so the frame is twice as large on both axes.
        Assert.AreEqual(Emu(3_810_000, 1_905_000), run.Frame(0).FrameExtent);
        Assert.AreEqual(new ScaleFactors(new Ratio(200_000), new Ratio(200_000)), run.Frame(0).RelativeScale);
    }

    [TestMethod]
    public void RelativeScale_OfACroppedPicture_DividesByTheVisiblePart()
    {
        Run run = Read(Pic(
            fill: Fill("<a:blip r:embed=\"rId2\"/><a:srcRect l=\"25000\" r=\"25000\"/><a:stretch><a:fillRect/></a:stretch>"),
            spPr: "<p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"1905000\" cy=\"476250\"/></a:xfrm></p:spPr>"));

        // Horizontally 1,905,000 / (1,905,000 x 0.5) is 200 percent; vertically 476,250 / 952,500 is 50 percent.
        Assert.AreEqual(new ScaleFactors(new Ratio(200_000), new Ratio(50_000)), run.Frame(0).RelativeScale);
    }

    [TestMethod]
    public void SpPr_IsKeptVerbatimWhileNoReaderTakesIt()
    {
        string spPr = "<p:spPr><a:xfrm rot=\"5400000\"><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3810000\" cy=\"1905000\"/></a:xfrm><a:prstGeom prst=\"ellipse\"><a:avLst/></a:prstGeom></p:spPr>";
        Run run = Read(Pic(spPr: spPr));

        PreservedPayload kept = run.Frame(0).Preserved.Single(static payload => payload.LocalName == "spPr");
        Assert.AreEqual(PreservedKind.Element, kept.Kind);
        StringAssert.Contains(kept.Text!, "prst=\"ellipse\"");
        StringAssert.Contains(kept.Text!, "rot=\"5400000\"");
    }

    [TestMethod]
    public void SpPr_WithoutATransformOrWithAnInvalidOne_LeavesTheExtentUnknown()
    {
        Run run = Read(
            Pic(spPr: "<p:spPr><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr>")
            + Pic(NvPicPr("<p:cNvPr id=\"5\" name=\"b\"/>"), spPr: "<p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"-5\" cy=\"10\"/></a:xfrm></p:spPr>")
            + Pic(NvPicPr("<p:cNvPr id=\"6\" name=\"c\"/>"), spPr: "<p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"x\" cy=\"10\"/></a:xfrm></p:spPr>")
            + Pic(NvPicPr("<p:cNvPr id=\"7\" name=\"d\"/>"), spPr: "<p:spPr/>"));

        for (int i = 0; i < 4; i++)
        {
            Assert.IsNull(run.Frame(i).FrameExtent, "picture " + i);
            Assert.AreEqual(ScaleFactors.Identity, run.Frame(i).RelativeScale, "picture " + i);
        }
    }

    [TestMethod]
    public void SpPr_ATransformOfANestedElement_IsNotTheFrameTransform()
    {
        Run run = Read(Pic(spPr: "<p:spPr><a:custGeom><a:xfrm><a:ext cx=\"10\" cy=\"10\"/></a:xfrm></a:custGeom></p:spPr>"));

        Assert.IsNull(run.Frame(0).FrameExtent);
    }

    [TestMethod]
    public void Seams_ARegisteredSpPrReader_TakesTheElementInsteadOfTheFallback()
    {
        int calls = 0;
        Run run = Read(
            Pic(spPr: "<p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"3810000\" cy=\"1905000\"/></a:xfrm></p:spPr>"),
            seams => seams.RegisterChild(
                ShapeElementKind.Pic,
                "spPr",
                (services, reader, shape) =>
                {
                    calls++;
                    Assert.IsInstanceOfType<PictureFrame>(shape);
                    _ = reader.ReadOuterXml();
                    return true;
                }));

        Assert.AreEqual(1, calls);
        Assert.IsFalse(run.Frame(0).Preserved.Any(static payload => payload.LocalName == "spPr"));
        Assert.IsNull(run.Frame(0).FrameExtent);
    }

    [TestMethod]
    public void Seams_AReaderThatDeclinesSpPr_LeavesItToTheFallback()
    {
        Run run = Read(
            Pic(spPr: "<p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"3810000\" cy=\"1905000\"/></a:xfrm></p:spPr>"),
            seams => seams.RegisterChild(ShapeElementKind.Pic, "spPr", static (_, _, _) => false));

        Assert.AreEqual(1, run.Frame(0).Preserved.Count(static payload => payload.LocalName == "spPr"));
        Assert.AreEqual(Emu(3_810_000, 1_905_000), run.Frame(0).FrameExtent);
    }

    [TestMethod]
    public void Seams_AReaderOfStyle_IsCalledForTheStyleOfAPicture()
    {
        string? seen = null;
        Run run = Read(
            Pic(extra: "<p:style><a:lnRef idx=\"0\"/></p:style>"),
            seams => seams.RegisterChild(
                ShapeElementKind.Pic,
                "style",
                (_, reader, _) =>
                {
                    seen = reader.LocalName;
                    _ = reader.ReadOuterXml();
                    return true;
                }));

        Assert.AreEqual("style", seen);
        Assert.IsFalse(run.Frame(0).Preserved.Any(static payload => payload.LocalName == "style"));
    }

    [TestMethod]
    public void Style_WithoutAReader_IsKeptVerbatim()
    {
        Run run = Read(Pic(extra: "<p:style><a:lnRef idx=\"0\"/></p:style>"));

        Assert.AreEqual(1, run.Frame(0).Preserved.Count(static payload => payload.LocalName == "style"));
    }

    // ---- registration ----

    [TestMethod]
    public void Register_TwiceOnTheSameSeams_Throws()
    {
        var seams = new ShapeTreeSeams();
        var nonVisual = new NonVisualPropertiesReader();
        var host = new RelationshipBlipHost(new RelationshipCollection(PartName.Parse(SlidePart)), static _ => null);
        new PicReader(nonVisual, host).Register(seams);

        Assert.ThrowsExactly<InvalidOperationException>(() => new PicReader(nonVisual, host).Register(seams));
    }

    [TestMethod]
    public void Constructor_RejectsNull()
    {
        var host = new RelationshipBlipHost(new RelationshipCollection(PartName.Parse(SlidePart)), static _ => null);

        Assert.ThrowsExactly<ArgumentNullException>(() => new PicReader(null!, host));
        Assert.ThrowsExactly<ArgumentNullException>(() => new PicReader(new NonVisualPropertiesReader(), null!));
    }

    private static void AssertSequence(IEnumerable<string?> actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }
}
