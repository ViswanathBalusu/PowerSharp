// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Effective;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Effective;

/// <summary>
/// Tests of the effective frame (T09.06.01, spec 09 section 6.1, IR-SHP-009, FR-SHP-051): each level as the source, components from two levels,
/// the cache and its invalidation, and the local-to-slide transform over effective frames (FR-SHP-053, FR-SHP-055). The layout level is supplied
/// to a resolver of its own, because a slide has no link to its layout before T07.09.01; the master level is reached through the model.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-SHP-009")]
[Requirement("FR-SHP-051")]
public sealed class EffectiveFrameTests
{
    private const int Threads = 8;
    private static readonly Guid s_seed = new("6b1f0c2e-58d3-4f0a-9a77-1d2c3b4a5968");

    // ---- Fixtures ----

    private static DeclaredTransform Full(long x, long y, long width, long height, int? degrees = null, bool? flipH = null, bool? flipV = null)
    {
        return new DeclaredTransform(At(x, y), Sized(width, height), degrees is { } d ? new Angle(d * 60_000) : null, flipH, flipV);
    }

    private static DeclaredGroupTransform Group(long x, long y, long width, long height, (long X, long Y)? childOffset, (long Width, long Height)? childExtent)
    {
        return new DeclaredGroupTransform(
            At(x, y),
            Sized(width, height),
            childOffset is { } offset ? At(offset.X, offset.Y) : null,
            childExtent is { } extent ? Sized(extent.Width, extent.Height) : null,
            null,
            null,
            null);
    }

    private static Point2D At(long x, long y)
    {
        return new Point2D(new Length(x), new Length(y));
    }

    private static Size2D Sized(long width, long height)
    {
        return new Size2D(new Length(width), new Length(height));
    }

    private static ShapeFrame Frame(long x, long y, long width, long height, int degrees = 0, bool flipH = false, bool flipV = false)
    {
        return new ShapeFrame(new Length(x), new Length(y), new Length(width), new Length(height), new Angle(degrees * 60_000), flipH, flipV);
    }

    private static void AssertFrame(ShapeFrame expected, SourceLevel source, ModelNode? node, EffectiveValue<ShapeFrame> actual)
    {
        Assert.AreEqual(expected, actual.Value);
        Assert.AreEqual(source, actual.Source);
        Assert.AreSame(node, actual.SourceNode);
    }

    private static void AssertOrigin(double x, double y, Shape shape)
    {
        (double actualX, double actualY) = shape.GetLocalToSlideTransform().TransformPoint(0, 0);
        Assert.AreEqual(x, actualX, 1e-6);
        Assert.AreEqual(y, actualY, 1e-6);
    }

    /// <summary>A resolver whose layout and master placeholders are the given shapes, as the chain of a slide placeholder will find them.</summary>
    private static EffectiveFrameResolver WithChain(Shape onSlide, Shape? layout, Shape? master)
    {
        return new EffectiveFrameResolver(
        [
            new LevelProvider<Shape, Shape>(SourceLevel.Layout, shape => ReferenceEquals(shape, onSlide) ? layout : null),
            new LevelProvider<Shape, Shape>(SourceLevel.Master, shape => ReferenceEquals(shape, onSlide) ? master : null),
        ]);
    }

    // ---- Each level as the source ----

    [TestMethod]
    public void Declared_AllComponents_ComeFromTheShape()
    {
        var deck = new Deck();
        AutoShape shape = deck.OnSlide(Full(10, 20, 300, 400, 30, true, false));

        AssertFrame(Frame(10, 20, 300, 400, 30, true), SourceLevel.Declared, shape, shape.GetEffectiveFrame());
    }

    [TestMethod]
    public void Layout_PlaceholderWithoutTransform_ReportsTheFrameAndLevelOfTheLayout()
    {
        var deck = new Deck();
        AutoShape master = deck.OnMaster(PlaceholderType.Title, Full(1, 2, 3, 4, 10));
        AutoShape layout = deck.OnLayout(PlaceholderType.Title, Full(50, 60, 700, 800, 90, false, true));
        AutoShape shape = deck.OnSlide(null, PlaceholderType.Title);

        EffectiveValue<ShapeFrame> frame = WithChain(shape, layout, master).Get(shape);

        AssertFrame(Frame(50, 60, 700, 800, 90, false, true), SourceLevel.Layout, layout, frame);
    }

    [TestMethod]
    public void Master_SlidePlaceholder_PassesALayoutPlaceholderThatDeclaresNothing()
    {
        var deck = new Deck();
        AutoShape master = deck.OnMaster(PlaceholderType.Title, Full(1, 2, 3, 4, 10));
        AutoShape layout = deck.OnLayout(PlaceholderType.Title, null);
        AutoShape shape = deck.OnSlide(null, PlaceholderType.Title);

        AssertFrame(Frame(1, 2, 3, 4, 10), SourceLevel.Master, master, WithChain(shape, layout, master).Get(shape));
        AssertFrame(Frame(1, 2, 3, 4, 10), SourceLevel.Master, master, WithChain(shape, null, master).Get(shape));
    }

    [TestMethod]
    public void Master_LayoutPlaceholder_InheritsThroughTheModel()
    {
        var deck = new Deck();
        AutoShape master = deck.OnMaster(PlaceholderType.Body, Full(5, 6, 70, 80), 1);
        AutoShape layout = deck.OnLayout(PlaceholderType.Body, null, 1);

        AssertFrame(Frame(5, 6, 70, 80), SourceLevel.Master, master, layout.GetEffectiveFrame());
    }

    [TestMethod]
    public void Master_NotesPlaceholder_InheritsFromTheNotesMaster()
    {
        var deck = new Deck();
        var notesMaster = new NotesMaster(deck.Presentation);
        deck.Presentation.SetNotesMaster(notesMaster);
        AutoShape body = Deck.Add(notesMaster, Full(9, 8, 7, 6), new Placeholder(PlaceholderType.Body, 1));
        AutoShape onNotes = Deck.Add(new NotesSlide(deck.Presentation), null, new Placeholder(PlaceholderType.Body, 1));

        AssertFrame(Frame(9, 8, 7, 6), SourceLevel.Master, body, onNotes.GetEffectiveFrame());
    }

    [TestMethod]
    public void BuiltInDefault_NothingDeclared_IsAnEmptyFrameAtTheOrigin()
    {
        var deck = new Deck();
        AutoShape plain = deck.OnSlide(null);
        AutoShape empty = deck.OnSlide(new DeclaredTransform(null, null, null, null, null));
        AutoShape unmatched = deck.OnLayout(PlaceholderType.Title, null);

        AssertFrame(default, SourceLevel.BuiltInDefault, null, plain.GetEffectiveFrame());
        AssertFrame(default, SourceLevel.BuiltInDefault, null, empty.GetEffectiveFrame());
        AssertFrame(default, SourceLevel.BuiltInDefault, null, unmatched.GetEffectiveFrame());
    }

    [TestMethod]
    public void ShapeThatIsNotAPlaceholder_DoesNotInherit()
    {
        var deck = new Deck();
        _ = deck.OnMaster(PlaceholderType.Title, Full(1, 2, 3, 4));
        AutoShape shape = Deck.Add(deck.Layout, null, null);

        Assert.AreEqual(SourceLevel.BuiltInDefault, shape.GetEffectiveFrame().Source);
    }

    [TestMethod]
    public void Group_ResolvesItsOwnTransform()
    {
        var deck = new Deck();
        var group = new GroupShape
        {
            DeclaredGroupTransform = new DeclaredGroupTransform(At(1, 2), Sized(30, 40), At(5, 6), Sized(7, 8), new Angle(60_000 * 45), true, true),
        };
        deck.Slide.Shapes.Shapes.Add(group);

        AssertFrame(Frame(1, 2, 30, 40, 45, true, true), SourceLevel.Declared, group, group.GetEffectiveFrame());
        Assert.AreEqual(new Rect2D(At(5, 6), Sized(7, 8)), EffectiveFrameResolver.Default.GetChildSpace(group));
    }

    // ---- Partial transforms ----

    [TestMethod]
    public void PartialTransforms_AtTwoLevels_CombineComponentByComponent()
    {
        var deck = new Deck();
        AutoShape master = deck.OnMaster(PlaceholderType.Title, Full(1, 2, 300, 400, 90, true, true));
        AutoShape layout = deck.OnLayout(PlaceholderType.Title, new DeclaredTransform(At(50, 60), null, null, false, null));

        // The offset and flipH are the layout's, the rest is the master's; an explicit false hides the true below it.
        AssertFrame(Frame(50, 60, 300, 400, 90, false, true), SourceLevel.Declared, layout, layout.GetEffectiveFrame());

        EffectiveFrameResolver frames = EffectiveFrameResolver.Default;
        Assert.AreEqual(new EffectiveValue<Point2D>(At(50, 60), SourceLevel.Declared, layout), frames.Offset.Resolve(layout));
        Assert.AreEqual(new EffectiveValue<Size2D>(Sized(300, 400), SourceLevel.Master, master), frames.Extent.Resolve(layout));
        Assert.AreEqual(new EffectiveValue<Angle>(new Angle(90 * 60_000), SourceLevel.Master, master), frames.Rotation.Resolve(layout));
        Assert.AreEqual(new EffectiveValue<bool>(false, SourceLevel.Declared, layout), frames.FlipHorizontal.Resolve(layout));
        Assert.AreEqual(new EffectiveValue<bool>(true, SourceLevel.Master, master), frames.FlipVertical.Resolve(layout));
    }

    [TestMethod]
    public void PartialTransforms_OfLayoutAndMaster_ReportTheStrongerOfThem()
    {
        var deck = new Deck();
        AutoShape master = deck.OnMaster(PlaceholderType.Title, Full(1, 2, 300, 400, 90));
        AutoShape layout = deck.OnLayout(PlaceholderType.Title, new DeclaredTransform(null, Sized(70, 80), null, null, null));
        AutoShape shape = deck.OnSlide(null, PlaceholderType.Title);
        EffectiveFrameResolver frames = WithChain(shape, layout, master);

        AssertFrame(Frame(1, 2, 70, 80, 90), SourceLevel.Layout, layout, frames.Get(shape));

        // Three levels: the flip of the shape itself.
        shape.DeclaredTransform = new DeclaredTransform(null, null, null, null, true);
        AssertFrame(Frame(1, 2, 70, 80, 90, false, true), SourceLevel.Declared, shape, frames.Get(shape));
    }

    [TestMethod]
    public void EachComponent_AloneAtTheShape_LeavesTheOthersInherited()
    {
        var deck = new Deck();
        _ = deck.OnMaster(PlaceholderType.Title, Full(1, 2, 3, 4, 5, true, true));
        AutoShape layout = deck.OnLayout(PlaceholderType.Title, null);
        (DeclaredTransform Declared, ShapeFrame Expected)[] cases =
        [
            (new DeclaredTransform(At(0, 0), null, null, null, null), Frame(0, 0, 3, 4, 5, true, true)),
            (new DeclaredTransform(null, Sized(0, 0), null, null, null), Frame(1, 2, 0, 0, 5, true, true)),
            (new DeclaredTransform(null, null, Angle.Zero, null, null), Frame(1, 2, 3, 4, 0, true, true)),
            (new DeclaredTransform(null, null, null, false, null), Frame(1, 2, 3, 4, 5, false, true)),
            (new DeclaredTransform(null, null, null, null, false), Frame(1, 2, 3, 4, 5, true, false)),
        ];

        foreach ((DeclaredTransform declared, ShapeFrame expected) in cases)
        {
            layout.DeclaredTransform = declared;
            AssertFrame(expected, SourceLevel.Declared, layout, layout.GetEffectiveFrame());
        }
    }

    [TestMethod]
    [Requirement("FR-SHP-052")]
    public void Rotation_IsNormalizedInTheFrame_AndKeptAsDeclared()
    {
        var deck = new Deck();
        AutoShape shape = deck.OnSlide(Full(0, 0, 10, 10, -90));

        Assert.AreEqual(new Angle(270 * 60_000), shape.GetEffectiveFrame().Value.Rotation);
        Assert.AreEqual(new Angle(-90 * 60_000), EffectiveFrameResolver.Default.Rotation.Resolve(shape).Value);
    }

    // ---- The one store of the transform ----

    [TestMethod]
    public void TableOfTheReaders_StoresTheTransformOnTheShape()
    {
        var shape = new AutoShape();
        var group = new GroupShape();
        var table = new ShapeTransformTable();

        table.Set(shape, Full(1, 2, 3, 4));
        table.SetGroup(group, Group(5, 6, 7, 8, (0, 0), (7, 8)));

        Assert.AreEqual(Frame(1, 2, 3, 4), shape.GetEffectiveFrame().Value);
        Assert.AreEqual(Frame(5, 6, 7, 8), group.GetEffectiveFrame().Value);

        shape.DeclaredTransform = Full(9, 9, 9, 9);
        Assert.AreEqual(Full(9, 9, 9, 9), table.Get(shape));
        Assert.AreEqual(Full(9, 9, 9, 9), new ShapeTransformTable().Get(shape), "The transform does not depend on the table.");
        Assert.AreEqual(0, table.Count, "Nothing was read.");
    }

    [TestMethod]
    public void TableOfTheReaders_KeepsWhatWasReadBesideTheChangedTransform_AndMovesBoth()
    {
        var from = new AutoShape();
        var to = new AutoShape();
        var table = new ShapeTransformTable();
        table.SetRead(from, new TransformRead(Full(1, 2, 3, 4), []));
        from.DeclaredTransform = Full(5, 6, 7, 8);

        Assert.IsTrue(table.TryGetEntry(from, out ShapeTransformTable.Entry? entry));
        Assert.AreEqual(Full(5, 6, 7, 8), entry.Transform);
        Assert.AreEqual(Full(1, 2, 3, 4), entry.ReadTransform);

        table.Transfer(from, to);

        Assert.IsFalse(table.TryGetEntry(from, out _));
        Assert.IsNull(from.DeclaredTransform);
        Assert.IsTrue(table.TryGetEntry(to, out ShapeTransformTable.Entry? moved));
        Assert.AreEqual(Full(5, 6, 7, 8), moved.Transform);
        Assert.AreEqual(Full(1, 2, 3, 4), moved.ReadTransform);
        Assert.AreEqual(1, table.Count);

        var fromGroup = new GroupShape();
        var toGroup = new GroupShape();
        table.SetRead(fromGroup, new GroupTransformRead(Group(1, 2, 3, 4, null, null), []));
        table.Transfer(fromGroup, toGroup);
        Assert.IsNull(fromGroup.DeclaredGroupTransform);
        Assert.AreEqual(Group(1, 2, 3, 4, null, null), toGroup.DeclaredGroupTransform);
    }

    [TestMethod]
    public void DeclaredTransform_OfAGroup_IsRefused()
    {
        var group = new GroupShape();

        Assert.ThrowsExactly<InvalidOperationException>(() => group.DeclaredTransform = Full(1, 2, 3, 4));
        group.DeclaredTransform = null;
        Assert.IsNull(group.DeclaredGroupTransform);
    }

    // ---- The cache (FR-ARC-031, FR-ARC-070) ----

    [TestMethod]
    [Requirement("FR-ARC-031")]
    public void Cache_FollowsTheShapeTheLayoutAndTheMaster()
    {
        var deck = new Deck();
        AutoShape master = deck.OnMaster(PlaceholderType.Title, Full(1, 1, 1, 1));
        AutoShape layout = deck.OnLayout(PlaceholderType.Title, null);
        AutoShape shape = deck.OnSlide(null, PlaceholderType.Title);
        EffectiveFrameResolver frames = WithChain(shape, layout, master);

        AssertFrame(Frame(1, 1, 1, 1), SourceLevel.Master, master, frames.Get(shape));

        master.DeclaredTransform = Full(2, 2, 2, 2);
        AssertFrame(Frame(2, 2, 2, 2), SourceLevel.Master, master, frames.Get(shape));
        AssertFrame(Frame(2, 2, 2, 2), SourceLevel.Master, master, layout.GetEffectiveFrame());

        layout.DeclaredTransform = Full(3, 3, 3, 3);
        AssertFrame(Frame(3, 3, 3, 3), SourceLevel.Layout, layout, frames.Get(shape));

        shape.DeclaredTransform = Full(4, 4, 4, 4);
        AssertFrame(Frame(4, 4, 4, 4), SourceLevel.Declared, shape, frames.Get(shape));

        shape.DeclaredTransform = null;
        layout.DeclaredTransform = null;
        master.DeclaredTransform = null;
        AssertFrame(default, SourceLevel.BuiltInDefault, null, frames.Get(shape));
    }

    [TestMethod]
    public void Cache_FollowsAChangeOfThePlaceholderChain()
    {
        var deck = new Deck();
        AutoShape title = deck.OnMaster(PlaceholderType.Title, Full(1, 1, 1, 1));
        AutoShape footer = deck.OnMaster(PlaceholderType.Footer, Full(2, 2, 2, 2), 3);
        AutoShape layout = deck.OnLayout(PlaceholderType.Title, null);
        Assert.AreSame(title, layout.GetEffectiveFrame().SourceNode);

        layout.Placeholder = new Placeholder(PlaceholderType.Footer, 3);
        AssertFrame(Frame(2, 2, 2, 2), SourceLevel.Master, footer, layout.GetEffectiveFrame());

        Assert.IsTrue(deck.Master.Shapes.Shapes.Remove(footer));
        AssertFrame(default, SourceLevel.BuiltInDefault, null, layout.GetEffectiveFrame());
    }

    [TestMethod]
    public void Cache_FollowsTheRollbackOfATransaction()
    {
        var deck = new Deck();
        AutoShape shape = deck.OnSlide(Full(1, 2, 3, 4));
        var group = new GroupShape { DeclaredGroupTransform = Group(1, 2, 3, 4, (0, 0), (3, 4)) };
        deck.Slide.Shapes.Shapes.Add(group);

        using (var transaction = DeckTransaction.Begin(deck.Presentation))
        {
            shape.DeclaredTransform = Full(5, 6, 7, 8);
            group.DeclaredGroupTransform = null;
            Assert.AreEqual(Frame(5, 6, 7, 8), shape.GetEffectiveFrame().Value);
            Assert.AreEqual(default, group.GetEffectiveFrame().Value);
            Assert.IsTrue(transaction.IsReversible);
            transaction.Rollback();
        }

        Assert.AreEqual(Frame(1, 2, 3, 4), shape.GetEffectiveFrame().Value);
        Assert.AreEqual(Frame(1, 2, 3, 4), group.GetEffectiveFrame().Value);
    }

    [TestMethod]
    public void SettingAnEqualTransform_OrReading_IsNotAMutation()
    {
        var deck = new Deck();
        AutoShape shape = deck.OnSlide(Full(1, 2, 3, 4));
        long version = deck.Presentation.Version;

        shape.DeclaredTransform = Full(1, 2, 3, 4);
        _ = shape.GetEffectiveFrame();
        _ = shape.GetLocalToSlideTransform();
        _ = shape.GetSlideBounds();
        Assert.AreEqual(version, deck.Presentation.Version);

        shape.DeclaredTransform = Full(1, 2, 3, 5);
        Assert.IsGreaterThan(version, deck.Presentation.Version);
    }

    [TestMethod]
    public void DetachedShape_IsResolvedWithoutACache()
    {
        var shape = new AutoShape { DeclaredTransform = Full(1, 2, 3, 4) };

        Assert.AreEqual(Frame(1, 2, 3, 4), shape.GetEffectiveFrame().Value);
        Assert.IsFalse(EffectiveCache.IsTracked(shape));

        shape.DeclaredTransform = Full(5, 6, 7, 8);
        Assert.AreEqual(Frame(5, 6, 7, 8), shape.GetEffectiveFrame().Value);
        AssertOrigin(5, 6, shape);
    }

    [TestMethod]
    public void CacheHit_DoesNotAllocate()
    {
        var deck = new Deck();
        _ = deck.OnMaster(PlaceholderType.Title, Full(1, 2, 3, 4, 30));
        AutoShape layout = deck.OnLayout(PlaceholderType.Title, null);
        long sum = 0;

        // One round may be charged for something the runtime does by itself (tiered compilation); an allocation of the reads would be in every round.
        long fewest = long.MaxValue;
        for (int round = 0; round < 6; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 2_000; i++)
            {
                sum += layout.GetEffectiveFrame().Value.X.Emu;
                sum += (long)layout.GetLocalToSlideTransform().LocalWidth;
                sum += layout.GetSlideBounds().X.Emu;
                sum += layout.GetSlideBounds(BoundsKind.Frame).X.Emu;
                sum += layout.GetSlideBounds(BoundsKind.Visual).X.Emu;
            }

            fewest = Math.Min(fewest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.AreEqual(0L, fewest);
        Assert.AreNotEqual(0L, sum);
    }

    [TestMethod]
    [DoNotParallelize] // Its threads must get processors: with the other tests of the assembly they wait longer for one than the limit allows.
    [Requirement("FR-ARC-070")]
    public void ConcurrentReaders_SeeTheSameFrames()
    {
        for (int round = 0; round < 5; round++)
        {
            var deck = new Deck();
            AutoShape master = deck.OnMaster(PlaceholderType.Title, Full(1, 2, 30, 40));
            AutoShape layout = deck.OnLayout(PlaceholderType.Title, new DeclaredTransform(At(7, 8), null, null, null, null));
            var group = new GroupShape { DeclaredGroupTransform = Group(100, 200, 20, 20, (0, 0), (10, 10)) };
            deck.Slide.Shapes.Shapes.Add(group);
            var child = new AutoShape { DeclaredTransform = Full(5, 5, 5, 5) };
            group.Shapes.Add(child);
            using var start = new Barrier(Threads);
            int wrong = 0;
            var threads = new Thread[Threads];
            for (int t = 0; t < Threads; t++)
            {
                threads[t] = new Thread(() =>
                {
                    start.SignalAndWait();
                    for (int i = 0; i < 200; i++)
                    {
                        bool right = layout.GetEffectiveFrame() == new EffectiveValue<ShapeFrame>(Frame(7, 8, 30, 40), SourceLevel.Declared, layout)
                            && master.GetEffectiveFrame().Value == Frame(1, 2, 30, 40)
                            && child.GetSlideBounds() == new Rect2D(At(110, 210), Sized(10, 10));
                        if (!right)
                        {
                            _ = Interlocked.Increment(ref wrong);
                        }
                    }
                });
                threads[t].Start();
            }

            foreach (Thread thread in threads)
            {
                thread.Join();
            }

            Assert.AreEqual(0, wrong);
        }
    }

    // ---- The local-to-slide transform ----

    [TestMethod]
    [Requirement("FR-SHP-053")]
    public void LocalToSlide_FollowsTheShapeToAnotherGroup_AndChangesOfTheGroups()
    {
        var deck = new Deck();
        var first = new GroupShape { DeclaredGroupTransform = Group(100, 100, 100, 100, (0, 0), (100, 100)) };
        var outer = new GroupShape { DeclaredGroupTransform = Group(1000, 0, 400, 400, (0, 0), (200, 200)) };
        var second = new GroupShape { DeclaredGroupTransform = Group(10, 20, 50, 50, (0, 0), (50, 50)) };
        deck.Slide.Shapes.Shapes.Add(first);
        deck.Slide.Shapes.Shapes.Add(outer);
        outer.Shapes.Add(second);
        var shape = new AutoShape { DeclaredTransform = Full(5, 6, 10, 10) };
        first.Shapes.Add(shape);

        AssertOrigin(105, 106, shape);
        Assert.AreEqual(Frame(5, 6, 10, 10), shape.GetEffectiveFrame().Value, "The frame stays in the child space of the group.");

        Assert.IsTrue(first.Shapes.Remove(shape));
        second.Shapes.Add(shape);

        // In the outer child space the shape is at (15, 26); the outer group doubles it and moves it by 1000.
        AssertOrigin(1030, 52, shape);
        Assert.AreEqual(Sized(20, 20), shape.GetLocalToSlideTransform().LocalSize);

        outer.DeclaredGroupTransform = Group(0, 0, 200, 200, (0, 0), (200, 200));
        AssertOrigin(15, 26, shape);
    }

    [TestMethod]
    public void LocalToSlide_InsideAGroup_UsesInheritedFrames()
    {
        var deck = new Deck();
        _ = deck.OnMaster(PlaceholderType.Title, Full(5, 6, 10, 20));
        var group = new GroupShape { DeclaredGroupTransform = Group(100, 200, 300, 300, (0, 0), (100, 100)) };
        deck.Layout.Shapes.Shapes.Add(group);
        var inGroup = new AutoShape { Placeholder = new Placeholder(PlaceholderType.Title) };
        group.Shapes.Add(inGroup);

        Assert.AreEqual(SourceLevel.Master, inGroup.GetEffectiveFrame().Source);
        AssertOrigin(115, 218, inGroup);
        Assert.AreEqual(Sized(30, 60), inGroup.GetLocalToSlideTransform().LocalSize);
    }

    [TestMethod]
    [Requirement("FR-SHP-055")]
    public void ChildSpace_MissingOrZeroExtent_UsesScaleOneAndReportsOnce()
    {
        // The expected positions are those that PowerPoint shows for a group at (100, 100) with a child at (100, 100): without a:chOff the
        // child offset is zero, without a:chExt (or with a zero one) the children keep their size.
        ((long X, long Y)? ChildOffset, (long Width, long Height)? ChildExtent, long Expected)[] cases =
        [
            (null, null, 200),
            ((100, 100), null, 100),
            ((100, 100), (0, 0), 100),
        ];
        foreach (((long X, long Y)? childOffset, (long Width, long Height)? childExtent, long expected) in cases)
        {
            var deck = new Deck();
            var sink = new CollectingDiagnosticsSink();
            deck.Presentation.EditDiagnostics = new DiagnosticsReporter(sink);
            var group = new GroupShape { DeclaredGroupTransform = Group(100, 100, 180, 120, childOffset, childExtent) };
            deck.Slide.Shapes.Shapes.Add(group);
            var shape = new AutoShape { DeclaredTransform = Full(100, 100, 60, 40) };
            group.Shapes.Add(shape);

            AssertOrigin(expected, expected, shape);
            AssertOrigin(expected, expected, shape);

            Assert.AreEqual(Sized(60, 40), shape.GetLocalToSlideTransform().LocalSize);
            Assert.AreEqual("PS0904", Assert.ContainsSingle(sink.Diagnostics).Code.Value);
        }
    }

    [TestMethod]
    public void ChildSpace_MissingOffsetOnly_IsZero()
    {
        var group = new GroupShape { DeclaredGroupTransform = Group(100, 100, 180, 120, null, (180, 120)) };
        var shape = new AutoShape { DeclaredTransform = Full(200, 180, 80, 40) };
        group.Shapes.Add(shape);

        AssertOrigin(300, 280, shape);
    }

    [TestMethod]
    public void ArgumentsAreChecked()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => EffectiveFrameResolver.Default.Get(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => EffectiveFrameResolver.Default.GetLocalToSlide(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => EffectiveFrameResolver.Default.GetChildSpace(null!));
    }

    /// <summary>A presentation with one master, one layout and one slide.</summary>
    private sealed class Deck
    {
        public Deck()
        {
            Presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
            Master = new SlideMaster(Presentation);
            Presentation.PageIds.AssignNewId(Master);
            Presentation.Masters.AttachLast(Master);
            Layout = new SlideLayout(Presentation);
            Presentation.PageIds.AssignNewId(Layout);
            Master.Layouts.AttachLast(Layout);
            Slide = new Slide(Presentation);
            Presentation.PageIds.AssignNewId(Slide);
            Presentation.Slides.AttachLast(Slide);
        }

        public Presentation Presentation { get; }

        public SlideMaster Master { get; }

        public SlideLayout Layout { get; }

        public Slide Slide { get; }

        public static AutoShape Add(SlideBase page, DeclaredTransform? transform, Placeholder? placeholder)
        {
            var shape = new AutoShape { Placeholder = placeholder, DeclaredTransform = transform };
            page.Shapes.Shapes.Add(shape);
            return shape;
        }

        public AutoShape OnMaster(PlaceholderType type, DeclaredTransform? transform, uint index = 0)
        {
            return Add(Master, transform, new Placeholder(type, index));
        }

        public AutoShape OnLayout(PlaceholderType type, DeclaredTransform? transform, uint index = 0)
        {
            return Add(Layout, transform, new Placeholder(type, index));
        }

        public AutoShape OnSlide(DeclaredTransform? transform, PlaceholderType? type = null)
        {
            return Add(Slide, transform, type is { } placeholder ? new Placeholder(placeholder) : null);
        }
    }
}
