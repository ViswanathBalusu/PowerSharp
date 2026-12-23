// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations.Media;
using PowerSharp.AgentInterface.Operations.Objects;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Media;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.Media;
using static PowerSharp.Tests.Agent.Lint.Media.MediaLintDecks;

namespace PowerSharp.Tests.Agent.Lint.Media;

/// <summary>T15.19.04: PSL1506 to PSL1510 with their suggested operations.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-450")]
public sealed class ObjectRulesTests
{
    [TestMethod]
    public void Psl1506_AControl_IsDeleted()
    {
        using Presentation presentation = Control(present: true);

        LintFinding finding = Findings(presentation, "PSL1506").Single();

        Assert.EndsWith("/control:1", finding.Ref.ToString());
        Assert.IsInstanceOfType<DeleteElementOperation>(finding.SuggestedOps.Single());
    }

    [TestMethod]
    public void Psl1507_AnObjectWithoutAPreview_IsShownAsIcon()
    {
        using Presentation presentation = Ole(asIcon: false);

        Assert.IsInstanceOfType<SetOleDisplayOperation>(Findings(presentation, "PSL1507").Single().SuggestedOps.Single());
        using Presentation icon = Ole(asIcon: true);
        Assert.IsEmpty(Findings(icon, "PSL1507"));
    }

    [TestMethod]
    public void Psl1508_AZoomToAHiddenSlide_GetsAnotherTarget()
    {
        using Presentation presentation = Zoom(hidden: true);

        Assert.IsInstanceOfType<SetZoomTargetOperation>(Findings(presentation, "PSL1508").Single().SuggestedOps.Single());
        using Presentation visible = Zoom(hidden: false);
        Assert.IsEmpty(Findings(visible, "PSL1508"));
    }

    [TestMethod]
    public void Psl1509_AModelWithoutAPoster()
    {
        Verify("PSL1509", static () => ModelDeck(withPoster: false), static () => ModelDeck(withPoster: true), fixes: false);
    }

    [TestMethod]
    public void Psl1510_ATrimBelowOneSecond_IsTakenBack()
    {
        using Presentation presentation = MediaOps.Deck();
        MediaOps.Sound(presentation).Trim = new MediaTrim(TimeSpan.FromMilliseconds(500), TimeSpan.Zero);

        LintFinding finding = Findings(presentation, "PSL1510").Single();

        Assert.IsInstanceOfType<SetMediaTrimOperation>(finding.SuggestedOps.Single());
    }

    [TestMethod]
    public void Psl1510_ABookmarkBeforeTheStart_IsRemoved()
    {
        using Presentation presentation = Film(static film =>
        {
            _ = film.AddBookmark("early", TimeSpan.FromSeconds(1));
            _ = film.AddBookmark("late", TimeSpan.FromSeconds(9));
            film.Trim = new MediaTrim(TimeSpan.FromSeconds(5), TimeSpan.Zero);
        });

        var operation = (SetMediaBookmarksOperation)Findings(presentation, "PSL1510").Single().SuggestedOps.Single();

        Assert.AreEqual("late", operation.Bookmarks.Single().Name);
    }
}
