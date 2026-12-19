// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Shapes;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests of the geometry of auto shapes, connectors and pictures as a member of the shape (T09.28.01, spec 09 section 3.4): set, change tracking, undo, a
/// geometry shared by two shapes, and a read and write of preset and custom geometry through the model. The markup is written out by hand from ECMA-376
/// Part 1 sections 20.1.9.8 and 20.1.9.18.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-SHP-001")]
[Requirement("FR-SHP-002")]
public sealed class ShapeGeometryMemberTests
{
    private const string Xfrm = "<a:xfrm><a:off x=\"1\" y=\"2\"/><a:ext cx=\"30\" cy=\"40\"/></a:xfrm>";
    private const string RoundRect = "<a:prstGeom prst=\"roundRect\"><a:avLst><a:gd name=\"adj\" fmla=\"val 12000\"/></a:avLst></a:prstGeom>";
    private const string Triangle =
        "<a:custGeom><a:avLst/><a:gdLst/><a:ahLst/><a:cxnLst/><a:rect l=\"0\" t=\"0\" r=\"r\" b=\"b\"/><a:pathLst><a:path w=\"10\" h=\"10\"><a:moveTo><a:pt x=\"0\" y=\"10\"/></a:moveTo>"
        + "<a:lnTo><a:pt x=\"5\" y=\"0\"/></a:lnTo><a:lnTo><a:pt x=\"10\" y=\"10\"/></a:lnTo><a:close/></a:path></a:pathLst></a:custGeom>";

    private static PresetGeometry Rounded(long radius)
    {
        return PresetGeometry.Create(PresetShape.RoundRectangle).WithAdjustment("adj", radius);
    }

    private static string Written(XElement tree, string element)
    {
        return GeometryTreeHarness.Content(GeometryTreeHarness.ShapePropertiesOf(tree, element).Single());
    }

    [TestMethod]
    public void AutoShape_DeclaresNoneUntilOneIsSet_AndNullRemovesIt()
    {
        AutoShape shape = ShapeDeck.Add(new ShapeDeck().Slide, new AutoShape());
        Assert.IsNull(shape.Geometry);

        shape.Geometry = Rounded(25_000);
        Assert.AreEqual(Rounded(25_000), shape.Geometry);

        shape.Geometry = null;
        Assert.IsNull(shape.Geometry);
    }

    [TestMethod]
    public void Picture_HasTheSameMember()
    {
        PictureFrame picture = ShapeDeck.Add(new ShapeDeck().Slide, new PictureFrame());
        Assert.IsNull(picture.Geometry);

        picture.Geometry = PresetGeometry.Create(PresetShape.Ellipse);
        Assert.AreEqual(PresetGeometry.Create(PresetShape.Ellipse), picture.Geometry);
    }

    [TestMethod]
    public void Connector_IsALineUntilOneIsSet_AndRefusesNull()
    {
        Connector connector = ShapeDeck.Add(new ShapeDeck().Slide, new Connector());
        Assert.AreEqual(PresetGeometry.Create(PresetShape.Line), connector.Geometry);
        Assert.IsNull(connector.DeclaredGeometry);

        connector.Geometry = PresetGeometry.Create(PresetShape.BentConnector3);
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => connector.Geometry = null!);
        Assert.AreEqual(PresetGeometry.Create(PresetShape.BentConnector3), connector.Geometry);
    }

    [TestMethod]
    public void Set_IsOneChange_AndAnEqualValueIsNone()
    {
        var deck = new ShapeDeck();
        AutoShape shape = ShapeDeck.Add(deck.Slide, new AutoShape());
        long version = deck.Presentation.Version;

        shape.Geometry = Rounded(25_000);
        Assert.AreEqual(version + 1, deck.Presentation.Version);

        shape.Geometry = Rounded(25_000);
        Assert.AreEqual(version + 1, deck.Presentation.Version);

        shape.Geometry = Rounded(30_000);
        Assert.AreEqual(version + 2, deck.Presentation.Version);
    }

    [TestMethod]
    public void Undo_AndRollback_BringTheGeometryBack()
    {
        var deck = new ShapeDeck();
        AutoShape shape = ShapeDeck.Add(deck.Slide, new AutoShape(), geometry: Rounded(1_000));

        shape.Geometry = null;
        Assert.IsNotNull(deck.Presentation.History!.Undo());
        Assert.AreEqual(Rounded(1_000), shape.Geometry);
        Assert.IsNotNull(deck.Presentation.History!.Redo());
        Assert.IsNull(shape.Geometry);

        using var transaction = DeckTransaction.Begin(deck.Presentation);
        shape.Geometry = Rounded(2_000);
        transaction.Rollback();
        Assert.IsNull(shape.Geometry);
    }

    [TestMethod]
    public void AGeometryUsedByTwoShapes_IsSharedSafely()
    {
        var deck = new ShapeDeck();
        PresetGeometry geometry = Rounded(25_000);
        AutoShape first = ShapeDeck.Add(deck.Slide, new AutoShape());
        AutoShape second = ShapeDeck.Add(deck.Slide, new AutoShape());
        first.Geometry = geometry;
        second.Geometry = first.Geometry;
        Assert.AreSame(geometry, second.Geometry);

        // A geometry never changes, so a new one on the first shape is not seen by the second.
        first.Geometry = geometry.WithAdjustment("adj", 5);
        Assert.AreEqual(Rounded(5), first.Geometry);
        Assert.AreEqual(Rounded(25_000), second.Geometry);
    }

    [TestMethod]
    public void Read_PutsBothKindsOnTheShapes_AndWriteTakesThemFromThere()
    {
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, Xfrm + RoundRect) + GeometryTreeHarness.Cxn(3, Xfrm + Triangle));
        var shape = (AutoShape)reading.Tree.Shapes[0];
        var connector = (Connector)reading.Tree.Shapes[1];

        Assert.AreEqual(12_000, ((PresetGeometry)shape.Geometry!).GetAdjustment("adj"));
        Assert.HasCount(4, ((CustomGeometry)connector.Geometry).Paths.Single().Commands);
        XElement unchanged = GeometryTreeHarness.Write(reading, out _);
        Assert.AreEqual(Xfrm + RoundRect, Written(unchanged, "sp"));
        Assert.AreEqual(Xfrm + Triangle, Written(unchanged, "cxnSp"));

        // The model is the only store: what is set there is written, whatever was read.
        (shape.Geometry, connector.Geometry) = (connector.Geometry, Rounded(5));
        XElement changed = GeometryTreeHarness.Write(reading, out _);
        Assert.AreEqual(Xfrm + RoundRect.Replace("12000", "5", StringComparison.Ordinal), Written(changed, "cxnSp"));
        Assert.AreEqual("custGeom", GeometryTreeHarness.ShapePropertiesOf(changed, "sp").Single().Elements().Last().Name.LocalName);
        Assert.AreSame(shape.Geometry, reading.Geometries.Get(shape));
    }

    [TestMethod]
    public void Write_OfANewShapeWithoutGeometry_GivesItTheOneItHasInTheModel()
    {
        // PowerPoint 16 draws nothing for p:sp without geometry and does not open a file with a p:cxnSp without it.
        var tree = new ShapeTree();
        tree.Shapes.Add(new AutoShape());
        tree.Shapes.Add(new Connector());
        tree.Shapes.Add(new AutoShape { Placeholder = new Placeholder(PlaceholderType.Body, 1) });

        XElement written = GeometryTreeHarness.Write(tree, new ShapeGeometryTable(), out _);

        XElement[] shapes = GeometryTreeHarness.ShapeProperties(written);
        Assert.AreEqual("<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>", GeometryTreeHarness.Content(shapes[0]));
        Assert.AreEqual("<a:prstGeom prst=\"line\"><a:avLst/></a:prstGeom>", Written(written, "cxnSp"));
        Assert.AreEqual(string.Empty, GeometryTreeHarness.Content(shapes[1]), "A placeholder inherits its geometry.");
    }

    [TestMethod]
    public void Write_OfAShapeReadWithoutGeometry_AddsNone()
    {
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, Xfrm) + GeometryTreeHarness.Cxn(3, Xfrm));

        XElement written = GeometryTreeHarness.Write(reading, out _);

        Assert.AreEqual(Xfrm, Written(written, "sp"));
        Assert.AreEqual(Xfrm, Written(written, "cxnSp"));
    }

    [TestMethod]
    public void Write_OfAShapeReadWithoutProperties_AddsNoGeometry()
    {
        // The schema wants p:spPr, which the writer adds empty (SR-SHP-083); a default geometry would draw what the file did not.
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read("<p:sp></p:sp><p:cxnSp></p:cxnSp>");

        XElement written = GeometryTreeHarness.Write(reading, out _);
        Assert.AreEqual(string.Empty, Written(written, "sp"));
        Assert.AreEqual(string.Empty, Written(written, "cxnSp"));

        ((AutoShape)reading.Tree.Shapes[0]).Geometry = PresetGeometry.Create(PresetShape.Ellipse);
        Assert.AreEqual("<a:prstGeom prst=\"ellipse\"><a:avLst/></a:prstGeom>", Written(GeometryTreeHarness.Write(reading, out _), "sp"));
    }

    [TestMethod]
    public void Table_MovesTheGeometryWithWhatWasRead()
    {
        GeometryTreeHarness.Reading reading = GeometryTreeHarness.Read(GeometryTreeHarness.Sp(2, Xfrm + Triangle));
        Shape from = reading.Tree.Shapes.Single();
        ShapeGeometry geometry = from.DeclaredGeometry!;
        var to = new AutoShape();

        reading.Geometries.Transfer(from, to);

        Assert.AreSame(geometry, to.Geometry);
        Assert.IsNull(from.DeclaredGeometry);
        Assert.IsTrue(reading.Geometries.TryGetEntry(to, out ShapeGeometryTable.Entry? entry));
        Assert.AreSame(geometry, entry.ReadGeometry);
        Assert.IsFalse(reading.Geometries.TryGetEntry(from, out _));
    }
}
