// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Session;

/// <summary>Hidden slides in multi-page output (T07.22.04, RR-DOM-004).</summary>
[TestClass]
public sealed class PageSelectionTests
{
    [TestMethod]
    [DataRow(false, "1:5|3:7")]
    [DataRow(true, "0:4|1:5|2:6|3:7")]
    public void HiddenSlides_AreSkippedUnlessIncluded_AndStillCount(bool include, string expected)
    {
        using var scene = new TestSceneEnvironment(slides: 4);
        scene.Presentation.FirstSlideNumber = 4;
        scene.Presentation.Slides[0].Hidden = true;
        scene.Presentation.Slides[2].Hidden = true;
        using RenderSession session = scene.NewSession(new RenderOptions { IncludeHiddenSlides = include });

        IReadOnlyList<PageRef> pages = session.GetPages(PageSelection.AllSlides);

        Assert.AreEqual(expected, string.Join('|', pages.Select(page => $"{page.Index}:{session.BuildPage(page).DisplayList.Info.Label}")));
    }

    [TestMethod]
    public void HiddenSlide_NamedByASelection_IsStillSkipped()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        scene.Presentation.Slides[1].Hidden = true;
        using RenderSession session = scene.NewSession();

        Assert.IsEmpty(session.GetPages(PageSelection.Slides(1)));
    }
}
