// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.History;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Slides;

/// <summary>Tests of copying layouts and masters within a presentation (T07.10.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-053")]
[Requirement("FR-DOM-054")]
public sealed class PageClonerTests
{
    [TestMethod]
    public void AddClone_OfALayout_CopiesItWithNewIds_AsOneUndoStep()
    {
        using var presentation = Presentation.Create();
        SlideMaster master = presentation.Masters[0];
        SlideLayout source = master.Layouts[1];
        PresentationHistory history = SlideEditDeck.History(presentation);
        int count = master.Layouts.Count;

        SlideLayout copy = master.Layouts.AddClone(source);

        Assert.AreSame(copy, master.Layouts[^1]);
        Assert.AreNotEqual(source.Id, copy.Id);
        Assert.AreNotEqual(source.CreationId, copy.CreationId);
        Assert.IsNotNull(copy.CreationId);
        Assert.AreEqual(Describe(source), Describe(copy));
        Assert.HasCount(1, history.ChangeSets);
        _ = history.Undo();
        Assert.HasCount(count, master.Layouts);
        _ = history.Redo();
        Assert.AreSame(copy, master.Layouts[^1]);
    }

    [TestMethod]
    public void InsertClone_IsIndependentOfItsSource()
    {
        using var presentation = Presentation.Create();
        SlideLayout source = presentation.Layouts[1];
        string before = Describe(source);

        SlideLayout copy = presentation.Masters[0].Layouts.InsertClone(0, source);
        ((AutoShape)copy.Shapes.Shapes[0]).TextBody!.SetText("Changed");
        copy.Shapes.Shapes.RemoveAt(1);
        copy.Name = "Copy";

        Assert.AreSame(copy, presentation.Layouts[0]);
        Assert.AreEqual(before, Describe(source));
    }

    [TestMethod]
    public void AddClone_OfALoadedLayout_KeepsBackgroundAndSettings_InTheSavedDeck()
    {
        using var presentation = Presentation.Create();
        SlideLayout layout = presentation.Layouts[1];
        layout.Background.Properties = new BackgroundProperties(Fill.Picture(presentation.Images.Add(s_png).Reference, new StretchMode(RelativeRect.None)));
        layout.Preserve = true;
        layout.ShowMasterShapes = false;
        layout.HeaderFooter = new HeaderFooterFlags(Header: false);
        layout.MatchingName = "match";
        using Presentation loaded = MasterLifecycleTests.Reload(presentation);

        SlideLayout copy = loaded.Layouts.AddClone(loaded.Layouts[1]);
        using Presentation saved = MasterLifecycleTests.Reload(loaded);

        Assert.AreEqual(0, saved.LoadReport.Repairs.Count);
        SlideLayout result = saved.Layouts[saved.Layouts.Count - 1];
        Assert.IsInstanceOfType<PictureFill>(result.Background.Properties!.Fill);
        Assert.IsTrue(result.Preserve);
        Assert.IsFalse(result.ShowMasterShapes);
        Assert.AreEqual(layout.HeaderFooter, result.HeaderFooter);
        Assert.AreEqual("match", result.MatchingName);
        Assert.AreEqual(Describe(saved.Layouts[1]), Describe(result));
        Assert.AreEqual(Describe(copy), Describe(result));
    }

    [TestMethod]
    public void AddClone_OfAMaster_CopiesLayoutsThemeAndTextStyles()
    {
        using var presentation = Presentation.Create();
        using Presentation loaded = MasterLifecycleTests.Reload(presentation);
        SlideMaster source = loaded.Masters[0];
        PresentationHistory history = SlideEditDeck.History(loaded);

        SlideMaster copy = loaded.Masters.AddClone(source);

        Assert.AreSame(copy, loaded.Masters[1]);
        Assert.AreNotSame(source.Theme, copy.Theme);
        Assert.HasCount(source.Layouts.Count, copy.Layouts);
        uint[] ids = [.. loaded.Masters.SelectMany(static master => master.Layouts.Select(static layout => layout.Id).Prepend(master.Id))];
        Assert.HasCount(ids.Length, ids.Distinct().ToArray());
        CollectionAssert.AreEqual(source.Layouts.Select(Describe).ToArray(), copy.Layouts.Select(Describe).ToArray());
        Assert.HasCount(1, history.ChangeSets);
        _ = loaded.Slides.Add(copy.Layouts[1]);
        using Presentation saved = MasterLifecycleTests.Reload(loaded);
        Assert.AreEqual(0, saved.LoadReport.Repairs.Count);
        Assert.HasCount(2, saved.Masters);
        Assert.AreEqual(Describe(saved.Masters[0]), Describe(saved.Masters[1]));
        Assert.AreEqual(saved.Masters[0].Theme.Name, saved.Masters[1].Theme.Name);
        Assert.AreEqual(saved.Masters[0].TitleStyle.GetLevel(0)?.DefaultRunProperties?.Size, saved.Masters[1].TitleStyle.GetLevel(0)?.DefaultRunProperties?.Size);
        Assert.AreSame(saved.Masters[1], saved.Slides[0].Layout!.Master);
    }

    [TestMethod]
    public void AddClone_OfAnotherPresentation_CopiesWithTheImporter()
    {
        using var presentation = Presentation.Create();
        using var other = Presentation.Create();

        SlideMaster master = presentation.Masters.AddClone(other.Masters[0]);
        SlideLayout layout = presentation.Masters[0].Layouts.AddClone(other.Layouts[0]);

        Assert.AreSame(presentation, master.HomePresentation);
        Assert.AreSame(presentation.Masters[0], layout.Master);
        Assert.HasCount(1, other.Masters);
    }

    private static readonly byte[] s_png =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, (byte)'I', (byte)'E', (byte)'N', (byte)'D', 0, 0, 0, 0,
    ];

    private static string Describe(SlideBase page)
    {
        return string.Join("; ", page.Shapes.Shapes.Select(static shape => string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{shape.Id}:{shape.Name}:{shape.Placeholder}:{shape.Transform?.Offset}:{(shape as AutoShape)?.TextBody?.GetPlainText()}")));
    }
}
