// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.History;
using PowerSharp.Primitives;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Slides;

/// <summary>Tests of adding, inserting, moving and finding layouts (T07.10.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-043")]
[Requirement("FR-DOM-049")]
[Requirement("FR-DOM-050")]
public sealed class LayoutCollectionTests
{
    private static IEnumerable<object[]> Types()
    {
        return Enum.GetValues<SlideLayoutType>().Where(static type => type != SlideLayoutType.Unknown).Select(static type => new object[] { type });
    }

    [TestMethod]
    [DynamicData(nameof(Types))]
    public void Add_MakesALayoutOfTheType_ThatSlidesCanUse(SlideLayoutType type)
    {
        using var presentation = Presentation.Create();
        SlideMaster master = presentation.Masters[0];

        SlideLayout layout = master.Layouts.Add(type, "Mine");

        Assert.AreSame(master, layout.Master);
        Assert.AreSame(layout, master.Layouts[^1]);
        Assert.AreEqual(type, layout.LayoutType);
        Assert.AreEqual("Mine", layout.Name);
        Assert.AreEqual(layout.Shapes.Shapes.Count, layout.Shapes.Shapes.Count(static shape => shape.Placeholder is not null));
        Assert.IsTrue(layout.Id >= 2147483648u && presentation.Layouts.Count(other => other.Id == layout.Id) == 1);
        _ = presentation.Slides.Add(layout);
        using Presentation loaded = MasterLifecycleTests.Reload(presentation);
        Assert.AreEqual(0, loaded.LoadReport.Repairs.Count);
        Assert.AreEqual(type, loaded.Slides[0].Layout!.LayoutType);
        Assert.AreEqual(layout.Shapes.Shapes.Count, loaded.Slides[0].Layout!.Shapes.Shapes.Count);
    }

    [TestMethod]
    public void Add_OnAnotherSlideSize_StretchesTheFrames()
    {
        using var wide = Presentation.Create();
        using var narrow = Presentation.Create();
        narrow.SlideSize = new SlideSize(new Length(6096000), new Length(6858000));

        PowerSharp.Primitives.Geometry.Point2D expected = wide.Masters[0].Layouts.Add(SlideLayoutType.Title, "A").Shapes.Shapes[0].Transform!.Offset!.Value;
        PowerSharp.Primitives.Geometry.Point2D actual = narrow.Masters[0].Layouts.Add(SlideLayoutType.Title, "A").Shapes.Shapes[0].Transform!.Offset!.Value;

        Assert.AreEqual(expected.X.Emu / 2, actual.X.Emu);
        Assert.AreEqual(expected.Y.Emu, actual.Y.Emu);
    }

    [TestMethod]
    public void Insert_AndMove_OrderTheLayouts_AsOneUndoStepEach()
    {
        using var presentation = Presentation.Create();
        LayoutCollection layouts = presentation.Masters[0].Layouts;
        PresentationHistory history = SlideEditDeck.History(presentation);
        int count = layouts.Count;

        SlideLayout inserted = layouts.Insert(1, SlideLayoutType.Table, "Inserted");
        layouts.Move(inserted, 3);

        Assert.AreSame(inserted, layouts[3]);
        Assert.HasCount(2, history.ChangeSets);
        using (Presentation loaded = MasterLifecycleTests.Reload(presentation))
        {
            CollectionAssert.AreEqual(presentation.Layouts.Select(static layout => layout.Name).ToArray(), loaded.Layouts.Select(static layout => layout.Name).ToArray());
        }

        _ = history.Undo();
        Assert.AreSame(inserted, layouts[1]);
        _ = history.Undo();
        Assert.AreEqual(count, layouts.Count);
        _ = history.Redo();
        Assert.AreSame(inserted, layouts[1]);
    }

    [TestMethod]
    public void Move_OfALoadedDeck_IsWritten()
    {
        using var presentation = Presentation.Create();
        using Presentation loaded = MasterLifecycleTests.Reload(presentation);
        LayoutCollection layouts = loaded.Masters[0].Layouts;
        SlideLayout first = layouts[0];

        layouts.Move(first, 2);
        using Presentation saved = MasterLifecycleTests.Reload(loaded);

        Assert.AreEqual(first.Name, saved.Masters[0].Layouts[2].Name);
    }

    [TestMethod]
    public void Move_AndInsert_RefuseWhatIsNotTheirs()
    {
        using var presentation = Presentation.Create();
        using var other = Presentation.Create();
        LayoutCollection layouts = presentation.Masters[0].Layouts;

        Assert.ThrowsExactly<ArgumentException>(() => layouts.Move(other.Layouts[0], 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => layouts.Move(layouts[0], layouts.Count));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => layouts.Insert(layouts.Count + 1, SlideLayoutType.Blank, "x"));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => layouts.Add(SlideLayoutType.Unknown, "x"));
        Assert.ThrowsExactly<ArgumentException>(() => presentation.Layouts.Add(other.Masters[0], SlideLayoutType.Blank, "x"));
    }

    [TestMethod]
    public void Find_ReturnsTheFirstMatch_AndPresentationLayoutsDelegate()
    {
        using var presentation = Presentation.Create();
        LayoutCollection layouts = presentation.Masters[0].Layouts;
        SlideLayout second = presentation.Layouts.Add(presentation.Masters[0], SlideLayoutType.Blank, "Ünïcode Name");

        Assert.AreSame(second, layouts[^1]);
        Assert.AreSame(second, layouts.FindByName("üNÏCODE name"));
        Assert.AreNotSame(second, layouts.FindByType(SlideLayoutType.Blank));
        Assert.IsNull(layouts.FindByName("none"));
        Assert.IsNull(layouts.FindByType(SlideLayoutType.Table));
    }
}
