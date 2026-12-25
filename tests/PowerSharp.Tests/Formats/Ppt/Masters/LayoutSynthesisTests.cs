// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt.Masters;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Tests.Formats.Ppt.Masters;

/// <summary>The layouts that are made for slides of a file without layouts, and the links of the slide placeholders to them (T22.04.03).</summary>
[TestClass]
public sealed class LayoutSynthesisTests
{
    [TestMethod]
    public void GetOrCreate_EveryRow_HasTheTypeNameAndPlaceholdersOfTheTable()
    {
        foreach (SlideLayoutRow row in SlideLayoutMap.Rows)
        {
            using var fixture = new MasterFixture();

            SlideLayout layout = fixture.Layouts.GetOrCreate(fixture.Master, (uint)row.Geometry, Padded(row.Placeholders));

            Assert.AreEqual(row.Type, layout.LayoutType);
            Assert.AreEqual(row.Name, layout.Name);
            Assert.AreSame(fixture.Master, layout.Master);
            Assert.HasCount(row.Placeholders.Length + 3, layout.Shapes.Shapes, row.Name);
            Assert.AreEqual("PS2213", fixture.Sink.Diagnostics.Single().Code.Value);
        }
    }

    [TestMethod]
    public void GetOrCreate_TwoColumns_HasTheMeasuredBoundsAndInheritsTheRest()
    {
        using var fixture = new MasterFixture();

        SlideLayout layout = fixture.Layouts.GetOrCreate(fixture.Master, 8, [0x0D, 0x13, 0x13, 0, 0, 0, 0, 0]);

        Shape[] shapes = [.. layout.Shapes.Shapes];
        Assert.IsNull(shapes[0].Transform, "the title lies where the master has it");
        AssertFrame(shapes[1], 396, 1150, 2436, 2741);
        AssertFrame(shapes[2], 2928, 1150, 2436, 2741);
        Assert.AreEqual(new Placeholder(PlaceholderType.Object, 1, Size: PlaceholderSize.Half), shapes[1].Placeholder);
        Assert.AreEqual(new Placeholder(PlaceholderType.Object, 2, Size: PlaceholderSize.Half), shapes[2].Placeholder);
        Assert.AreEqual((uint?)10, shapes[3].Placeholder!.Value.Index);
        Assert.AreEqual((uint?)11, shapes[4].Placeholder!.Value.Index);
        Assert.AreEqual((uint?)12, shapes[5].Placeholder!.Value.Index);
        Assert.IsTrue(shapes[3..].All(static shape => shape.Transform is null));
        AssertFrame(shapes[3], 396, 4004, 1296, 230);
    }

    [TestMethod]
    public void GetOrCreate_SameGeometryAndPlaceholders_IsOneLayout()
    {
        using var fixture = new MasterFixture();

        SlideLayout first = fixture.Layouts.GetOrCreate(fixture.Master, 1, [0x0D, 0x0E, 0, 0, 0, 0, 0, 0]);

        Assert.AreSame(first, fixture.Layouts.GetOrCreate(fixture.Master, 1, [0x0D, 0x0E, 0, 0, 0, 0, 0, 0]));

        // PowerPoint uses its content layout for a text placeholder too.
        Assert.AreSame(first, fixture.Layouts.GetOrCreate(fixture.Master, 1, [0x0D, 0x13, 0, 0, 0, 0, 0, 0]));
        Assert.AreNotSame(first, fixture.Layouts.GetOrCreate(fixture.Master, 1, [0x0D, 0x14, 0, 0, 0, 0, 0, 0]));
        Assert.HasCount(2, fixture.Master.Layouts);
    }

    [TestMethod]
    public void GetOrCreate_UnknownGeometry_IsTheBlankLayout()
    {
        using var fixture = new MasterFixture();

        SlideLayout layout = fixture.Layouts.GetOrCreate(fixture.Master, 0xFFFFFFFF, [0xFF, 0x0E, 1, 2, 3, 4, 5, 6]);

        Assert.AreEqual(SlideLayoutType.Blank, layout.LayoutType);
        Assert.AreSame(layout, fixture.Layouts.GetOrCreate(fixture.Master, 0x10, [0, 0, 0, 0, 0, 0, 0, 0]));
    }

    [TestMethod]
    public void GetOrCreate_PlaceholdersOutsideTheTable_AreACustomLayoutOfTheGeometry()
    {
        using var fixture = new MasterFixture();

        SlideLayout layout = fixture.Layouts.GetOrCreate(fixture.Master, 9, [0x0D, 0x14, 0x15, 0, 0, 0, 0, 0]);

        Assert.AreEqual(SlideLayoutType.Custom, layout.LayoutType);
        AssertFrame(layout.Shapes.Shapes[2], 396, 2568, 4968, 1323);
        Assert.AreSame(layout, fixture.Layouts.GetOrCreate(fixture.Master, 9, [0x0D, 0x14, 0x15, 0, 0, 0, 0, 0]));
    }

    [TestMethod]
    public void GetOrCreate_MoreLayoutsThanTheLimit_Throws()
    {
        using var fixture = new MasterFixture(maxLayouts: 1);
        _ = fixture.Layouts.GetOrCreate(fixture.Master, 1, [0x0D, 0x0E]);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => fixture.Layouts.GetOrCreate(fixture.Master, 7, [0x0D]));

        Assert.Contains("MaxLayoutsPerMaster", exception.Message);
    }

    [TestMethod]
    public void DropInheritedFrame_FrameOfTheLayout_IsRemovedAndAnotherOneKept()
    {
        using var fixture = new MasterFixture();
        SlideLayout layout = fixture.Layouts.GetOrCreate(fixture.Master, 8, [0x0D, 0x13, 0x13]);
        Slide slide = fixture.Presentation.Slides.Add(layout);
        Shape left = slide.Shapes.Shapes.Single(static shape => shape.Placeholder is { Index: 1 });
        Shape right = slide.Shapes.Shapes.Single(static shape => shape.Placeholder is { Index: 2 });
        left.Transform = MasterFixture.Frame(396, 1150, 2436, 2741);
        right.Transform = MasterFixture.Frame(2916, 1150, 2448, 2741);

        Assert.IsTrue(LayoutSynthesis.DropInheritedFrame(left));
        Assert.IsFalse(LayoutSynthesis.DropInheritedFrame(right));

        Assert.IsNull(left.Transform);
        AssertFrame(left, 396, 1150, 2436, 2741);
        AssertFrame(right, 2916, 1150, 2448, 2741);
    }

    [TestMethod]
    public void CreateMarker_PositionAndSize_LinkTheSlidePlaceholder()
    {
        Assert.AreEqual(new Placeholder(PlaceholderType.Title), LayoutSynthesis.CreateMarker(0x0D, 0, 0, PageKind.Slide));
        Assert.AreEqual(new Placeholder(PlaceholderType.Body, 2, Size: PlaceholderSize.Half), LayoutSynthesis.CreateMarker(0x0E, 1, 2, PageKind.Slide));
        Assert.AreEqual(new Placeholder(PlaceholderType.Body, 1, PlaceholderOrientation.Vertical), LayoutSynthesis.CreateMarker(0x12, 0, 1, PageKind.Slide));
        Assert.AreEqual(new Placeholder(PlaceholderType.Object, Placeholder.NoLayoutCounterpart, Size: PlaceholderSize.Quarter), LayoutSynthesis.CreateMarker(0x13, 2, -1, PageKind.Slide));
        Assert.AreEqual(new Placeholder(PlaceholderType.Footer, 11, Size: PlaceholderSize.Quarter), LayoutSynthesis.CreateMarker(0x09, 2, -1, PageKind.Slide));
        Assert.AreEqual(new Placeholder(PlaceholderType.Footer, 3, Size: PlaceholderSize.Quarter), LayoutSynthesis.CreateMarker(0x09, 2, 3, PageKind.Master));
        Assert.IsNull(LayoutSynthesis.CreateMarker(0, 0, 0, PageKind.Slide));
        Assert.IsNull(LayoutSynthesis.CreateMarker(0x40, 0, 0, PageKind.Slide));
    }

    private static byte[] Padded(byte[] placeholders)
    {
        return [.. placeholders, .. new byte[8 - placeholders.Length]];
    }

    private static void AssertFrame(Shape shape, long x, long y, long width, long height)
    {
        ShapeFrame frame = shape.GetEffectiveFrame().Value;

        // SR-PPT-001: a master unit is 1587.5 EMU.
        Assert.AreEqual(new Rect2D(Units(x), Units(y), Units(width), Units(height)), frame.Bounds);
    }

    private static Length Units(long value)
    {
        return new Length(((value * 3175) + 1) / 2);
    }
}

/// <summary>A presentation of 10 x 7.5 inches with the master of the PowerPoint decks that the bounds were measured with.</summary>
internal sealed class MasterFixture : System.IDisposable
{
    public MasterFixture(int maxLayouts = 100, int maxMasters = 100)
    {
        Sink = new CollectingDiagnosticsSink();
        Reporter = new DiagnosticsReporter(Sink);
        Presentation = new Presentation();
        Master = new SlideMaster(Presentation) { Name = "Design" };
        _ = Presentation.PageIds.AssignNewId(Master);
        Presentation.Masters.AttachLast(Master);
        Add(new Placeholder(PlaceholderType.Title), Frame(396, 230, 4968, 835));
        Add(new Placeholder(PlaceholderType.Body, 1), Frame(396, 1150, 4968, 2741));
        Add(new Placeholder(PlaceholderType.DateTime, 2, Size: PlaceholderSize.Half), Frame(396, 4004, 1296, 230));
        Add(new Placeholder(PlaceholderType.Footer, 3, Size: PlaceholderSize.Quarter), Frame(1908, 4004, 1944, 230));
        Add(new Placeholder(PlaceholderType.SlideNumber, 4, Size: PlaceholderSize.Quarter), Frame(4068, 4004, 1296, 230));
        Layouts = new LayoutSynthesis(5760, 4320, maxLayouts, Reporter);
        Derived = new DerivedMasterFactory(Layouts, maxMasters, Reporter);
    }

    public CollectingDiagnosticsSink Sink { get; }

    public DiagnosticsReporter Reporter { get; }

    public Presentation Presentation { get; }

    public SlideMaster Master { get; }

    public LayoutSynthesis Layouts { get; }

    public DerivedMasterFactory Derived { get; }

    public static DeclaredTransform Frame(long x, long y, long width, long height)
    {
        return new DeclaredTransform(MasterUnits.ToPoint(x, y), new Size2D(MasterUnits.ToLength(width), MasterUnits.ToLength(height)), null, null, null);
    }

    public void Dispose()
    {
        Presentation.Dispose();
    }

    private void Add(Placeholder marker, DeclaredTransform frame)
    {
        Master.Shapes.Shapes.Add(new AutoShape { Placeholder = marker, DeclaredTransform = frame });
    }
}
