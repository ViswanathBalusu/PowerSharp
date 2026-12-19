// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Shapes;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests of the resize of a group (T09.06.05, FR-SHP-059) against positions worked out by hand, and of the kinds that are rendered with their rotation
/// (FR-SHP-060, RR-SHP-013), against the table of spec 09 section 6.17 written out here.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-059")]
[Requirement("FR-SHP-060")]
[Requirement("RR-SHP-013")]
public sealed class GroupResizeTests
{
    private static (GroupShape Group, AutoShape Child) NewGroup(DeclaredGroupTransform? transform, DeclaredTransform child)
    {
        var deck = new ShapeDeck();
        var group = new GroupShape { DeclaredGroupTransform = transform };
        var shape = new AutoShape { DeclaredTransform = child };
        group.Shapes.Add(shape);
        deck.Slide.Shapes.Shapes.Add(group);
        return (group, shape);
    }

    private static DeclaredGroupTransform Declared((long X, long Y, long Width, long Height) frame, (long X, long Y, long Width, long Height)? childSpace)
    {
        return new DeclaredGroupTransform(
            At(frame.X, frame.Y),
            Sized(frame.Width, frame.Height),
            childSpace is { } offset ? At(offset.X, offset.Y) : null,
            childSpace is { } extent ? Sized(extent.Width, extent.Height) : null,
            null,
            null,
            null);
    }

    private static Shape ReadUnknownFrame()
    {
        const string Markup = "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"2\" name=\"F\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
            + "<p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/></p:xfrm><a:graphic><a:graphicData uri=\"urn:unknown\"/></a:graphic></p:graphicFrame>";
        Shape frame = GeometryTreeHarness.Read(Markup).Tree.Shapes.Single();
        Assert.AreEqual(ShapeKind.UnknownGraphicFrame, frame.Kind);
        return frame;
    }

    [TestMethod]
    public void TwiceTheSize_ScalesTheChildren_ThroughTheChildSpaceAlone()
    {
        // The child space is half as large as the frame, so the child is drawn at twice its size: (100 + (60 - 10) x 2, 200 + (45 - 20) x 2).
        (GroupShape group, AutoShape child) = NewGroup(Declared((100, 200, 1_000, 500), (10, 20, 500, 250)), Full(60, 45, 100, 50));
        Assert.AreEqual(Box(200, 250, 200, 100), child.GetSlideBounds());

        group.Transform = group.Transform! with { Extent = Sized(2_000, 1_000) };

        Assert.AreEqual(Box(300, 300, 400, 200), child.GetSlideBounds());
        Assert.AreEqual(Declared((100, 200, 2_000, 1_000), (10, 20, 500, 250)), group.Transform);
        Assert.AreEqual(Full(60, 45, 100, 50), child.Transform);
    }

    [TestMethod]
    public void AMove_MovesTheChildrenAndNothingElse()
    {
        (GroupShape group, AutoShape child) = NewGroup(Declared((100, 200, 1_000, 500), null), Full(30, 40, 10, 20));

        ((Shape)group).Transform = new DeclaredTransform(At(1_100, 1_200), null, null, null, null);

        Assert.AreEqual(Box(1_130, 1_240, 10, 20), child.GetSlideBounds());
        Assert.AreEqual(Declared((1_100, 1_200, 1_000, 500), null), group.Transform);
    }

    [TestMethod]
    public void WithoutAChildSpace_TheGroupDeclaresTheOneItHad_AndTheChildrenScale()
    {
        (GroupShape group, AutoShape child) = NewGroup(Declared((100, 200, 1_000, 500), null), Full(30, 40, 10, 20));
        Assert.AreEqual(Box(130, 240, 10, 20), child.GetSlideBounds());

        ((Shape)group).Transform = new DeclaredTransform(null, Sized(2_000, 1_000), null, null, null);

        Assert.AreEqual(Box(160, 280, 20, 40), child.GetSlideBounds());
        Assert.AreEqual(Declared((100, 200, 2_000, 1_000), (0, 0, 1_000, 500)), group.Transform);

        // The second resize finds a child space and changes the extent only.
        group.Transform = group.Transform! with { Extent = Sized(4_000, 500) };
        Assert.AreEqual(Declared((100, 200, 4_000, 500), (0, 0, 1_000, 500)), group.Transform);
        Assert.AreEqual(Box(220, 240, 40, 20), child.GetSlideBounds());
    }

    [TestMethod]
    public void ZeroChildExtentOnOneAxis_IsReplacedOnThatAxis()
    {
        (GroupShape group, AutoShape child) = NewGroup(Declared((100, 200, 1_000, 500), (10, 20, 500, 0)), Full(60, 45, 100, 50));
        Assert.AreEqual(Box(200, 225, 200, 50), child.GetSlideBounds());

        group.Transform = group.Transform! with { Extent = Sized(1_000, 1_000) };

        Assert.AreEqual(Declared((100, 200, 1_000, 1_000), (10, 20, 500, 500)), group.Transform);
        Assert.AreEqual(Box(200, 250, 200, 100), child.GetSlideBounds());
    }

    [TestMethod]
    public void AChildSpaceThatTheCallerSets_IsUsedAsGiven()
    {
        (GroupShape group, AutoShape child) = NewGroup(Declared((100, 200, 1_000, 500), null), Full(30, 40, 10, 20));

        group.Transform = new DeclaredGroupTransform(null, Sized(2_000, 1_000), null, Sized(2_000, 1_000), null, null, null);

        Assert.AreEqual(Box(130, 240, 10, 20), child.GetSlideBounds());
        Assert.AreEqual(At(100, 200), group.Transform!.Offset);
    }

    [TestMethod]
    public void FirstTransform_AndAGroupWithoutChildren_GetNoChildSpace()
    {
        (GroupShape group, AutoShape child) = NewGroup(null, Full(30, 40, 10, 20));
        group.Transform = Declared((100, 200, 1_000, 500), null);
        Assert.IsNull(group.Transform!.ChildExtent);
        Assert.AreEqual(Box(130, 240, 10, 20), child.GetSlideBounds());

        var empty = new GroupShape { DeclaredGroupTransform = Declared((0, 0, 10, 10), null) };
        empty.Transform = empty.Transform! with { Extent = Sized(20, 20) };
        Assert.AreEqual(Declared((0, 0, 20, 20), null), empty.Transform);
    }

    [TestMethod]
    public void AResize_IsOneUndoStep_AndNullRemovesTheTransform()
    {
        (GroupShape group, AutoShape child) = NewGroup(Declared((100, 200, 1_000, 500), null), Full(30, 40, 10, 20));
        Presentation presentation = group.Presentation!;
        long version = presentation.Version;

        group.Transform = group.Transform! with { Extent = Sized(2_000, 1_000) };
        Assert.AreEqual(version + 1, presentation.Version);
        Assert.IsNotNull(presentation.History!.Undo());
        Assert.AreEqual(Declared((100, 200, 1_000, 500), null), group.Transform);
        Assert.AreEqual(Box(130, 240, 10, 20), child.GetSlideBounds());

        ((Shape)group).Transform = null;
        Assert.IsNull(group.Transform);
        Assert.IsNull(((Shape)group).Transform);
    }

    [TestMethod]
    public void NestedGroup_IsResizedThroughBothChildSpaces()
    {
        var deck = new ShapeDeck();
        var outer = new GroupShape { DeclaredGroupTransform = Declared((0, 0, 100, 100), (0, 0, 100, 100)) };
        var inner = new GroupShape { DeclaredGroupTransform = Declared((10, 10, 50, 50), (0, 0, 50, 50)) };
        var child = new AutoShape { DeclaredTransform = Full(5, 5, 20, 20) };
        inner.Shapes.Add(child);
        outer.Shapes.Add(inner);
        deck.Slide.Shapes.Shapes.Add(outer);
        Assert.AreEqual(Box(15, 15, 20, 20), child.GetSlideBounds());

        outer.Transform = outer.Transform! with { Extent = Sized(200, 200) };

        Assert.AreEqual(Box(30, 30, 40, 40), child.GetSlideBounds());
    }

    // ---- Rotation by kind ----

    [TestMethod]
    public void Supports_IsTheTableOfTheSpecification()
    {
        // Section 6.17, and the kinds it does not list: ink actions, camera feed, unknown content part and unknown shape, which count as supported.
        ShapeKind[] unsupported = [ShapeKind.Table, ShapeKind.Chart, ShapeKind.SmartArt, ShapeKind.LegacyDiagram, ShapeKind.UnknownGraphicFrame];
        ShapeKind[] supported =
        [
            ShapeKind.AutoShape, ShapeKind.TextBox, ShapeKind.Group, ShapeKind.Connector, ShapeKind.Picture, ShapeKind.Audio, ShapeKind.Video,
            ShapeKind.OleObject, ShapeKind.Ink, ShapeKind.Model3D, ShapeKind.SlideZoom, ShapeKind.SectionZoom, ShapeKind.SummaryZoom,
            ShapeKind.InkActions, ShapeKind.CameraFeed, ShapeKind.UnknownContentPart, ShapeKind.UnknownShape,
        ];
        CollectionAssert.AreEquivalent(Enum.GetValues<ShapeKind>(), (ShapeKind[])[.. unsupported, .. supported]);
        foreach (ShapeKind kind in unsupported)
        {
            Assert.IsFalse(RotationSupport.Supports(kind), kind.ToString());
        }

        foreach (ShapeKind kind in supported)
        {
            Assert.IsTrue(RotationSupport.Supports(kind), kind.ToString());
        }
    }

    [TestMethod]
    public void KindWithoutRotation_KeepsItAsData_AndIsPlacedUpright()
    {
        Shape frame = ReadUnknownFrame();
        frame.Transform = Full(10, 20, 300, 40, 90, flipH: true, flipV: true);

        Assert.AreEqual(Frame(10, 20, 300, 40, 90, true, true), frame.GetEffectiveFrame().Value);
        foreach (BoundsKind kind in Enum.GetValues<BoundsKind>())
        {
            Assert.AreEqual(Box(10, 20, 300, 40), frame.GetSlideBounds(kind), kind.ToString());
        }

        ShapeTransform transform = frame.GetLocalToSlideTransform();
        Assert.AreEqual((1.0, 0.0, 0.0, 1.0, 10.0, 20.0), (transform.M11, transform.M12, transform.M21, transform.M22, transform.M31, transform.M32));
    }

    [TestMethod]
    public void KindWithoutRotation_IsStillTurnedByAGroup()
    {
        // The group turns about (50, 20). The center of the frame, (10, 5), lies at (-40, -15) from there, which a quarter turn takes to (15, -40).
        Shape frame = ReadUnknownFrame();
        Assert.IsTrue(frame.Tree!.Shapes.Remove(frame));
        frame.Transform = Full(0, 0, 20, 10, 45);
        var group = new GroupShape { DeclaredGroupTransform = Declared((0, 0, 100, 40), (0, 0, 100, 40)) with { Rotation = Degrees(90) } };
        group.Shapes.Add(frame);
        new ShapeDeck().Slide.Shapes.Shapes.Add(group);

        Assert.AreEqual(Box(60, -30, 10, 20), frame.GetSlideBounds());
    }
}
