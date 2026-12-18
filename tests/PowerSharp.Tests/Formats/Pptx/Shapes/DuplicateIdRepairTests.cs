// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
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
/// Tests of the repair of duplicate shape IDs on read (T09.07.02, spec 09 section 6.14): duplicates at the root, inside nested groups and across
/// <c>mc:AlternateContent</c> branches (TR-SHP-007), the ID 0 of a file, the aliases of a block, the diagnostic PS0902 and the model afterwards. Every expected ID is worked out
/// here by hand from the algorithm of the section (first occurrence in document order keeps its ID; later ones take the maximum plus one, in document order), not taken from the code.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-270")]
[Requirement("FR-SHP-271")]
[Requirement("FR-SHP-274")]
[Requirement("FR-SHP-275")]
[Requirement("TR-SHP-007")]
public sealed class DuplicateIdRepairTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string A16 = "http://schemas.microsoft.com/office/drawing/2014/main";
    private const string Ps0902 = "PS0902";

    private const string Namespaces = " xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:mc=\"" + Mc + "\" xmlns:a16=\"" + A16 + "\"";

    private const string Header =
        "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
        + "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>";

    private const string Hologram = "<f:hologram xmlns:f=\"urn:future\" depth=\"3\"/>";

    // ---- harness ----

    private sealed class Reading
    {
        public required ShapeTree Tree { get; init; }

        public required CollectingDiagnosticsSink Sink { get; init; }

        public required PagePartLayout Layout { get; init; }

        public required ShapeReadState State { get; init; }

        public uint[] Ids => [.. Tree.Descendants().Select(static shape => shape.Id)];

        public string[] Names => [.. Tree.Descendants().Select(static shape => shape.Name)];

        public Diagnostic[] Repairs => [.. Sink.Diagnostics.Where(static diagnostic => diagnostic.Code.Value == Ps0902)];
    }

    private static string Sp(uint id, string name)
    {
        return "<p:sp><p:nvSpPr><p:cNvPr id=\"" + id.ToString(CultureInfo.InvariantCulture) + "\" name=\"" + name + "\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>";
    }

    private static string Group(uint id, string name, string children)
    {
        return "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"" + id.ToString(CultureInfo.InvariantCulture) + "\" name=\"" + name + "\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
            + children + "</p:grpSp>";
    }

    private static Reading Read(string treeContent, ResourceLimits? limits = null)
    {
        string xml = "<p:sld" + Namespaces + "><p:cSld><p:spTree>" + treeContent + "</p:spTree></p:cSld></p:sld>";
        var sink = new CollectingDiagnosticsSink();
        var scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope);
        var tree = new ShapeTree();
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, tree, scope);
        var preserver = new AlternateContentPreserver(recorder, reader);
        while (reader.Read() && !(reader.NodeType == XmlNodeType.Element && reader.LocalName == "spTree"))
        {
        }

        var seams = new ShapeTreeSeams();
        var nonVisual = new NonVisualPropertiesReader();
        nonVisual.Register(seams);
        ShapeTreeReadResult result = new ShapeTreeReader(context, reader, recorder, preserver, seams).Read(tree);
        while (reader.Read())
        {
        }

        AlternateContentLayout blocks = preserver.Complete(CommonSlideDataMapper.DefaultCanonical);
        _ = AlternateContentShapeReader.Apply(blocks, scope, SlidePart);
        return new Reading
        {
            Tree = tree,
            Sink = sink,
            Layout = new PagePartLayout(reader.Mce.PartContext, blocks, [], null, null, result.ExtensionLists, result.DeclaredBackgroundFill),
            State = new ShapeReadState { NonVisual = nonVisual },
        };
    }

    private static XElement Write(Reading reading)
    {
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        var shapeTreeWriter = new ShapeTreeWriter(null, reading.State);
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart))
        {
            var emitter = new PreservedXmlEmitter(scope, reading.Layout.MceContext, SlidePart);
            AlternateContentSave save = reading.Layout.AlternateContent.PrepareSave(CommonSlideDataMapper.DefaultCanonical, scope, SlidePart);
            var session = new PageWriteSession(writer, emitter, save, ExtensionListHandler.Default, reading.Layout, shapeTreeWriter);
            shapeTreeWriter.Plan(session, reading.Tree);
            var namespaces = new NamespaceOrder("p", P);
            _ = namespaces.UseKnown("a");
            _ = namespaces.UseKnown("r");
            shapeTreeWriter.RegisterNamespaces(namespaces, reading.Tree);
            emitter.StartRoot(writer, "sld", namespaces);
            writer.StartElement("p", "cSld");
            session.WriteShapeTree(reading.Tree);
            writer.EndElement();
            writer.EndElement();
            writer.Complete();
        }

        return XElement.Parse(Encoding.UTF8.GetString(stream.ToArray())).Descendants(XName.Get("spTree", P)).Single();
    }

    private static string Argument(Diagnostic diagnostic, string name)
    {
        return diagnostic.Arguments.Single(argument => argument.Key == name).Value;
    }

    private static void AssertSequence(IEnumerable<string> actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    private static string[] WrittenIds(XElement tree)
    {
        return [.. tree.Descendants(XName.Get("cNvPr", P)).Select(static element => (string)element.Attribute("id")!)];
    }

    // ---- duplicates ----

    [TestMethod]
    public void Read_DuplicatesAtTheRoot_KeepTheFirstOccurrenceAndRenumberTheLaterOnesAboveTheMaximum()
    {
        // Document order: A 2, B 3, C 2 (a duplicate of A), D 3 (a duplicate of B), E 7. The maximum is 7, so C becomes 8 and D 9.
        Reading reading = Read(Header + Sp(2, "A") + Sp(3, "B") + Sp(2, "C") + Sp(3, "D") + Sp(7, "E"));

        CollectionAssert.AreEqual(new uint[] { 2, 3, 8, 9, 7 }, reading.Ids);
        Assert.AreEqual("A", reading.Tree.FindById(2)!.Name, "FR-SHP-272: a lookup of the old ID finds the first occurrence.");
        Assert.AreEqual("B", reading.Tree.FindById(3)!.Name);
        Assert.AreEqual("C", reading.Tree.FindById(8)!.Name);
        Assert.AreEqual("D", reading.Tree.FindById(9)!.Name);
    }

    [TestMethod]
    public void Read_ADuplicateNeverTakesAnIdThatALaterShapeDeclares()
    {
        // The case of T38.01.06: B repeats 5 and the next shape declares 6. Taking the highest ID seen so far, 5, plus one would give B the 6 of C.
        Reading reading = Read(Header + Sp(5, "A") + Sp(5, "B") + Sp(6, "C"));

        CollectionAssert.AreEqual(new uint[] { 5, 7, 6 }, reading.Ids);
        Assert.AreEqual("C", reading.Tree.FindById(6)!.Name, "C keeps the ID that its file declares.");
    }

    [TestMethod]
    public void Read_DuplicatesInNestedGroups_AreFoundInDocumentOrderAtAnyDepth()
    {
        // Document order: G 2, c 3, H 4, d 2, e 3, f 2. The maximum is 4; d, e and f are duplicates and become 5, 6 and 7 in that order.
        string content = Header
            + Group(2, "G", Sp(3, "c") + Group(4, "H", Sp(2, "d") + Sp(3, "e")))
            + Sp(2, "f");

        Reading reading = Read(content);

        AssertSequence(reading.Names, "G", "c", "H", "d", "e", "f");
        CollectionAssert.AreEqual(new uint[] { 2, 3, 4, 5, 6, 7 }, reading.Ids);
        Assert.AreEqual(3, reading.Repairs.Length);
    }

    [TestMethod]
    public void Read_AShapeWithTheIdOfTheRoot_IsRenumbered()
    {
        // The root is the first node in document order and keeps its ID 1; the shape that repeats it becomes the maximum plus one.
        Reading reading = Read(Header + Sp(1, "A") + Sp(4, "B"));

        CollectionAssert.AreEqual(new uint[] { 5, 4 }, reading.Ids);
        Assert.AreEqual(1u, reading.Tree.RootId);
    }

    [TestMethod]
    public void Read_NoDuplicates_ChangesNothingAndReportsNothing()
    {
        Reading reading = Read(Header + Sp(2, "A") + Group(3, "G", Sp(9, "c")) + Sp(5, "B"));

        CollectionAssert.AreEqual(new uint[] { 2, 3, 9, 5 }, reading.Ids);
        Assert.AreEqual(0, reading.Repairs.Length);
    }

    [TestMethod]
    public void Read_IdsAboveTheLargestAllocatedValue_ArePreservedAndOnlyTheDuplicateIsRenumbered()
    {
        // 3,000,000,000 is a valid ST_DrawingElementId: the first keeps it, the second becomes the largest ID of the allocated range plus one (5 + 1), never a value above 2,147,483,647.
        Reading reading = Read(Header + Sp(3_000_000_000, "A") + Sp(5, "B") + Sp(3_000_000_000, "C"));

        CollectionAssert.AreEqual(new uint[] { 3_000_000_000, 5, 6 }, reading.Ids);
        Diagnostic repair = reading.Repairs.Single();
        Assert.AreEqual("3000000000", Argument(repair, "oldId"));
        Assert.AreEqual("6", Argument(repair, "newId"));
    }

    // ---- ID 0 ----

    [TestMethod]
    public void Read_TheIdZeroOfAFile_IsPreservedUnlessItIsDuplicated()
    {
        // FR-SHP-275: A keeps the ID 0 and has an ID. The maximum is 4 (B). The unknown element has no ID and is not a duplicate; it is first in document order among the shapes that
        // need an ID and takes 5. The second 0 (C) is a duplicate and takes 6.
        Reading reading = Read(Header + Sp(0, "A") + Sp(4, "B") + Hologram + Sp(0, "C"));

        Shape[] shapes = [.. reading.Tree.Descendants()];
        Assert.IsInstanceOfType<UnknownShape>(shapes[2]);
        CollectionAssert.AreEqual(new uint[] { 0, 4, 5, 6 }, reading.Ids);
        Assert.IsTrue(shapes[0].HasId, "The 0 of the file is an assigned ID.");
        Assert.AreSame(shapes[0], reading.Tree.FindById(0));
        Diagnostic repair = reading.Repairs.Single();
        Assert.AreEqual("0", Argument(repair, "oldId"), "Only the duplicate is reported, not the unknown element.");
        Assert.AreEqual("6", Argument(repair, "newId"));
        Assert.AreEqual("C", Argument(repair, "name"));
    }

    [TestMethod]
    public void Read_AFileThatDeclaresOnlyTheIdZero_KeepsItAndNewShapesNeverGetZero()
    {
        Reading reading = Read(Header + Sp(0, "A"));

        Assert.AreEqual(0, reading.Repairs.Length);
        Assert.AreEqual(0u, reading.Tree.Shapes[0].Id);
        var added = new AutoShape();
        reading.Tree.Shapes.Add(added);
        Assert.AreEqual(2u, added.Id, "The ID after the root's 1; the 0 of the file is not the point from which IDs are allocated, and 0 is never allocated.");
        Assert.AreEqual(0u, reading.Tree.Shapes[0].Id, "The shape keeps its 0 after later mutations.");
    }

    [TestMethod]
    public void AShapeWithoutAnId_HasNoIdUntilTheFileOrATreeGivesIt()
    {
        var shape = new AutoShape();

        Assert.IsFalse(shape.HasId);
        shape.SetIdFromFile(0);
        Assert.IsTrue(shape.HasId);
        shape.SetIdFromFile(4);
        Assert.IsTrue(shape.HasId);
        Assert.AreEqual(4u, shape.Id);
        Assert.IsFalse(new AutoShape { Id = 0 }.HasId);
        Assert.IsTrue(new AutoShape { Id = 8 }.HasId);
    }

    // ---- state after the read ----

    [TestMethod]
    public void Read_AfterTheRepair_TheTreeHoldsEveryIdAndAllocatesAboveTheMaximum()
    {
        Reading reading = Read(Header + Sp(5, "A") + Sp(5, "B") + Sp(6, "C"));

        Assert.IsFalse(reading.Tree.IsIdAssignmentDeferred, "The tree allocates as usual once it is read.");
        var added = new AutoShape();
        reading.Tree.Shapes.Add(added);
        Assert.AreEqual(8u, added.Id, "The largest ID of the tree is 7, which the repair gave to B.");
        var again = new AutoShape();
        reading.Tree.Shapes.Add(again);
        Assert.AreEqual(9u, again.Id);

        // A shape that is removed and added again keeps its ID, and the renumbered shape is not renumbered a second time.
        Shape renumbered = reading.Tree.Shapes[1];
        Assert.IsTrue(reading.Tree.Shapes.Remove(renumbered));
        reading.Tree.Shapes.Add(renumbered);
        Assert.AreEqual(7u, renumbered.Id);
    }

    // ---- alternate content ----

    private const string Aliased =
        "<mc:AlternateContent>"
        + "<mc:Choice Requires=\"a16\"><p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"Chosen\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp></mc:Choice>"
        + "<mc:Fallback><p:sp><p:nvSpPr><p:cNvPr id=\"20\" name=\"Chosen\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp></mc:Fallback>"
        + "</mc:AlternateContent>";

    [TestMethod]
    public void Read_TheIdsOfOtherBranches_RaiseTheMaximumButAreNeverDuplicatesThemselves()
    {
        // Document order: A 2, the block (selected branch 3, fallback alias 20), B 3 (a duplicate of the block's shape), C 2 (a duplicate of A).
        // The maximum is 20 because of the alias: B becomes 21 and C 22. The alias 20 does not make anything a duplicate.
        Reading reading = Read(Header + Sp(2, "A") + Aliased + Sp(3, "B") + Sp(2, "C"));

        AssertSequence(reading.Names, "A", "Chosen", "B", "C");
        CollectionAssert.AreEqual(new uint[] { 2, 3, 21, 22 }, reading.Ids);
        Assert.AreEqual(2, reading.Repairs.Length);
    }

    [TestMethod]
    public void Read_AnAliasThatEqualsAnotherShape_IsNotADuplicate()
    {
        // The fallback of the block declares 4, which the shape after the block declares too. Only the selected branch is in the model, so there is no duplicate.
        const string Block =
            "<mc:AlternateContent>"
            + "<mc:Choice Requires=\"a16\"><p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"Chosen\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp></mc:Choice>"
            + "<mc:Fallback><p:sp><p:nvSpPr><p:cNvPr id=\"4\" name=\"Old\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp></mc:Fallback>"
            + "</mc:AlternateContent>";

        Reading reading = Read(Header + Block + Sp(4, "B"));

        CollectionAssert.AreEqual(new uint[] { 3, 4 }, reading.Ids);
        Assert.AreEqual(0, reading.Repairs.Length);
    }

    [TestMethod]
    public void Write_ARenumberedShapeOfABlock_HasTheNewIdInEveryBranch()
    {
        // The shape of the block repeats the 2 of A. The maximum is 20 (the alias of the fallback), so the shape becomes 21, and the written block names 21 in both branches.
        const string Block =
            "<mc:AlternateContent>"
            + "<mc:Choice Requires=\"a16\"><p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Chosen\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp></mc:Choice>"
            + "<mc:Fallback><p:sp><p:nvSpPr><p:cNvPr id=\"20\" name=\"Chosen\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp></mc:Fallback>"
            + "</mc:AlternateContent>";
        Reading reading = Read(Header + Sp(2, "A") + Block + Sp(5, "B"));
        CollectionAssert.AreEqual(new uint[] { 2, 21, 5 }, reading.Ids);

        XElement written = Write(reading);

        XElement alternate = written.Descendants(XName.Get("AlternateContent", Mc)).Single();
        AssertSequence(
            alternate.Descendants(XName.Get("cNvPr", P)).Select(static element => (string)element.Attribute("id")!),
            "21",
            "21");
        AssertSequence(WrittenIds(written), "1", "2", "21", "21", "5"); // The root, A, the block (twice) and B.
    }

    [TestMethod]
    public void Write_ATreeThatWasRepaired_HasNoDuplicateIds()
    {
        Reading reading = Read(Header + Sp(2, "A") + Group(3, "G", Sp(2, "c") + Sp(3, "d")) + Sp(3, "e") + Sp(1, "f"));

        XElement written = Write(reading);

        string[] ids = WrittenIds(written);
        Assert.AreEqual(ids.Length, ids.Distinct(StringComparer.Ordinal).Count(), "Written IDs: " + string.Join(',', ids));
        AssertSequence(ids, "1", "2", "3", "4", "5", "6", "7");
    }

    // ---- the diagnostic ----

    [TestMethod]
    public void Read_EveryRenumberedShapeIsReportedWithPs0902_WithThePartTheOldAndNewIdAndTheName()
    {
        Reading reading = Read(Header + Sp(2, "First") + Sp(2, "Second") + Sp(3, "Third") + Sp(3, "Fourth"));

        Diagnostic[] repairs = reading.Repairs;
        Assert.AreEqual(2, repairs.Length, "One report for each renumbered shape.");
        Assert.AreEqual(DiagnosticSeverity.Warning, repairs[0].Severity);
        Assert.AreEqual(DiagnosticCategory.SourceCorruption, repairs[0].Category);
        Assert.AreEqual(SlidePart, repairs[0].Location?.PartName);
        Assert.AreEqual(SlidePart, Argument(repairs[0], "part"));
        Assert.AreEqual("2", Argument(repairs[0], "oldId"));
        Assert.AreEqual("4", Argument(repairs[0], "newId"));
        Assert.AreEqual("Second", Argument(repairs[0], "name"));
        Assert.AreEqual("3", Argument(repairs[1], "oldId"));
        Assert.AreEqual("5", Argument(repairs[1], "newId"));
        Assert.AreEqual("Fourth", Argument(repairs[1], "name"));
    }

    // ---- the algorithm on its own ----

    [TestMethod]
    public void Repair_LeavesTheShapesThatTheTreeIssuedAnIdToAlone()
    {
        var tree = new ShapeTree();
        var issued = new AutoShape { Name = "issued" };
        tree.Shapes.Add(issued);
        Assert.AreEqual(2u, issued.Id);
        var fromFile = new AutoShape { Name = "file" };
        fromFile.SetIdFromFile(2);
        tree.IsIdAssignmentDeferred = true;
        tree.Shapes.Add(fromFile);
        tree.IsIdAssignmentDeferred = false;

        IReadOnlyList<RenumberedShape> repaired = DuplicateIdRepair.Repair(tree, []);

        Assert.AreEqual(2u, issued.Id);
        RenumberedShape single = repaired.Single();
        Assert.AreSame(fromFile, single.Shape);
        Assert.AreEqual(2u, single.OldId);
        Assert.AreEqual(3u, single.NewId);
        Assert.AreEqual("file", single.Name);
    }

    [TestMethod]
    public void Repair_AliasesOnlyRaiseTheMaximum()
    {
        var tree = new ShapeTree();
        tree.IsIdAssignmentDeferred = true;
        var first = new AutoShape();
        first.SetIdFromFile(3);
        var second = new AutoShape();
        second.SetIdFromFile(3);
        tree.Shapes.Add(first);
        tree.Shapes.Add(second);
        tree.IsIdAssignmentDeferred = false;

        IReadOnlyList<RenumberedShape> repaired = DuplicateIdRepair.Repair(tree, [3, 40, 7]);

        Assert.AreEqual(3u, first.Id);
        Assert.AreEqual(41u, second.Id);
        Assert.AreEqual(1, repaired.Count);
    }

    [TestMethod]
    public void Read_ATreeWithoutShapes_NeedsNoRepair()
    {
        Reading reading = Read(Header);

        Assert.AreEqual(0, reading.Ids.Length);
        Assert.AreEqual(0, reading.Repairs.Length);
        Assert.IsFalse(reading.Tree.IsIdAssignmentDeferred);
    }
}
