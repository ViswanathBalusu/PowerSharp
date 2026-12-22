// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Transactions;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests of <see cref="ShapeCollection.AddAutoShape"/> and <see cref="ShapeCollection.InsertAutoShape"/> (T09.08.01, FR-SHP-250, FR-SHP-256, FR-SHP-257, FR-SHP-258): the shape that they make, the one version step and undo
/// step, the places they work in, and the arguments they refuse. The expected markup is what PowerPoint 2019 (16.0 build 20625) wrote for a rectangle that it inserted, without <c>lang</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-250")]
[Requirement("FR-SHP-256")]
[Requirement("FR-SHP-257")]
[Requirement("FR-SHP-258")]
public sealed class AddShapeTests
{
    internal const string AutoShapeStyle =
        "<p:style><a:lnRef idx=\"2\"><a:schemeClr val=\"accent1\"><a:shade val=\"15000\"/></a:schemeClr></a:lnRef><a:fillRef idx=\"1\"><a:schemeClr val=\"accent1\"/></a:fillRef>"
        + "<a:effectRef idx=\"0\"><a:schemeClr val=\"accent1\"/></a:effectRef><a:fontRef idx=\"minor\"><a:schemeClr val=\"lt1\"/></a:fontRef></p:style>";

    private static readonly uint[] s_ids = [4, 2, 5, 3, 6];
    private static readonly string[] s_names = ["Rectangle 3", "Rectangle 1", "Rectangle 4", "Rectangle 2", "Rectangle 5"];

    private static ShapeCollection Root(SlideBase page)
    {
        return page.Shapes.Shapes;
    }

    // ---- the shape ----

    [TestMethod]
    public void AddAutoShape_MakesAnOrdinaryShapeWithThePresetAndTheBounds()
    {
        var deck = new ShapeDeck();

        AutoShape shape = Root(deck.Slide).AddAutoShape(PresetShape.RoundRectangle, Box(10, 20, 300, 400));

        Assert.AreSame(shape, Root(deck.Slide)[0]);
        Assert.AreEqual(ShapeKind.AutoShape, shape.Kind);
        Assert.AreEqual(2u, shape.Id, "The root of the tree has ID 1.");
        Assert.AreEqual("Rectangle: Rounded Corners 1", shape.Name);
        Assert.AreEqual(new DeclaredTransform(At(10, 20), Sized(300, 400), null, null, null), shape.Transform);
        Assert.AreEqual(PresetShape.RoundRectangle, ((PresetGeometry)shape.Geometry!).Preset);
        Assert.IsNull(shape.Placeholder);
        Assert.IsFalse(shape.IsTextBox);
        Assert.IsNull(shape.Format.Fill);
        Assert.IsNull(shape.Format.Line);
        Assert.AreEqual(1, shape.TextBody!.Paragraphs.Count);
        Assert.AreEqual(0, shape.TextBody.Paragraphs[0].Items.Count);
    }

    [TestMethod]
    public void AddAutoShape_IsWrittenAsPowerPointWritesARectangle()
    {
        var deck = new ShapeDeck();
        AutoShape shape = Root(deck.Slide).AddAutoShape(PresetShape.Rectangle, Box(127_000, 127_000, 1_270_000, 635_000));

        XElement written = NewShapeXml.WriteShapes(deck.Slide.Shapes).Single();

        Assert.AreEqual(XName.Get("sp", NewShapeXml.P), written.Name);
        NewShapeXml.AssertContent(
            "<p:nvSpPr><p:cNvPr id=\"2\" name=\"Rectangle 1\"><a:extLst><a:ext uri=\"{FF2B5EF4-FFF2-40B4-BE49-F238E27FC236}\"><a16:creationId id=\"" + shape.CreationId!.Value.ToString("B").ToUpperInvariant()
            + "\"/></a:ext></a:extLst></p:cNvPr><p:cNvSpPr/><p:nvPr/></p:nvSpPr>"
            + "<p:spPr><a:xfrm><a:off x=\"127000\" y=\"127000\"/><a:ext cx=\"1270000\" cy=\"635000\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr>"
            + AutoShapeStyle
            + "<p:txBody><a:bodyPr rtlCol=\"0\" anchor=\"ctr\"/><a:lstStyle/><a:p><a:pPr algn=\"ctr\"/></a:p></p:txBody>",
            written,
            "The new rectangle");
    }

    [TestMethod]
    public void Text_BecomesParagraphsAndLineBreaksInTheCentre()
    {
        var deck = new ShapeDeck();

        AutoShape shape = Root(deck.Slide).AddAutoShape(PresetShape.Ellipse, Box(0, 0, 10, 10), "one\ntwo\vmore");

        Assert.AreEqual("Oval 1", shape.Name);
        Assert.AreEqual(2, shape.TextBody!.Paragraphs.Count);
        Assert.AreEqual("one", ((Run)shape.TextBody.Paragraphs[0].Items.Single()).Text);
        Assert.AreEqual(3, shape.TextBody.Paragraphs[1].Items.Count);
        Assert.IsInstanceOfType<LineBreak>(shape.TextBody.Paragraphs[1].Items[1]);
        foreach (Paragraph paragraph in shape.TextBody.Paragraphs)
        {
            Assert.AreEqual(TextAlignment.Center, paragraph.Properties.Alignment);
        }
    }

    [TestMethod]
    public void EveryPreset_HasANameAndCanBeAdded()
    {
        var deck = new ShapeDeck();
        uint id = 2;
        foreach (PresetShape preset in Enum.GetValues<PresetShape>())
        {
            if (preset == PresetShape.Unknown)
            {
                continue;
            }

            AutoShape shape = Root(deck.Slide).AddAutoShape(preset, Box(0, 0, 100, 100));
            Assert.AreEqual(preset, ((PresetGeometry)shape.Geometry!).Preset);
            Assert.AreEqual(id, shape.Id);
            string number = " " + (id - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            Assert.IsTrue(shape.Name.EndsWith(number, StringComparison.Ordinal) && !shape.Name.StartsWith("Shape ", StringComparison.Ordinal), preset + " is called " + shape.Name);
            id++;
        }

        Assert.AreEqual(188u, id - 1, "The 187 presets of ST_ShapeType, after the root with ID 1.");
        XElement[] written = NewShapeXml.WriteShapes(deck.Slide.Shapes);
        Assert.AreEqual(187, written.Select(static shape => shape.Descendants(XName.Get("prstGeom", NewShapeXml.A)).Single().Attribute("prst")!.Value).Distinct().Count());
    }

    // ---- the place ----

    [TestMethod]
    public void AddAutoShape_IsInFront_AndInsertAutoShapeAtTheIndex()
    {
        var deck = new ShapeDeck();
        AutoShape first = Root(deck.Slide).AddAutoShape(PresetShape.Rectangle, Box(0, 0, 1, 1));
        AutoShape second = Root(deck.Slide).AddAutoShape(PresetShape.Rectangle, Box(0, 0, 1, 1));
        AutoShape back = Root(deck.Slide).InsertAutoShape(0, PresetShape.Rectangle, Box(0, 0, 1, 1));
        AutoShape middle = Root(deck.Slide).InsertAutoShape(2, PresetShape.Rectangle, Box(0, 0, 1, 1), "text");
        AutoShape front = Root(deck.Slide).InsertAutoShape(4, PresetShape.Rectangle, Box(0, 0, 1, 1));

        CollectionAssert.AreEqual(new Shape[] { back, first, middle, second, front }, Root(deck.Slide).ToArray());
        CollectionAssert.AreEqual(s_ids, Root(deck.Slide).Select(static shape => shape.Id).ToArray());
        CollectionAssert.AreEqual(s_names, Root(deck.Slide).Select(static shape => shape.Name).ToArray());
        Assert.AreEqual("text", middle.TextBody!.Paragraphs[0].Runs.Single().Text);
    }

    [TestMethod]
    public void OnLayoutsAndMasters_TheShapeIsNoPlaceholder()
    {
        var deck = new ShapeDeck();
        foreach (SlideBase page in new SlideBase[] { deck.Layout, deck.Master })
        {
            AutoShape shape = Root(page).AddAutoShape(PresetShape.Rectangle, Box(0, 0, 10, 10), "Company");

            Assert.IsNull(shape.Placeholder);
            Assert.AreEqual(2u, shape.Id);
            XElement properties = NewShapeXml.Child(NewShapeXml.Child(NewShapeXml.WriteShapes(page.Shapes).Single(), "nvSpPr"), "nvPr");
            Assert.AreEqual("1", properties.Attribute("userDrawn")?.Value);
            Assert.IsFalse(properties.HasElements);
        }
    }

    [TestMethod]
    public void InAGroup_TheShapeHasAnIdOfTheTree()
    {
        var deck = new ShapeDeck();
        var group = new GroupShape();
        Root(deck.Slide).Add(group);

        AutoShape shape = group.Shapes.AddAutoShape(PresetShape.Rectangle, Box(0, 0, 10, 10));

        Assert.AreEqual(3u, shape.Id);
        Assert.AreEqual("Rectangle 2", shape.Name);
        Assert.AreSame(group, shape.ParentGroup);
    }

    [TestMethod]
    public void InAGroupThatIsInNoTree_TheShapeGetsItsIdLater()
    {
        var deck = new ShapeDeck();
        var group = new GroupShape();

        AutoShape shape = group.Shapes.AddAutoShape(PresetShape.Rectangle, Box(0, 0, 10, 10));
        Assert.AreEqual(0u, shape.Id);
        Assert.AreEqual("Rectangle", shape.Name);
        Assert.IsNull(shape.CreationId);

        Root(deck.Slide).Add(group);
        Assert.AreEqual(3u, shape.Id);
        Assert.IsNotNull(shape.CreationId);
    }

    // ---- one change ----

    [TestMethod]
    public void EachAddition_IsOneVersionStepAndOneUndoStep()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        PresentationHistory history = deck.Presentation.History!;
        var dump = new ModelStateDump();
        string empty = dump.Dump(deck.Presentation);
        long version = deck.Presentation.Version;
        int sets = history.ChangeSets.Count;
        var changes = new List<PresentationChange>();
        deck.Presentation.VersionStamp.Changed += changes.Add;

        AutoShape shape = Root(deck.Slide).AddAutoShape(PresetShape.Rectangle, Box(0, 0, 10, 10), "a\nb");

        Assert.AreEqual(version + 1, deck.Presentation.Version);
        Assert.AreEqual(sets + 1, history.ChangeSets.Count);
        Assert.AreEqual(1, changes.Count);
        Assert.AreEqual(ChangeKind.Insert, changes[0].Kind);
        Assert.AreSame(shape, changes[0].Node);
        string added = dump.Dump(deck.Presentation);

        _ = history.Undo();
        ModelStateDump.AssertSame(empty, dump.Dump(deck.Presentation), "undone");
        _ = history.Redo();
        ModelStateDump.AssertSame(added, dump.Dump(deck.Presentation), "redone");
        Assert.AreSame(shape, Root(deck.Slide).Single());
    }

    [TestMethod]
    public void ARolledBackAddition_GivesTheIdBack()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        var dump = new ModelStateDump(includeAllocators: true);
        string before = dump.Dump(deck.Presentation);
        AutoShape first;
        using (var transaction = DeckTransaction.Begin(deck.Presentation))
        {
            first = Root(deck.Slide).AddAutoShape(PresetShape.Rectangle, Box(0, 0, 10, 10));
            transaction.Rollback();
        }

        ModelStateDump.AssertSame(before, dump.Dump(deck.Presentation));
        Assert.IsNull(first.CreationId, "The next shape with the ID gets the same creation ID.");
        AutoShape second = Root(deck.Slide).AddAutoShape(PresetShape.Rectangle, Box(0, 0, 10, 10));
        Assert.AreEqual(2u, second.Id);
        Assert.AreEqual("Rectangle 1", second.Name);
    }

    // ---- arguments ----

    [TestMethod]
    public void InvalidArguments_AreRefusedBeforeAnythingChanges()
    {
        ShapeDeck deck = NewShapeXml.CreateDeckForDumps();
        ShapeCollection shapes = Root(deck.Slide);
        var dump = new ModelStateDump(includeAllocators: true);
        string before = dump.Dump(deck.Presentation);
        long version = deck.Presentation.Version;

        Rect2D box = Box(0, 0, 10, 10);
        AssertRefused("preset", () => shapes.AddAutoShape(PresetShape.Unknown, box));
        AssertRefused("preset", () => shapes.AddAutoShape((PresetShape)5_000, box));
        AssertRefused("bounds", () => shapes.AddAutoShape(PresetShape.Rectangle, Box(0, 0, -1, 10)));
        AssertRefused("bounds", () => shapes.AddAutoShape(PresetShape.Rectangle, Box(0, 0, 10, -1)));
        AssertRefused("bounds", () => shapes.AddAutoShape(PresetShape.Rectangle, Box(27_273_042_316_901, 0, 10, 10)));
        AssertRefused("index", () => shapes.InsertAutoShape(-1, PresetShape.Rectangle, box));
        AssertRefused("index", () => shapes.InsertAutoShape(1, PresetShape.Rectangle, box));
        ArgumentException text = Assert.ThrowsExactly<ArgumentException>(() => shapes.AddAutoShape(PresetShape.Rectangle, box, "ab\r\nc\u0001"));
        Assert.AreEqual("text", text.ParamName);
        Assert.Contains("U+0001", text.Message);
        Assert.Contains("5", text.Message, "The index in the whole text");

        Assert.AreEqual(version, deck.Presentation.Version);
        ModelStateDump.AssertSame(before, dump.Dump(deck.Presentation));
    }

    [TestMethod]
    public void ZeroSize_IsAllowed()
    {
        var deck = new ShapeDeck();

        AutoShape shape = Root(deck.Slide).AddAutoShape(PresetShape.Rectangle, Box(-5, -6, 0, 0));

        Assert.AreEqual(Sized(0, 0), shape.Transform!.Extent);
        Assert.AreEqual(At(-5, -6), shape.Transform.Offset);
    }

    private static void AssertRefused(string parameter, Func<object> action)
    {
        Assert.AreEqual(parameter, Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = action()).ParamName);
    }
}
