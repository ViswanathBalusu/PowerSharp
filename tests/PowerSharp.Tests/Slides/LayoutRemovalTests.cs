// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Tests.Slides;

/// <summary>Removing layouts and masters (T07.10.03, FR-DOM-044 to FR-DOM-047). The default template has one master.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-044")]
[Requirement("FR-DOM-045")]
[Requirement("FR-DOM-046")]
[Requirement("FR-DOM-047")]
public sealed class LayoutRemovalTests
{
    [TestMethod]
    public void Remove_ALayoutThatSlidesUse_ThrowsWithoutReassignTo()
    {
        using var presentation = Presentation.Create();
        SlideLayout used = presentation.Layouts[0];
        _ = presentation.Slides.Add(used);
        LayoutCollection layouts = presentation.Masters[0].Layouts;
        int count = layouts.Count;

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => layouts.Remove(used));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => layouts.RemoveAt(0));

        Assert.AreEqual(count, layouts.Count);
    }

    [TestMethod]
    public void Remove_WithReassignTo_BindsTheSlidesToIt()
    {
        using var presentation = Presentation.Create();
        LayoutCollection layouts = presentation.Masters[0].Layouts;
        SlideLayout used = layouts[0];
        SlideLayout other = layouts[1];
        Slide slide = presentation.Slides.Add(used);
        int count = layouts.Count;

        _ = Assert.ThrowsExactly<ArgumentException>(() => layouts.Remove(used, used));
        layouts.Remove(used, other);

        Assert.AreSame(other, slide.Layout);
        Assert.AreEqual(count - 1, layouts.Count);
        Assert.IsFalse(layouts.Contains(used));
    }

    [TestMethod]
    public void Remove_TheLastLayoutOrMaster_Throws()
    {
        using var presentation = Presentation.Create();
        LayoutCollection layouts = presentation.Masters[0].Layouts;
        while (layouts.Count > 1)
        {
            layouts.RemoveAt(layouts.Count - 1);
        }

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => layouts.RemoveAt(0));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => presentation.Masters.RemoveAt(0));
        Assert.AreEqual(0, layouts.RemoveUnused());
        Assert.AreEqual(0, presentation.Masters.RemoveUnused(ignorePreserve: true));
    }

    [TestMethod]
    public void RemoveUnused_KeepsUsedAndPreservedLayouts_AndReturnsTheCount()
    {
        using var presentation = Presentation.Create();
        LayoutCollection layouts = presentation.Masters[0].Layouts;
        SlideLayout used = layouts[1];
        SlideLayout kept = layouts[2];
        _ = presentation.Slides.Add(used);
        foreach (SlideLayout layout in layouts)
        {
            layout.Preserve = false;
        }

        kept.Preserve = true;
        int count = layouts.Count;

        Assert.AreEqual(count - 2, layouts.RemoveUnused());

        CollectionAssert.AreEqual(new[] { used, kept }, layouts.ToArray());
    }

    [TestMethod]
    public void RemoveUnused_WhenNoLayoutIsUsed_KeepsTheFirst()
    {
        using var presentation = Presentation.Create();
        LayoutCollection layouts = presentation.Masters[0].Layouts;
        foreach (SlideLayout layout in layouts)
        {
            layout.Preserve = false;
        }

        SlideLayout first = layouts[0];
        int count = layouts.Count;

        Assert.AreEqual(count - 1, layouts.RemoveUnused());

        Assert.AreSame(first, layouts.Single());
    }

    [TestMethod]
    public void RemoveUnusedMasters_HonoursPreserve()
    {
        using var presentation = Presentation.Create();
        SlideMaster first = presentation.Masters[0];
        _ = presentation.Slides.Add(first.Layouts[0]);
        SlideMaster copy = presentation.Masters.AddClone(first);
        first.Preserve = false;
        copy.Preserve = true;

        Assert.AreEqual(0, presentation.Masters.RemoveUnused());
        Assert.AreEqual(1, presentation.Masters.RemoveUnused(ignorePreserve: true));

        Assert.AreSame(first, presentation.Masters.Single());
    }

    [TestMethod]
    public void RemoveMaster_ReassignsByType_ThenByName()
    {
        using var presentation = Presentation.Create();
        SlideMaster first = presentation.Masters[0];
        SlideMaster second = presentation.Masters.AddClone(first);
        SlideLayout byType = first.Layouts.FindByType(SlideLayoutType.SectionHeader)!;
        SlideLayout custom = first.Layouts.Add(SlideLayoutType.Blank, "Agenda");
        custom.LayoutType = SlideLayoutType.Custom;
        SlideLayout target = second.Layouts.Add(SlideLayoutType.Blank, "agenda");
        target.LayoutType = SlideLayoutType.Custom;
        Slide one = presentation.Slides.Add(byType);
        Slide two = presentation.Slides.Add(custom);
        int layouts = presentation.Layouts.Count;
        int removed = first.Layouts.Count;

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => presentation.Masters.Remove(first));
        presentation.Masters.Remove(first, second);

        Assert.AreSame(second.Layouts.FindByType(SlideLayoutType.SectionHeader), one.Layout);
        Assert.AreSame(target, two.Layout);
        Assert.AreSame(second, presentation.Masters.Single());
        Assert.AreEqual(layouts - removed, presentation.Layouts.Count);
        using var loaded = Presentation.Load(MasterLifecycleTests.Save(presentation));
        Assert.HasCount(1, loaded.Masters);
        Assert.HasCount(2, loaded.Slides);
        Assert.IsEmpty(loaded.ValidateModel());
    }
}
