// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Shapes;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests of the public transform (T09.06.03, spec 09 section 3.4, FR-SHP-058): one part set on an inheriting placeholder declares the whole transform, a
/// partial value keeps what another shape declares, and what is written for both. The inheriting placeholder is the title of a layout, which inherits from
/// its master through the model.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-058")]
[Requirement("FR-SHP-050")]
[Requirement("IR-SHP-011")]
public sealed class PlaceholderTransformTests
{
    private static string WrittenXfrm(ShapeTree tree)
    {
        var reading = new GeometryTreeHarness.Reading
        {
            Tree = tree,
            Layout = PagePartLayout.Empty,
            State = new ShapeReadState { Transforms = new ShapeTransformTable() },
            Geometries = new ShapeGeometryTable(),
            Codes = [],
        };
        XElement properties = GeometryTreeHarness.ShapeProperties(GeometryTreeHarness.Write(reading, out _)).Single();
        return GeometryTreeHarness.Content(properties);
    }

    private static (ShapeDeck Deck, AutoShape Master, AutoShape Layout) InheritingTitle(DeclaredTransform onMaster)
    {
        var deck = new ShapeDeck();
        AutoShape master = Add(deck.Master, new AutoShape(), PlaceholderType.Title, onMaster);
        return (deck, master, Add(deck.Layout, new AutoShape(), PlaceholderType.Title));
    }

    [TestMethod]
    public void MovingAnInheritingTitle_WritesAFullTransform()
    {
        (_, _, AutoShape title) = InheritingTitle(Full(100, 200, 3_000, 400, 15, flipH: true));
        Assert.IsNull(title.Transform);

        title.Transform = new DeclaredTransform(At(700, 800), null, null, null, null);

        Assert.AreEqual(Full(700, 800, 3_000, 400, 15, flipH: true), title.Transform);

        // 15 degrees are 900,000 units of 1/60,000 degree.
        Assert.AreEqual(
            "<a:xfrm rot=\"900000\" flipH=\"1\"><a:off x=\"700\" y=\"800\"/><a:ext cx=\"3000\" cy=\"400\"/></a:xfrm>",
            WrittenXfrm(title.Tree!));
    }

    [TestMethod]
    public void PositionAndSize_StopInheritingTogether()
    {
        (_, AutoShape master, AutoShape title) = InheritingTitle(Full(100, 200, 3_000, 400));
        title.Transform = new DeclaredTransform(At(700, 800), null, null, null, null);

        master.Transform = Full(1, 2, 3, 4, 90);

        Assert.AreEqual(Frame(700, 800, 3_000, 400), title.GetEffectiveFrame().Value);
        Assert.AreEqual(SourceLevel.Declared, title.GetEffectiveFrame().Source);

        // Without a transform the placeholder inherits again.
        title.Transform = null;
        Assert.AreEqual(Frame(1, 2, 3, 4, 90), title.GetEffectiveFrame().Value);
    }

    [TestMethod]
    public void EachPart_CompletesTheOthers()
    {
        (DeclaredTransform Set, DeclaredTransform Expected)[] cases =
        [
            (new DeclaredTransform(null, Sized(5, 6), null, null, null), Full(100, 200, 5, 6, 15, true)),
            (new DeclaredTransform(null, null, Degrees(90), null, null), Full(100, 200, 3_000, 400, 90, true)),
            (new DeclaredTransform(null, null, null, false, null), Full(100, 200, 3_000, 400, 15)),
            (new DeclaredTransform(null, null, null, null, true), Full(100, 200, 3_000, 400, 15, true, true)),
        ];
        foreach ((DeclaredTransform set, DeclaredTransform expected) in cases)
        {
            (_, _, AutoShape title) = InheritingTitle(Full(100, 200, 3_000, 400, 15, flipH: true));
            title.Transform = set;
            Assert.AreEqual(expected, title.Transform);
        }
    }

    [TestMethod]
    public void RotationOfZero_OverARotatedPlaceholder_IsWritten()
    {
        (_, _, AutoShape title) = InheritingTitle(Full(100, 200, 3_000, 400, 45, flipV: true));

        title.Transform = new DeclaredTransform(null, null, Degrees(0), null, false);

        // Left out, the rotation and the flip of the master would apply again when the file is read (FR-SHP-051).
        Assert.AreEqual(
            "<a:xfrm rot=\"0\" flipV=\"0\"><a:off x=\"100\" y=\"200\"/><a:ext cx=\"3000\" cy=\"400\"/></a:xfrm>",
            WrittenXfrm(title.Tree!));
    }

    [TestMethod]
    public void PartialTransformOfAPlaceholder_IsCompletedFromWhatItDeclaresFirst()
    {
        (_, _, AutoShape title) = InheritingTitle(Full(100, 200, 3_000, 400, 45));
        title.DeclaredTransform = new DeclaredTransform(null, null, new(-60_000), null, null);

        title.Transform = new DeclaredTransform(At(7, 8), null, null, null, null);

        // The declared rotation stays as it was read; the effective one is 359 degrees.
        Assert.AreEqual(new DeclaredTransform(At(7, 8), Sized(3_000, 400), new(-60_000), false, false), title.Transform);
    }

    [TestMethod]
    public void EmptyTransform_SetsNoPart_AndThePlaceholderGoesOnInheriting()
    {
        (_, AutoShape master, AutoShape title) = InheritingTitle(Full(100, 200, 3_000, 400));

        title.Transform = new DeclaredTransform(null, null, null, null, null);
        master.Transform = Full(1, 2, 3, 4);

        Assert.AreEqual(Frame(1, 2, 3, 4), title.GetEffectiveFrame().Value);
    }

    [TestMethod]
    public void ASet_IsOneChange_AndOneUndoStep()
    {
        (ShapeDeck deck, _, AutoShape title) = InheritingTitle(Full(100, 200, 3_000, 400));
        long version = deck.Presentation.Version;

        title.Transform = new DeclaredTransform(At(7, 8), null, null, null, null);
        Assert.AreEqual(version + 1, deck.Presentation.Version);

        title.Transform = new DeclaredTransform(At(7, 8), null, null, null, null);
        Assert.AreEqual(version + 1, deck.Presentation.Version, "Nothing changes.");

        Assert.IsNotNull(deck.Presentation.History!.Undo());
        Assert.IsNull(title.Transform);
        Assert.AreEqual(Frame(100, 200, 3_000, 400), title.GetEffectiveFrame().Value);
    }

    [TestMethod]
    public void OtherShapes_KeepWhatTheyDeclare()
    {
        var deck = new ShapeDeck();
        AutoShape shape = Add(deck.Slide, new AutoShape(), transform: Full(1, 2, 3, 4, 30));

        shape.Transform = new DeclaredTransform(At(5, 6), null, null, null, true);
        Assert.AreEqual(Full(5, 6, 3, 4, 30, false, true), shape.Transform);

        // A component that nobody declares stays undeclared, also for a placeholder without one to inherit from.
        var offsetOnly = new DeclaredTransform(At(5, 6), null, null, null, null);
        AutoShape plain = Add(deck.Slide, new AutoShape());
        AutoShape orphan = Add(deck.Layout, new AutoShape(), PlaceholderType.Body);
        plain.Transform = offsetOnly;
        orphan.Transform = offsetOnly;
        Assert.AreEqual(offsetOnly, plain.Transform);
        Assert.AreEqual(offsetOnly, orphan.Transform);
    }
}
