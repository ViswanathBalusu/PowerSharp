// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.History;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Slides;

/// <summary>Tests of adding placeholders to layouts and moving layouts between masters (T07.10.05). The kind mapping is that of spec 07 section 6.12.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-051")]
[Requirement("FR-DOM-052")]
public sealed class LayoutPlaceholderTests
{
    private static readonly Rect2D s_bounds = new(new Length(100000), new Length(200000), new Length(300000), new Length(400000));

    [TestMethod]
    [DataRow(PlaceholderKind.Content, "obj", PlaceholderOrientation.Horizontal)]
    [DataRow(PlaceholderKind.VerticalContent, "obj", PlaceholderOrientation.Vertical)]
    [DataRow(PlaceholderKind.Text, "body", PlaceholderOrientation.Horizontal)]
    [DataRow(PlaceholderKind.VerticalText, "body", PlaceholderOrientation.Vertical)]
    [DataRow(PlaceholderKind.Picture, "pic", PlaceholderOrientation.Horizontal)]
    [DataRow(PlaceholderKind.Chart, "chart", PlaceholderOrientation.Horizontal)]
    [DataRow(PlaceholderKind.Table, "tbl", PlaceholderOrientation.Horizontal)]
    [DataRow(PlaceholderKind.SmartArt, "dgm", PlaceholderOrientation.Horizontal)]
    [DataRow(PlaceholderKind.Media, "media", PlaceholderOrientation.Horizontal)]
    [DataRow(PlaceholderKind.OnlineImage, "clipArt", PlaceholderOrientation.Horizontal)]
    public void AddPlaceholder_MakesTheTypeAndOrientationOfTheKind(PlaceholderKind kind, string token, PlaceholderOrientation orientation)
    {
        using var presentation = Presentation.Create();
        SlideLayout layout = presentation.Masters[0].Layouts.Add(SlideLayoutType.Blank, "Custom content");

        // The date, footer and slide-number placeholders of the layout go away, so that the least index shows.
        layout.Shapes.Shapes.Clear();

        _ = layout.AddPlaceholder(kind, s_bounds);

        using Presentation loaded = MasterLifecycleTests.Reload(presentation);
        Assert.AreEqual(0, loaded.LoadReport.Repairs.Count);
        Shape shape = loaded.Masters[0].Layouts.FindByName("Custom content")!.Shapes.Shapes[^1];
        Placeholder marker = shape.Placeholder!.Value;
        Assert.AreEqual(token, marker.TypeToken);
        Assert.AreEqual(orientation, marker.Orientation);
        Assert.AreEqual(10u, marker.Index);
        Assert.IsFalse(marker.HasCustomPrompt);
        Assert.AreEqual(s_bounds.X, shape.Transform!.Offset!.Value.X);
        Assert.AreEqual(s_bounds.Height, shape.Transform!.Extent!.Value.Height);
    }

    [TestMethod]
    public void AddPlaceholder_NumbersAfterTheGreatestIndex_AndKeepsThePrompt_AsOneUndoStep()
    {
        using var presentation = Presentation.Create();
        SlideLayout layout = presentation.Masters[0].Layouts.Add(SlideLayoutType.Blank, "Prompts");
        Shape first = layout.AddPlaceholder(PlaceholderKind.Text, s_bounds);
        first.Placeholder = first.Placeholder!.Value with { Index = 41 };
        PresentationHistory history = SlideEditDeck.History(presentation);

        Shape second = layout.AddPlaceholder(PlaceholderKind.Picture, s_bounds, "Drop the logo here");

        Assert.AreEqual(42u, second.Placeholder!.Value.Index);
        Assert.IsTrue(second.Placeholder!.Value.HasCustomPrompt);
        Assert.HasCount(1, history.ChangeSets);
        using (Presentation loaded = MasterLifecycleTests.Reload(presentation))
        {
            var saved = (AutoShape)loaded.Masters[0].Layouts.FindByName("Prompts")!.Shapes.Shapes[^1];
            Assert.AreEqual("Drop the logo here", saved.TextBody!.GetPlainText());
        }

        _ = history.Undo();
        Assert.HasCount(4, layout.Shapes.Shapes);
        _ = history.Redo();
        Assert.AreSame(second, layout.Shapes.Shapes[^1]);
    }

    [TestMethod]
    public void AddPlaceholder_OfAnUnknownKind_Throws()
    {
        using var presentation = Presentation.Create();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => presentation.Layouts[0].AddPlaceholder((PlaceholderKind)99, s_bounds));
    }

    [TestMethod]
    public void MoveToMaster_AppendsTheLayout_AndItsSlidesInheritFromThere()
    {
        using var presentation = Presentation.Create();
        SlideMaster first = presentation.Masters[0];
        SlideMaster second = presentation.Masters.AddClone(first);
        second.Name = "Second";
        SlideLayout layout = first.Layouts[1];
        Slide slide = presentation.Slides.Add(layout);
        Shape title = second.Shapes.Shapes.Single(static shape => shape.Placeholder?.Type == PlaceholderType.Title);
        title.Transform = new DeclaredTransform(new Point2D(new Length(12345), new Length(54321)), title.Transform!.Extent, null, null, null);
        uint id = layout.Id;
        PresentationHistory history = SlideEditDeck.History(presentation);

        layout.MoveToMaster(second);
        layout.MoveToMaster(second);

        Assert.AreSame(second, layout.Master);
        Assert.AreSame(layout, second.Layouts[^1]);
        Assert.AreEqual(id, layout.Id);
        Assert.AreSame(layout, slide.Layout);
        Assert.AreEqual(12345, slide.Shapes.Shapes[0].GetEffectiveFrame().Value.Bounds.X.Emu);
        Assert.HasCount(1, history.ChangeSets);
        using (Presentation loaded = MasterLifecycleTests.Reload(presentation))
        {
            Assert.AreEqual(0, loaded.LoadReport.Repairs.Count);
            Assert.AreEqual("Second", loaded.Slides[0].Layout!.Master!.Name);
            Assert.HasCount(10, loaded.Masters[0].Layouts);
            Assert.HasCount(12, loaded.Masters[1].Layouts);
        }

        _ = history.Undo();
        Assert.AreSame(layout, first.Layouts[1]);
    }

    [TestMethod]
    public void MoveToMaster_RefusesForeignMastersAndTheLastLayout()
    {
        using var presentation = Presentation.Create();
        using var other = Presentation.Create();
        SlideMaster second = presentation.Masters.AddClone(presentation.Masters[0]);

        Assert.ThrowsExactly<ArgumentException>(() => presentation.Layouts[0].MoveToMaster(other.Masters[0]));

        while (second.Layouts.Count > 1)
        {
            second.Layouts[0].MoveToMaster(presentation.Masters[0]);
        }

        Assert.ThrowsExactly<InvalidOperationException>(() => second.Layouts[0].MoveToMaster(presentation.Masters[0]));
    }
}
