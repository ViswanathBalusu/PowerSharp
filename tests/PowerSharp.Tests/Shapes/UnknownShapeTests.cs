// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Model;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests of graphic frames, content parts, unknown shape-tree elements and the alternate-content information of a shape
/// (T09.01.08, FR-SHP-005, FR-SHP-006, FR-SHP-007, FR-SHP-009, IR-SHP-001).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-005")]
[Requirement("FR-SHP-006")]
[Requirement("FR-SHP-007")]
[Requirement("FR-SHP-009")]
[Requirement("IR-SHP-001")]
public sealed class UnknownShapeTests
{
    private const string UnknownUri = "http://example.com/2026/unknown-graphic";
    private const string McNamespace = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string P14Namespace = "http://schemas.microsoft.com/office/powerpoint/2010/main";

    // ---- Fixtures ----

    private static PreservedPayload NewGraphicData()
    {
        string text = "<a:graphicData uri=\"" + UnknownUri + "\"><x:thing xmlns:x=\"urn:x\" r:id=\"rId4\"/></a:graphicData>";
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(0),
            "http://schemas.openxmlformats.org/drawingml/2006/main",
            "graphicData",
            text,
            prefix: "a",
            namespaces:
            [
                new PreservedNamespace("a", "http://schemas.openxmlformats.org/drawingml/2006/main"),
                new PreservedNamespace("r", "http://schemas.openxmlformats.org/officeDocument/2006/relationships"),
            ],
            relationshipReferences: [new PreservedRelationshipReference("r:id", text.IndexOf("rId4", StringComparison.Ordinal), 4)]);
    }

    private static PreservedPayload NewContentPartElement()
    {
        const string Text = "<p14:contentPart r:id=\"rId7\" bwMode=\"auto\"><p14:nvContentPartPr/></p14:contentPart>";
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(0),
            P14Namespace,
            "contentPart",
            Text,
            prefix: "p14",
            relationshipReferences: [new PreservedRelationshipReference("r:id", Text.IndexOf("rId7", StringComparison.Ordinal), 4)]);
    }

    internal static PreservedPayload NewUnknownElement()
    {
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(0),
            "urn:future",
            "hologram",
            "<f:hologram xmlns:f=\"urn:future\" depth=\"3\"/>",
            prefix: "f");
    }

    internal static PartReference NewTarget()
    {
        return new PartReference(
            "rId7",
            "http://schemas.openxmlformats.org/officeDocument/2006/relationships/customXml",
            "/ppt/custom/item1.xml",
            "application/xml");
    }

    private static PreservedPayload NewAlternateContent(int selectedChoice)
    {
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.AlternateContent,
            PreservedAnchor.BeforeChild(0),
            McNamespace,
            "AlternateContent",
            "<mc:AlternateContent xmlns:mc=\"" + McNamespace + "\"><mc:Choice Requires=\"p14\"/><mc:Fallback/></mc:AlternateContent>",
            prefix: "mc",
            mce: new PreservedMceContext(selectedChoice: selectedChoice));
    }

    internal static Shape[] NewUnknownKinds()
    {
        return
        [
            new UnknownGraphicFrame(UnknownUri, NewGraphicData()),
            new UnknownContentPart(NewTarget(), NewContentPartElement()),
            new UnknownShape(NewUnknownElement()),
        ];
    }

    // ---- Type shape (IR-SHP-001) ----

    [TestMethod]
    public void GraphicFrameAndContentPart_AreAbstractModelHierarchies_WhoseUnknownKindsAreSealed()
    {
        foreach (Type type in new[] { typeof(GraphicFrame), typeof(ContentPart) })
        {
            Assert.IsTrue(type.IsAbstract, type.Name);
            Assert.AreEqual(typeof(Shape), type.BaseType, type.Name);
            Assert.IsTrue(type.GetCustomAttributes(inherit: false).Any(static a => a.GetType().Name == "ModelHierarchyAttribute"), type.Name);
            Assert.IsFalse(
                type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Any(static c => c.IsPublic || c.IsFamily || c.IsFamilyOrAssembly),
                type.Name + " must not be derivable outside the document model.");
        }

        Assert.AreEqual(typeof(GraphicFrame), typeof(UnknownGraphicFrame).BaseType);
        Assert.AreEqual(typeof(ContentPart), typeof(UnknownContentPart).BaseType);
        Assert.AreEqual(typeof(Shape), typeof(UnknownShape).BaseType);
        foreach (Type type in new[] { typeof(UnknownGraphicFrame), typeof(UnknownContentPart), typeof(UnknownShape), typeof(PartReference), typeof(AlternateContentInfo) })
        {
            Assert.IsTrue(type.IsSealed, type.Name);
            Assert.IsEmpty(type.GetConstructors(BindingFlags.Public | BindingFlags.Instance), type.Name);
        }
    }

    [TestMethod]
    public void UnknownKinds_ReportTheirKinds()
    {
        Shape[] shapes = NewUnknownKinds();

        Assert.AreEqual(ShapeKind.UnknownGraphicFrame, shapes[0].Kind);
        Assert.AreEqual(ShapeKind.UnknownContentPart, shapes[1].Kind);
        Assert.AreEqual(ShapeKind.UnknownShape, shapes[2].Kind);
    }

    // ---- Payloads (FR-SHP-005, FR-SHP-006, FR-SHP-007) ----

    [TestMethod]
    public void UnknownGraphicFrame_ExposesItsUriAndGraphicDataVerbatim()
    {
        PreservedPayload graphicData = NewGraphicData();

        var frame = new UnknownGraphicFrame(UnknownUri, graphicData);

        Assert.AreEqual(UnknownUri, frame.GraphicDataUri);
        Assert.AreSame(graphicData, frame.GraphicData);
        Assert.AreEqual("rId4", frame.GraphicData.GetRelationshipId(frame.GraphicData.RelationshipReferences[0]));
    }

    [TestMethod]
    public void UnknownContentPart_ExposesItsTargetAndElementVerbatim()
    {
        PartReference target = NewTarget();
        PreservedPayload element = NewContentPartElement();

        var part = new UnknownContentPart(target, element);

        Assert.AreSame(target, part.Target);
        Assert.AreSame(element, part.Element);
        Assert.AreEqual("rId7", part.Target.RelationshipId);
        Assert.AreEqual("http://schemas.openxmlformats.org/officeDocument/2006/relationships/customXml", part.Target.RelationshipType);
        Assert.AreEqual("/ppt/custom/item1.xml", part.Target.PartName);
        Assert.AreEqual("application/xml", part.Target.ContentType);
        Assert.AreEqual("rId7 -> /ppt/custom/item1.xml (application/xml)", part.Target.ToString());
        Assert.AreEqual(part.Target.RelationshipId, element.GetRelationshipId(element.RelationshipReferences[0]));
    }

    [TestMethod]
    public void UnknownShape_ExposesItsElementVerbatim_AndSupportsNoLocks()
    {
        PreservedPayload element = NewUnknownElement();

        var shape = new UnknownShape(element);

        Assert.AreSame(element, shape.Element);
        Assert.AreEqual("<f:hologram xmlns:f=\"urn:future\" depth=\"3\"/>", shape.Element.Text);
        Assert.AreEqual(ShapeLockFlags.None, shape.SupportedLocks);
    }

    [TestMethod]
    public void Constructors_RejectMissingArguments()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new UnknownGraphicFrame(null!, NewGraphicData()));
        Assert.ThrowsExactly<ArgumentException>(() => new UnknownGraphicFrame(string.Empty, NewGraphicData()));
        Assert.ThrowsExactly<ArgumentNullException>(() => new UnknownGraphicFrame(UnknownUri, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new UnknownContentPart(null!, NewContentPartElement()));
        Assert.ThrowsExactly<ArgumentNullException>(() => new UnknownContentPart(NewTarget(), null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new UnknownShape(null!));
    }

    [TestMethod]
    public void PartReference_RejectsEmptyValuesAndRelativePartNames()
    {
        const string RelationshipType = "urn:type";

        Assert.ThrowsExactly<ArgumentNullException>(() => new PartReference(null!, RelationshipType, "/a.xml", "text/xml"));
        Assert.ThrowsExactly<ArgumentException>(() => new PartReference(string.Empty, RelationshipType, "/a.xml", "text/xml"));
        Assert.ThrowsExactly<ArgumentException>(() => new PartReference("rId1", string.Empty, "/a.xml", "text/xml"));
        Assert.ThrowsExactly<ArgumentException>(() => new PartReference("rId1", RelationshipType, string.Empty, "text/xml"));
        Assert.ThrowsExactly<ArgumentException>(() => new PartReference("rId1", RelationshipType, "/a.xml", string.Empty));
        Assert.AreEqual("partName", Assert.ThrowsExactly<ArgumentException>(() => new PartReference("rId1", RelationshipType, "a.xml", "text/xml")).ParamName);
    }

    // ---- Editable frames and names ----

    [TestMethod]
    public void UnknownKinds_KeepEditableNamesAndNonVisualProperties()
    {
        foreach (Shape shape in NewUnknownKinds())
        {
            shape.Name = "Mystery 4";
            shape.AltText = "Something new";
            shape.IsHidden = true;

            Assert.AreEqual("Mystery 4", shape.Name, shape.Kind.ToString());
            Assert.AreEqual("Something new", shape.AltText, shape.Kind.ToString());
            Assert.IsTrue(shape.IsHidden, shape.Kind.ToString());
        }
    }

    [TestMethod]
    public void UnknownFrameAndContentPart_KeepEditableLocks()
    {
        Shape[] shapes = NewUnknownKinds();

        shapes[0].Locks = ShapeLockFlags.Move | ShapeLockFlags.Drilldown;
        shapes[1].Locks = ShapeLockFlags.Move | ShapeLockFlags.Rotate;

        Assert.AreEqual(ShapeLockFlags.Move | ShapeLockFlags.Drilldown, shapes[0].Locks);
        Assert.AreEqual(ShapeLockFlags.Move | ShapeLockFlags.Rotate, shapes[1].Locks);
        Assert.ThrowsExactly<ArgumentException>(() => shapes[2].Locks = ShapeLockFlags.Move);
    }

    [TestMethod]
    public void UnknownKinds_LiveInTheTreeLikeOtherShapes_AndKeepTheirPayloads()
    {
        var presentation = new Presentation();
        var pages = new TestPageCollection<SlideBase>(presentation);
        var slide = new Slide(presentation);
        pages.Add(slide);
        Shape[] shapes = NewUnknownKinds();
        PreservedPayload graphicData = ((UnknownGraphicFrame)shapes[0]).GraphicData;

        foreach (Shape shape in shapes)
        {
            slide.Shapes.Shapes.Add(shape);
        }

        uint[] ids = [2, 3, 4];
        int[] positions = [0, 1, 2];
        CollectionAssert.AreEqual(ids, shapes.Select(static s => s.Id).ToArray());
        CollectionAssert.AreEqual(positions, shapes.Select(static s => s.ZIndex).ToArray());
        Assert.AreSame(shapes[2], slide.Shapes.FindById(4));

        long version = presentation.Version;
        shapes[0].Name = "Renamed";
        Assert.AreEqual(version + 1, presentation.Version, "An edit of an unknown kind records one change.");

        slide.Shapes.Shapes.Move(2, 0);
        Assert.AreEqual(0, shapes[2].ZIndex, "An unknown element keeps its own z position.");
        Assert.IsTrue(slide.Shapes.Shapes.Remove(shapes[0]));
        Assert.AreSame(graphicData, ((UnknownGraphicFrame)shapes[0]).GraphicData);
        Assert.AreEqual(2u, shapes[0].Id);
    }

    // ---- Alternate content (FR-SHP-009) ----

    [TestMethod]
    public void AlternateContent_IsNullForAPlainShape()
    {
        foreach (Shape shape in NewUnknownKinds())
        {
            Assert.IsNull(shape.AlternateContent, shape.Kind.ToString());
        }

        Assert.IsFalse(typeof(Shape).GetProperty(nameof(Shape.AlternateContent))!.SetMethod!.IsPublic, "Only readers set it.");
    }

    [TestMethod]
    public void AlternateContentInfo_OfASelectedChoice_ExposesItsRequiredNamespacesAndTheFallbackKind()
    {
        PreservedPayload block = NewAlternateContent(selectedChoice: 0);
        var p14 = new PreservedNamespace("p14", P14Namespace);

        var info = new AlternateContentInfo(block, [p14], ShapeKind.Picture);

        Assert.AreSame(block, info.Block);
        Assert.IsFalse(info.IsFallbackSelected);
        CollectionAssert.AreEqual(new[] { p14 }, info.RequiredNamespaces.ToArray());
        Assert.AreEqual(ShapeKind.Picture, info.FallbackKind);
        Assert.AreEqual(0, info.Block.Mce!.SelectedChoice);
    }

    [TestMethod]
    public void AlternateContentInfo_WithoutAFallback_HasNoFallbackKind()
    {
        var info = new AlternateContentInfo(NewAlternateContent(selectedChoice: 1), [new PreservedNamespace("p14", P14Namespace)], null);

        Assert.IsNull(info.FallbackKind);
        Assert.IsFalse(info.IsFallbackSelected);
    }

    [TestMethod]
    public void AlternateContentInfo_OfTheSelectedFallback_RequiresNoNamespaces()
    {
        var info = new AlternateContentInfo(NewAlternateContent(PreservedMceContext.FallbackChoice), [], ShapeKind.UnknownGraphicFrame);

        Assert.IsTrue(info.IsFallbackSelected);
        Assert.IsEmpty(info.RequiredNamespaces);
        Assert.AreEqual(ShapeKind.UnknownGraphicFrame, info.FallbackKind);
    }

    [TestMethod]
    public void AlternateContentInfo_RejectsInconsistentArguments()
    {
        var p14 = new PreservedNamespace("p14", P14Namespace);
        PreservedPayload fallback = NewAlternateContent(PreservedMceContext.FallbackChoice);

        Assert.ThrowsExactly<ArgumentNullException>(() => new AlternateContentInfo(null!, [], null));
        Assert.ThrowsExactly<ArgumentNullException>(() => new AlternateContentInfo(NewAlternateContent(0), null!, null));
        Assert.AreEqual("block", Assert.ThrowsExactly<ArgumentException>(() => new AlternateContentInfo(NewUnknownElement(), [], null)).ParamName);
        Assert.AreEqual("block", Assert.ThrowsExactly<ArgumentException>(() => new AlternateContentInfo(NewAlternateContent(PreservedMceContext.NoChoice), [], null)).ParamName);
        Assert.ThrowsExactly<ArgumentException>(() => new AlternateContentInfo(fallback, [p14], ShapeKind.Picture));
        Assert.ThrowsExactly<ArgumentException>(() => new AlternateContentInfo(fallback, [], null));
        Assert.ThrowsExactly<ArgumentException>(() => new AlternateContentInfo(NewAlternateContent(0), [new PreservedNamespace(string.Empty, P14Namespace)], null));
        Assert.ThrowsExactly<ArgumentException>(() => new AlternateContentInfo(NewAlternateContent(0), [new PreservedNamespace("p14", string.Empty)], null));
        Assert.AreEqual("fallbackKind", Assert.ThrowsExactly<ArgumentException>(() => new AlternateContentInfo(NewAlternateContent(0), [p14], (ShapeKind)99)).ParamName);
    }

    [TestMethod]
    public void AlternateContent_SetOnAnAttachedShape_RecordsOneChange()
    {
        var presentation = new Presentation();
        var pages = new TestPageCollection<SlideBase>(presentation);
        var slide = new Slide(presentation);
        pages.Add(slide);
        var frame = new UnknownGraphicFrame(UnknownUri, NewGraphicData());
        slide.Shapes.Shapes.Add(frame);
        var info = new AlternateContentInfo(NewAlternateContent(0), [new PreservedNamespace("p14", P14Namespace)], ShapeKind.Picture);

        long version = presentation.Version;
        frame.AlternateContent = info;
        frame.AlternateContent = info;

        Assert.AreSame(info, frame.AlternateContent);
        Assert.AreEqual(version + 1, presentation.Version);
    }
}
