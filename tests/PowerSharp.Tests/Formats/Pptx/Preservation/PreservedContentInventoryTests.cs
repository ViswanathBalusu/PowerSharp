// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;
using OpcTargetMode = PowerSharp.Testing.Builders.OpcTargetMode;

namespace PowerSharp.Tests.Formats.Pptx.Preservation;

/// <summary>
/// Tests of <c>Presentation.PreservedContent</c> (T21.03.08; spec 21 FR-PPTX-109, FR-PPTX-110): the payloads of the registered nodes and the preserved
/// parts, each with its owner ref, anchor, kind, name or URI, size and reason, including the Microsoft 365 constructs that have no model. The expected
/// sizes are the UTF-8 lengths of the literal texts and the lengths of the byte arrays written into the package; the names, part order and reasons are
/// worked out by hand from the relationships written in <see cref="Microsoft365Package"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-109")]
[Requirement("FR-PPTX-110")]
public sealed class PreservedContentInventoryTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string MsRel = "http://schemas.microsoft.com/office/";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string Am3d = "http://schemas.microsoft.com/office/drawing/2017/model3d";
    private const string Vendor = "urn:test:vendor";
    private const string Unknown = "urn:test:unknown";

    private const string Main = "/ppt/presentation.xml";
    private const string Slide1 = "/ppt/slides/slide1.xml";
    private const string TaskPanes = "/ppt/webextensions/taskpanes.xml";
    private const string WebExtension = "/ppt/webextensions/webextension1.xml";
    private const string RevisionInfo = "/ppt/revisionInfo.xml";
    private const string ChangesInfo = "/ppt/changesInfos/changesInfo1.xml";
    private const string Model = "/ppt/media/model1.glb";

    private static readonly PreservedReason[] s_expectedReasons =
    [
        PreservedReason.NoModel,
        PreservedReason.IgnorableNamespace,
        PreservedReason.NotUnderstoodNamespace,
        PreservedReason.NotUnderstoodNamespace,
        PreservedReason.NotUnderstoodNamespace,
        PreservedReason.ProcessContentWrapper,
        PreservedReason.AlternateContent,
        PreservedReason.NoModel,
    ];

    private static readonly string[] s_expectedOrder = ["p:b1", "p:b2", "p:a1"];

    private static readonly byte[] s_glb = [0x67, 0x6C, 0x54, 0x46, 2, 0, 0, 0, 12, 0, 0, 0];

    // ---- nodes ------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void APresentationThatPreservesNothing_HasTheEmptyInventory()
    {
        using var presentation = Presentation.Create();

        PreservedContentInventory inventory = presentation.PreservedContent;

        Assert.IsTrue(inventory.IsEmpty);
        Assert.IsEmpty(inventory.Items);
        Assert.IsEmpty(inventory.Parts);
        Assert.AreEqual(0L, inventory.TotalBytes);
        Assert.AreSame(PreservedContentInventory.Empty, inventory);
    }

    [TestMethod]
    public void ARegisteredNode_ListsItsPayloadsInOrderWithOwnerAnchorKindNameSizeAndReason()
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        string elementText = "<v:widget xmlns:v=\"" + Vendor + "\" id=\"7\"/>";
        var element = PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(2),
            Vendor,
            "widget",
            elementText,
            "v",
            mce: new PreservedMceContext(ignorable: ["v"]));
        var attribute = PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Attribute, PreservedAnchor.Attributes, null, "lang", "\u00E9");
        var extension = PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Extension,
            PreservedAnchor.ExtensionList,
            null,
            "ext",
            "<p:ext xmlns:p=\"" + P + "\" uri=\"{FF2B5EF4-FFF2-40B4-BE49-F238E27FC236}\"/>",
            "p",
            extensionUri: "{FF2B5EF4-FFF2-40B4-BE49-F238E27FC236}");
        slide.Preserved.Add(element);
        slide.Preserved.Add(attribute);
        slide.Preserved.Add(extension);
        presentation.RegisterPreservedHolder(slide);

        IReadOnlyList<PreservedItem> items = presentation.PreservedContent.Items;

        Assert.HasCount(3, items);
        AssertItem(items[0], slide, PreservedKind.Element, PreservedAnchor.BeforeChild(2), "v:widget", Vendor, Encoding.UTF8.GetByteCount(elementText), PreservedReason.IgnorableNamespace);
        AssertItem(items[1], slide, PreservedKind.Attribute, PreservedAnchor.Attributes, "lang", null, 2, PreservedReason.NoModel);
        AssertItem(items[2], slide, PreservedKind.Extension, PreservedAnchor.ExtensionList, "{FF2B5EF4-FFF2-40B4-BE49-F238E27FC236}", null, 122, PreservedReason.NoModel);
        Assert.AreSame(element, items[0].Payload);
        Assert.AreEqual(items[0].OwnerRef, ElementRef.Of(slide));
        Assert.AreEqual(items[0].OwnerRef, items[2].OwnerRef);
        Assert.AreEqual(Encoding.UTF8.GetByteCount(elementText) + 2 + 122L, presentation.PreservedContent.TotalBytes);
    }

    [TestMethod]
    public void TheReason_FollowsTheKindTheNamespaceAndTheIgnorableContext()
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        PreservedMceContext ignorable = new(ignorable: ["v"]);
        slide.Preserved.Add(Xml(PreservedKind.Element, "p", P, "unmapped", ignorable));
        slide.Preserved.Add(Xml(PreservedKind.Element, "v", Vendor, "ignored", ignorable));
        slide.Preserved.Add(Xml(PreservedKind.Element, "u", Unknown, "stranger", ignorable));
        slide.Preserved.Add(Xml(PreservedKind.Element, "u", Unknown, "alsoStranger", null));
        slide.Preserved.Add(Xml(PreservedKind.Attribute, "u", Unknown, "attr", null, PreservedAnchor.Attributes));
        slide.Preserved.Add(Xml(PreservedKind.ProcessContentWrapper, "mc", Mc, "ProcessContent", null));
        slide.Preserved.Add(PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.AlternateContent,
            PreservedAnchor.BeforeChild(0),
            Mc,
            "AlternateContent",
            "<mc:AlternateContent xmlns:mc=\"" + Mc + "\"/>",
            "mc",
            mce: new PreservedMceContext(selectedChoice: PreservedMceContext.FallbackChoice)));
        slide.Preserved.Add(PreservedPayload.CreateRecord(PreservedAnchor.PartLevel, "Unknown1234", [1, 2, 3]));
        presentation.RegisterPreservedHolder(slide);

        PreservedReason[] reasons = [.. presentation.PreservedContent.Items.Select(static i => i.Reason)];

        CollectionAssert.AreEqual(s_expectedReasons, reasons);
        PreservedItem record = presentation.PreservedContent.Items[^1];
        Assert.AreEqual(PreservedKind.Record, record.Kind);
        Assert.AreEqual(PreservedFormat.Ppt, record.Format);
        Assert.AreEqual("Unknown1234", record.Name);
        Assert.AreEqual(3L, record.Bytes);
    }

    [TestMethod]
    public void NodesInRegistrationOrder_ThenPayloadOrder_AndANodeRegisteredTwiceCountsOnce()
    {
        using var presentation = Presentation.Create();
        Slide first = AddSlide(presentation);
        Slide second = AddSlide(presentation);
        first.Preserved.Add(Xml(PreservedKind.Element, "p", P, "a1", null));
        second.Preserved.Add(Xml(PreservedKind.Element, "p", P, "b1", null));
        second.Preserved.Add(Xml(PreservedKind.Element, "p", P, "b2", null));
        presentation.RegisterPreservedHolder(second);
        presentation.RegisterPreservedHolder(first);
        presentation.RegisterPreservedHolder(second);

        string[] names = [.. presentation.PreservedContent.Items.Select(static i => i.Name)];

        CollectionAssert.AreEqual(s_expectedOrder, names);
    }

    [TestMethod]
    public void ARegisteredNodeThatWasRemovedOrBelongsToAnotherPresentation_IsLeftOut()
    {
        using var presentation = Presentation.Create();
        using var other = Presentation.Create();
        Slide kept = AddSlide(presentation);
        Slide removed = AddSlide(presentation);
        Slide foreign = AddSlide(other);
        foreach (Slide slide in new[] { kept, removed, foreign })
        {
            slide.Preserved.Add(Xml(PreservedKind.Element, "p", P, "x", null));
            presentation.RegisterPreservedHolder(slide);
        }

        Assert.IsTrue(presentation.Slides.DetachItem(removed));

        PreservedItem item = presentation.PreservedContent.Items.Single();
        Assert.AreSame(kept, item.Owner);
    }

    [TestMethod]
    public void ANodeWithoutARef_ListsItsPayloadsWithANullOwnerRef()
    {
        using var presentation = Presentation.Create();
        DocumentProperties properties = presentation.Properties;
        properties.Preserved.Add(Xml(PreservedKind.Element, "p", P, "x", null));
        presentation.RegisterPreservedHolder(properties);

        PreservedItem item = presentation.PreservedContent.Items.Single();

        Assert.AreSame(properties, item.Owner);
        Assert.IsNull(item.OwnerRef);
    }

    [TestMethod]
    public void TheInventory_IsASnapshot()
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        slide.Preserved.Add(Xml(PreservedKind.Element, "p", P, "x", null));
        presentation.RegisterPreservedHolder(slide);
        PreservedContentInventory before = presentation.PreservedContent;

        slide.Preserved.Add(Xml(PreservedKind.Element, "p", P, "y", null));

        Assert.HasCount(1, before.Items);
        Assert.HasCount(2, presentation.PreservedContent.Items);
        Assert.AreNotSame(before, presentation.PreservedContent);
    }

    [TestMethod]
    public void Describe_ListsTheNodesPayloadsWithoutRegistration_AndAllocatesNothingForAPlainNode()
    {
        using var presentation = Presentation.Create();
        Slide preserving = AddSlide(presentation);
        Slide plain = AddSlide(presentation);
        preserving.Preserved.Add(Xml(PreservedKind.Element, "p", P, "x", null));

        IReadOnlyList<PreservedItem> items = PreservedContentInventory.Describe(preserving);

        Assert.AreEqual("p:x", items.Single().Name);
        Assert.AreEqual(ElementRef.Of(preserving), items.Single().OwnerRef);
        Assert.IsEmpty(PreservedContentInventory.Describe(plain));
        Assert.IsFalse(plain.HasPreserved, "Describing a node does not allocate its preserved content.");
        Assert.IsEmpty(presentation.PreservedContent.Items, "A node that nobody registered is not listed by the presentation.");
        Assert.ThrowsExactly<ArgumentNullException>(() => PreservedContentInventory.Describe(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => presentation.RegisterPreservedHolder(null!));
    }

    [TestMethod]
    public void Microsoft365Constructs_OnANode_AreListedLikeAnyOtherPayload()
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        PreservedMceContext ignorable = new(ignorable: ["am3d"]);
        string model3D = "<am3d:model3d xmlns:am3d=\"" + Am3d + "\" r:embed=\"rId2\"/>";
        slide.Preserved.Add(PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.AlternateContent,
            PreservedAnchor.BeforeChild(1),
            Mc,
            "AlternateContent",
            "<mc:AlternateContent xmlns:mc=\"" + Mc + "\"><mc:Choice Requires=\"am3d\">" + model3D + "</mc:Choice><mc:Fallback/></mc:AlternateContent>",
            "mc",
            mce: new PreservedMceContext(selectedChoice: 0)));
        slide.Preserved.Add(Xml(PreservedKind.Element, "am3d", Am3d, "model3d", ignorable));
        presentation.RegisterPreservedHolder(slide);

        PreservedItem[] items = [.. presentation.PreservedContent.Items];

        Assert.HasCount(2, items);
        AssertItem(items[0], slide, PreservedKind.AlternateContent, PreservedAnchor.BeforeChild(1), "mc:AlternateContent", Mc, items[0].Payload.ByteSize, PreservedReason.AlternateContent);
        AssertItem(items[1], slide, PreservedKind.Element, PreservedAnchor.BeforeChild(0), "am3d:model3d", Am3d, items[1].Payload.ByteSize, PreservedReason.IgnorableNamespace);
    }

    // ---- parts ------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Microsoft365Parts_AreListedWithTheirNamesTypesRelationshipTypesSizesAndReasons()
    {
        OpcBuilder builder = Microsoft365Package();
        using var source = new MemoryStream(builder.Build());
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var package = OpcPackage.Open(source, PackageReadOptions.Default, scope);
        var graph = PartGraph.Build(package, scope);
        var copier = PreservedPartCopier.Collect(graph, PartDispatcher.DispatchAll(graph, scope), scope);
        using var presentation = Presentation.Create();
        presentation.SetPreservedParts(copier);

        PreservedContentInventory inventory = presentation.PreservedContent;

        // Graph order, breadth first: presentation, task panes (package relationships); slide 1, revision info, changes info (from the presentation);
        // the web extension (from the task panes); the 3D model (from the slide). The model owns the presentation and the slide.
        string[] names = [.. inventory.Parts.Select(static p => p.PartName)];
        CollectionAssert.AreEqual(new[] { TaskPanes, RevisionInfo, ChangesInfo, WebExtension, Model }, names);
        AssertPart(inventory.Parts[0], "application/vnd.ms-office.webextensiontaskpanes+xml", MsRel + "2011/relationships/webextensiontaskpanes", builder, PreservedReason.UnclaimedRelationship, null);
        AssertPart(inventory.Parts[1], "application/vnd.ms-powerpoint.revisioninfo+xml", MsRel + "2015/10/relationships/revisionInfo", builder, PreservedReason.UnclaimedRelationship, Main);
        AssertPart(inventory.Parts[2], "application/vnd.ms-powerpoint.changesinfo+xml", MsRel + "2016/11/relationships/changesInfo", builder, PreservedReason.UnclaimedRelationship, Main);
        AssertPart(inventory.Parts[3], "application/vnd.ms-office.webextension+xml", MsRel + "2011/relationships/webextension", builder, PreservedReason.ReachedFromPreservedPart, TaskPanes);
        AssertPart(inventory.Parts[4], "model/gltf.binary", MsRel + "2017/06/relationships/model3d", builder, PreservedReason.UnclaimedRelationship, Slide1);
        Assert.IsEmpty(inventory.Items);
        Assert.IsFalse(inventory.IsEmpty);
        long expectedBytes = builder.Parts.Where(p => names.Contains(p.PartName)).Sum(static p => (long)p.Data.Length);
        Assert.AreEqual(expectedBytes, inventory.TotalBytes);
    }

    [TestMethod]
    public void APackageWhereTheModelClaimsEverything_HasNoParts()
    {
        using var source = new MemoryStream(Microsoft365Package().Build());
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var package = OpcPackage.Open(source, PackageReadOptions.Default, scope);
        var graph = PartGraph.Build(package, scope);
        var copier = PreservedPartCopier.Collect(graph, PartDispatcher.DispatchAll(graph, scope), scope, static (_, _) => true);
        using var presentation = Presentation.Create();

        presentation.SetPreservedParts(copier);

        Assert.IsTrue(presentation.PreservedContent.IsEmpty);
        presentation.SetPreservedParts(null);
        Assert.IsTrue(presentation.PreservedContent.IsEmpty);
    }

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------------

    private static void AssertItem(PreservedItem item, ModelNode owner, PreservedKind kind, PreservedAnchor anchor, string name, string? namespaceUri, long bytes, PreservedReason reason)
    {
        Assert.AreSame(owner, item.Owner);
        Assert.AreEqual(kind, item.Kind);
        Assert.AreEqual(anchor, item.Anchor);
        Assert.AreEqual(name, item.Name);
        Assert.AreEqual(namespaceUri, item.NamespaceUri);
        Assert.AreEqual(bytes, item.Bytes);
        Assert.AreEqual(reason, item.Reason);
        Assert.AreEqual(PreservedFormat.Ooxml, item.Format);
    }

    private static void AssertPart(PreservedPartInfo part, string contentType, string relationshipType, OpcBuilder builder, PreservedReason reason, string? leadsFrom)
    {
        Assert.AreEqual(contentType, part.ContentType, part.PartName);
        Assert.AreEqual(relationshipType, part.RelationshipType, part.PartName);
        Assert.AreEqual(reason, part.Reason, part.PartName);
        Assert.AreEqual(leadsFrom, part.LeadsFrom, part.PartName);
        Assert.AreEqual((long?)builder.Parts.Single(p => p.PartName == part.PartName).Data.Length, part.Bytes, part.PartName);
    }

    private static PreservedPayload Xml(PreservedKind kind, string prefix, string namespaceUri, string localName, PreservedMceContext? mce, PreservedAnchor? anchor = null)
    {
        string text = kind == PreservedKind.Attribute
            ? "value"
            : "<" + prefix + ":" + localName + " xmlns:" + prefix + "=\"" + namespaceUri + "\"/>";
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            kind,
            anchor ?? PreservedAnchor.BeforeChild(0),
            namespaceUri,
            localName,
            text,
            prefix,
            mce: mce);
    }

    private static Slide AddSlide(Presentation presentation)
    {
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        return slide;
    }

    // A deck with the Microsoft 365 parts that the model does not map (package relationships in this order: presentation, task panes):
    //   package        officeDocument -> presentation; webextensiontaskpanes -> taskpanes
    //   presentation   slide -> slide1; revisionInfo -> revisionInfo.xml; changesInfo -> changesInfo1.xml
    //   taskpanes      webextension -> webextension1.xml
    //   slide1         model3d -> model1.glb
    private static OpcBuilder Microsoft365Package()
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        builder.AddPackageRelationship(MsRel + "2011/relationships/webextensiontaskpanes", "ppt/webextensions/taskpanes.xml");
        builder.AddPart(new BuilderPart(Main, Pml + "presentation.main+xml", "<p:presentation/>")
            .AddRelationship(Odr + "slide", "slides/slide1.xml", OpcTargetMode.Internal, "rId1")
            .AddRelationship(MsRel + "2015/10/relationships/revisionInfo", "revisionInfo.xml", OpcTargetMode.Internal, "rId2")
            .AddRelationship(MsRel + "2016/11/relationships/changesInfo", "changesInfos/changesInfo1.xml", OpcTargetMode.Internal, "rId3"));
        builder.AddPart(new BuilderPart(Slide1, Pml + "slide+xml", "<p:sld/>")
            .AddRelationship(MsRel + "2017/06/relationships/model3d", "../media/model1.glb", OpcTargetMode.Internal, "rId1"));
        builder.AddPart(new BuilderPart(RevisionInfo, "application/vnd.ms-powerpoint.revisioninfo+xml", "<p1510:revInfo xmlns:p1510=\"urn:test:rev\"/>"));
        builder.AddPart(new BuilderPart(ChangesInfo, "application/vnd.ms-powerpoint.changesinfo+xml", "<pc:chgInfo xmlns:pc=\"urn:test:chg\"><pc:a/></pc:chgInfo>"));
        builder.AddPart(new BuilderPart(TaskPanes, "application/vnd.ms-office.webextensiontaskpanes+xml", "<wetp:taskpanes xmlns:wetp=\"urn:test:tp\"/>")
            .AddRelationship(MsRel + "2011/relationships/webextension", "webextension1.xml", OpcTargetMode.Internal, "rId1"));
        builder.AddPart(new BuilderPart(WebExtension, "application/vnd.ms-office.webextension+xml", "<we:webextension xmlns:we=\"urn:test:we\" id=\"{1}\"/>"));
        builder.AddPart(new BuilderPart(Model, "model/gltf.binary", s_glb));
        return builder;
    }
}
