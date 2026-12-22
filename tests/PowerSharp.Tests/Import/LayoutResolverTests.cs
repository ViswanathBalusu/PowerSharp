// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Tests.Import.ImportDecks;

namespace PowerSharp.Tests.Import;

/// <summary>Tests of the choice of layouts for imported slides (T07.14.03, FR-DOM-281, FR-DOM-282, FR-DOM-053, FR-DOM-054).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-281")]
[Requirement("FR-DOM-282")]
public sealed class LayoutResolverTests
{
    [TestMethod]
    public void MatchDestination_TakesTheLayoutWithTheSameTypeAndName_OfTheFirstMaster()
    {
        using Presentation source = Branded();
        using var target = Presentation.Create();
        int layouts = target.Layouts.Count;

        ImportResult result = target.Importer.ImportSlides(source, [.. source.Slides], 0);

        SlideLayout expected = target.Masters[0].Layouts.FindByName("Title and Content")!;
        Assert.IsTrue(result.Slides.All(slide => slide.Layout == expected));
        Assert.HasCount(1, target.Masters);
        Assert.HasCount(layouts, target.Layouts);
        CollectionAssert.AreEqual(new[] { expected }, result.ReusedLayouts.ToArray());
        CollectionAssert.AreEqual(new[] { target.Masters[0] }, result.ReusedMasters.ToArray());
        Assert.IsEmpty(result.CopiedLayouts);
        Assert.IsEmpty(result.CopiedMasters);
    }

    [TestMethod]
    [DataRow("obj", "TITLE AND CONTENT", 2, DisplayName = "Type and name, whatever the case")]
    [DataRow("obj", "Unknown", 1, DisplayName = "The first with the type")]
    [DataRow("chart", "Blank", 3, DisplayName = "The name")]
    public void MatchDestination_PrefersTypeAndName_ThenType_ThenName(string type, string name, int expected)
    {
        using Presentation source = Create();
        SlideLayout layout = source.Slides[0].Layout!;
        layout.SetLayoutTypeFromToken(type);
        layout.Name = name;
        using Presentation target = Create();
        target.Slides.RemoveAt(2);
        SlideLayout[] candidates = [Layout(target, "title", "Other"), Layout(target, "obj", "First"), Layout(target, "obj", "Title and Content"), Layout(target, "blank", "Blank")];
        SlideMaster master = Second(target, candidates);

        ImportResult result = target.Importer.ImportSlides(source, [source.Slides[0]], 0, new CloneOptions { TargetMaster = master });

        Assert.AreSame(master.Layouts[expected], result.Slides[0].Layout);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void MatchDestination_WithoutAMatch_CopiesTheLayout_OrTakesTheFirst(bool allowed)
    {
        using Presentation source = Branded();
        SlideLayout layout = source.Slides[0].Layout!;
        layout.SetLayoutTypeFromToken("fourObj");
        layout.Name = "Brand only";
        using var target = Presentation.Create();
        SlideMaster master = target.Masters[0];
        int before = master.Layouts.Count;

        ImportResult result = target.Importer.ImportSlides(source, [.. source.Slides], 0, new CloneOptions { AllowCopyMissingLayout = allowed });

        Assert.HasCount(before + (allowed ? 1 : 0), master.Layouts);
        Assert.HasCount(1, target.Masters);
        SlideLayout used = result.Slides[0].Layout!;
        Assert.IsTrue(result.Slides.All(slide => slide.Layout == used));
        Assert.AreSame(allowed ? master.Layouts[^1] : master.Layouts[0], used);
        Assert.HasCount(allowed ? 1 : 0, result.CopiedLayouts);
        Assert.AreEqual(allowed ? "Brand only" : target.Layouts[0].Name, used.Name);
        using Presentation again = Reload(target);
        Assert.AreEqual(used.Name, again.Slides[0].Layout!.Name);
    }

    [TestMethod]
    public void KeepSourceFormatting_BringsTheMasterTheThemeAndTheUsedLayouts()
    {
        using Presentation source = Branded();
        source.Slides[2].Layout = source.Masters[0].Layouts.FindByName("Blank");
        using var target = Presentation.Create();
        ColorSpec own = target.Masters[0].Theme.Colors.Accent1;

        ImportResult result = target.Importer.ImportSlides(source, [.. source.Slides], 0, new CloneOptions { Layout = ImportLayoutPolicy.KeepSourceFormatting });

        Assert.HasCount(2, target.Masters);
        SlideMaster copy = result.CopiedMasters.Single();
        Assert.AreSame(target.Masters[1], copy);
        Assert.AreEqual(source.Masters[0].Theme.Colors.Accent1, copy.Theme.Colors.Accent1);
        Assert.AreEqual(own, target.Masters[0].Theme.Colors.Accent1);
        Assert.AreEqual("Title and Content|Blank", string.Join('|', copy.Layouts.Select(static layout => layout.Name)));
        Assert.HasCount(2, result.CopiedLayouts);
        Assert.IsEmpty(result.ReusedMasters);
        using Presentation again = Reload(target);
        Assert.AreEqual(copy.Theme.Colors.Accent1, again.Slides[0].Layout!.Master!.Theme.Colors.Accent1);
    }

    [TestMethod]
    public void KeepSourceFormatting_ReusesEqualMastersAndLayouts()
    {
        using Presentation built = Branded();
        using Presentation source = Reload(built);
        using var target = Presentation.Create();
        var keep = new CloneOptions { Layout = ImportLayoutPolicy.KeepSourceFormatting };
        SlideLayout first = target.Importer.ImportSlides(source, [source.Slides[0]], 0, keep).Slides[0].Layout!;

        ImportResult second = target.Importer.ImportSlides(source, [source.Slides[1]], 1, keep);
        using Presentation again = Reload(target);
        ImportResult third = again.Importer.ImportSlides(source, [source.Slides[2]], 2, keep);

        Assert.HasCount(2, target.Masters);
        Assert.AreSame(first, second.Slides[0].Layout);
        Assert.AreSame(first, second.ReusedLayouts.Single());
        Assert.IsEmpty(second.CopiedMasters);
        Assert.HasCount(2, again.Masters);
        Assert.IsEmpty(third.CopiedLayouts);
    }

    [TestMethod]
    public void UseLayout_TakesThatLayout_AndAPlaceholderWithoutACounterpart_KeepsItsPlace()
    {
        using Presentation source = Create();
        using var target = Presentation.Create();
        SlideLayout blank = target.Masters[0].Layouts.FindByName("Blank")!;
        ShapeFrame expected = source.Slides[1].Shapes.Shapes[0].GetEffectiveFrame().Value;

        ImportResult result = target.Importer.ImportSlides(source, [source.Slides[1]], 0, new CloneOptions { Layout = ImportLayoutPolicy.UseLayout(blank) });

        Slide slide = result.Slides[0];
        Assert.AreSame(blank, slide.Layout);
        Assert.AreEqual("Slide B", TitleOf(slide));
        Assert.AreEqual(expected, slide.Shapes.Shapes[0].GetEffectiveFrame().Value);
    }

    [TestMethod]
    [Requirement("FR-DOM-053")]
    [Requirement("FR-DOM-054")]
    public void LayoutsAndMasters_OfAnotherPresentation_AreCopiedByTheImporter()
    {
        using Presentation source = Branded();
        using var target = Presentation.Create();

        SlideLayout layout = target.Masters[0].Layouts.InsertClone(0, source.Layouts[1]);
        SlideMaster master = target.Masters.InsertClone(0, source.Masters[0]);

        Assert.AreSame(layout, target.Masters[1].Layouts[0]);
        Assert.HasCount(source.Masters[0].Layouts.Count, master.Layouts);
        Assert.AreEqual(source.Masters[0].Theme.Colors.Accent1, master.Theme.Colors.Accent1);
        source.Dispose();
        using Presentation again = Reload(target);
        Assert.HasCount(2, again.Masters);
    }

    [TestMethod]
    public void OptionsOfAnotherPresentation_AreRefused()
    {
        using Presentation source = Create();
        using Presentation target = Create();
        long version = target.Version;

        foreach (CloneOptions options in new[]
        {
            new CloneOptions { TargetMaster = source.Masters[0] },
            new CloneOptions { Layout = ImportLayoutPolicy.UseLayout(source.Layouts[0]) },
        })
        {
            Assert.ThrowsExactly<ArgumentException>(() => target.Importer.ImportSlides(source, [source.Slides[0]], 0, options));
        }

        Assert.AreEqual(version, target.Version);
        Assert.ThrowsExactly<ArgumentNullException>(() => ImportLayoutPolicy.UseLayout(null!));
    }

    private static Presentation Branded()
    {
        Presentation deck = Create();
        deck.Masters[0].Theme.Colors.Accent1 = ColorSpec.FromSrgb(new Rgb24(200, 10, 20));
        return deck;
    }

    private static SlideMaster Second(Presentation deck, SlideLayout[] layouts)
    {
        SlideMaster master = deck.Masters.AddClone(deck.Masters[0]);
        while (master.Layouts.Count > 0)
        {
            master.Layouts.DetachItem(master.Layouts[0]);
        }

        foreach (SlideLayout layout in layouts)
        {
            master.Layouts.AttachLast(layout);
        }

        return master;
    }

    private static SlideLayout Layout(Presentation deck, string type, string name)
    {
        var layout = new SlideLayout(deck) { Name = name };
        layout.SetLayoutTypeFromToken(type);
        _ = deck.PageIds.AssignNewId(layout);
        return layout;
    }
}
