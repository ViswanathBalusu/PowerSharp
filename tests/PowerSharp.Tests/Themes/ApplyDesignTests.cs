// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.History;
using PowerSharp.Primitives;
using PowerSharp.Testing;
using PowerSharp.Tests.Import;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>Tests of <see cref="Presentation.ApplyDesign"/> (T08.06.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-163")]
public sealed class ApplyDesignTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Slides_AreReboundByTypeAndNameAndKeepTheirContent()
    {
        using Presentation deck = ImportDecks.Create();
        using Presentation template = Template("Brand");
        SlideMaster old = deck.Masters[0];
        string[] titles = ImportDecks.Titles(deck);

        deck.ApplyDesign(template);

        SlideMaster master = deck.Masters.Single();
        Assert.AreNotSame(old, master);
        Assert.AreEqual("Brand", master.Theme.Name);
        Assert.IsTrue(deck.Slides.All(slide => slide.Layout!.Master == master && slide.Layout.Name == "Title and Content"));
        CollectionAssert.AreEqual(titles, ImportDecks.Titles(deck));
        Assert.AreEqual(1, deck.Slides[0].Comments.Count);
        Assert.IsEmpty(deck.ValidateModel());
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void PreservedMasters_StayAndTheSlideSizeFollowsOnRequest()
    {
        using Presentation deck = ImportDecks.Create();
        using Presentation template = Template("Brand");
        template.SlideSize = SlideSize.FromPreset(SlideSizePreset.Screen4x3);
        SlideMaster old = deck.Masters[0];
        old.Preserve = true;
        SlideSize size = deck.SlideSize;

        deck.ApplyDesign(template);
        Assert.AreEqual(size, deck.SlideSize);
        Assert.HasCount(2, deck.Masters);
        Assert.IsTrue(deck.Masters.Contains(old));

        deck.ApplyDesign(template, new ApplyDesignOptions { UseTemplateSlideSize = true });
        Assert.AreEqual(template.SlideSize, deck.SlideSize);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Undo_GivesTheOldDesignBack()
    {
        using Presentation deck = ImportDecks.Create();
        using Presentation template = Template("Brand");
        _ = deck.EnableHistory(HistoryOptions.Default);
        SlideMaster old = deck.Masters[0];
        SlideLayout layout = deck.Slides[0].Layout!;

        deck.ApplyDesign(template);
        Assert.IsNotNull(deck.History!.Undo());

        Assert.AreSame(old, deck.Masters.Single());
        Assert.AreSame(layout, deck.Slides[0].Layout);
        _ = Assert.ThrowsExactly<ArgumentException>(() => deck.ApplyDesign(deck));
    }

    private static Presentation Template(string name)
    {
        var template = Presentation.Create();
        template.Masters[0].Theme.Name = name;
        return template;
    }
}
