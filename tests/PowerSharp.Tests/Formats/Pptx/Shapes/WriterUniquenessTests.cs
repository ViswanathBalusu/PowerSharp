// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Shapes;

/// <summary>
/// Tests of the uniqueness guard of the shape-tree writer (T09.07.04, FR-SHP-273): a tree whose model invariant was broken is not written, and the exception names the part and
/// the ID. The invariant is broken through the internal setter of <see cref="Shape.Id"/>, which no public API reaches; the expected texts are written out here.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-273")]
[Requirement("SR-SHP-081")]
public sealed class WriterUniquenessTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";

    private static readonly string[] s_expectedIds = ["1", "2", "3", "4"];

    private static string Write(ShapeTree tree)
    {
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var shapeTreeWriter = new ShapeTreeWriter();
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart))
        {
            PagePartLayout layout = PagePartLayout.Empty;
            var emitter = new PreservedXmlEmitter(scope, layout.MceContext, SlidePart);
            AlternateContentSave save = layout.AlternateContent.PrepareSave(CommonSlideDataMapper.DefaultCanonical, scope, SlidePart);
            var session = new PageWriteSession(writer, emitter, save, ExtensionListHandler.Default, layout, shapeTreeWriter);
            shapeTreeWriter.Plan(session, tree);
            var namespaces = new NamespaceOrder("p", P);
            _ = namespaces.UseKnown("a");
            _ = namespaces.UseKnown("r");
            shapeTreeWriter.RegisterNamespaces(namespaces, tree);
            emitter.StartRoot(writer, "sld", namespaces);
            writer.StartElement("p", "cSld");
            session.WriteShapeTree(tree);
            writer.EndElement();
            writer.EndElement();
            writer.Complete();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static ShapeTree TreeOf(int count)
    {
        var tree = new ShapeTree();
        for (int index = 0; index < count; index++)
        {
            tree.Shapes.Add(new AutoShape { Name = "S" + (index + 1) });
        }

        return tree;
    }

    [TestMethod]
    public void Write_ATreeWithUniqueIds_IsWritten()
    {
        // The IDs come from the allocator: the root has 1, the shapes 2 to 4.
        string text = Write(TreeOf(3));

        string[] ids = [.. XElement.Parse(text).Descendants(XName.Get("cNvPr", P)).Select(static element => (string)element.Attribute("id")!)];
        CollectionAssert.AreEqual(s_expectedIds, ids);
    }

    [TestMethod]
    public void Write_TwoShapesWithOneId_ThrowsAndNamesThePartAndTheId()
    {
        ShapeTree tree = TreeOf(3);
        tree.Shapes[2].Id = tree.Shapes[0].Id;

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => Write(tree));

        StringAssert.Contains(exception.Message, SlidePart);
        StringAssert.Contains(exception.Message, "shape ID 2 ");
        StringAssert.Contains(exception.Message, "S3", "The message names the second shape.");
    }

    [TestMethod]
    public void Write_ADuplicateInsideANestedGroup_Throws()
    {
        var tree = new ShapeTree();
        var outer = new GroupShape { Name = "Outer" };
        var inner = new GroupShape { Name = "Inner" };
        var leaf = new AutoShape { Name = "Leaf" };
        inner.Shapes.Add(leaf);
        outer.Shapes.Add(inner);
        tree.Shapes.Add(outer);
        var top = new AutoShape { Name = "Top" };
        tree.Shapes.Add(top);
        Assert.AreEqual(2u, outer.Id, "Precondition: the allocator numbers the shapes in document order, the root being 1.");
        leaf.Id = top.Id;

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => Write(tree));

        StringAssert.Contains(exception.Message, "shape ID " + top.Id + " ");
    }

    [TestMethod]
    public void Write_AShapeWithTheIdOfTheRoot_Throws()
    {
        ShapeTree tree = TreeOf(1);
        tree.Shapes[0].Id = tree.RootId;

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => Write(tree));

        StringAssert.Contains(exception.Message, "shape ID 1 ");
        StringAssert.Contains(exception.Message, SlidePart);
    }

    [TestMethod]
    public void Write_TheGuardRunsBeforeAnythingOfTheTreeIsWritten()
    {
        ShapeTree tree = TreeOf(2);
        tree.Shapes[1].Id = tree.Shapes[0].Id;
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var shapeTreeWriter = new ShapeTreeWriter();
        using var stream = new MemoryStream();
        using var writer = new PptxXmlWriter(stream, scope, SlidePart);
        PagePartLayout layout = PagePartLayout.Empty;
        var emitter = new PreservedXmlEmitter(scope, layout.MceContext, SlidePart);
        AlternateContentSave save = layout.AlternateContent.PrepareSave(CommonSlideDataMapper.DefaultCanonical, scope, SlidePart);
        var session = new PageWriteSession(writer, emitter, save, ExtensionListHandler.Default, layout, shapeTreeWriter);
        shapeTreeWriter.Plan(session, tree);
        var namespaces = new NamespaceOrder("p", P);
        emitter.StartRoot(writer, "sld", namespaces);
        writer.StartElement("p", "cSld");

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => session.WriteShapeTree(tree));

        writer.Writer.Flush();
        Assert.DoesNotContain("spTree", Encoding.UTF8.GetString(stream.ToArray()), "No p:spTree was started.");
    }

    [TestMethod]
    public void Write_AShapeThatWasMovedWithinTheTree_KeepsItsIdAndIsWritten()
    {
        ShapeTree tree = TreeOf(2);
        var group = new GroupShape { Name = "G" };
        tree.Shapes.Add(group);
        Shape moved = tree.Shapes[0];
        uint id = moved.Id;
        _ = tree.Shapes.Remove(moved);
        group.Shapes.Add(moved);

        string text = Write(tree);

        Assert.IsGreaterThan(0, text.Length);
        Assert.AreEqual(id, moved.Id, "A shape that moves inside its tree keeps its ID (FR-SHP-012).");
    }
}
