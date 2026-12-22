// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Threading;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.EntryPoints;

/// <summary>The pages of an export (T24.20.04, FR-SCN-493).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ExportPageSourceTests
{
    [TestMethod]
    [Requirement("FR-SCN-493")]
    [DataRow(1)]
    [DataRow(4)]
    public void Pages_HaveTheOrderAndTheLayoutOfTheExport(int degree)
    {
        using var scene = new TestSceneEnvironment(slides: 5);
        using var source = new ExportPageSource(scene.Presentation, new RenderOptions { PageLayout = new HandoutPageLayout() }, new NotesPageLayout());

        IReadOnlyList<PageRef> pages = source.GetPages(ExportPageSelection.Parse("5,1-3"));
        ScenePage[] built = [.. source.Build(pages, degree, CancellationToken.None)];

        Assert.AreEqual("4 0 1 2", string.Join(' ', built.Select(static page => page.Page.Index)));
        Assert.IsTrue(built.All(static page => page.Page.Kind == ScenePageKind.NotesPage));
    }

    [TestMethod]
    [Requirement("FR-SCN-493")]
    public void HiddenSlides_AreThoseThatTheOptionsOrTheSelectionInclude()
    {
        using var scene = new TestSceneEnvironment(slides: 3);
        scene.Presentation.Slides[1].Hidden = true;
        using var visible = new ExportPageSource(scene.Presentation, new RenderOptions(), SlidePageLayout.Default);
        using var all = new ExportPageSource(scene.Presentation, new RenderOptions { IncludeHiddenSlides = true }, SlidePageLayout.Default);

        Assert.HasCount(2, visible.GetPages(ExportPageSelection.All));
        Assert.HasCount(3, visible.GetPages(ExportPageSelection.All with { IncludeHidden = true }));
        Assert.HasCount(3, all.GetPages(ExportPageSelection.All));
    }

    /// <summary>All pages come from one session, which ends with the source.</summary>
    [TestMethod]
    [Requirement("FR-SCN-493")]
    public void AnExport_HasOneSession()
    {
        using var scene = new TestSceneEnvironment(slides: 2);
        RenderSession session;
        using (var source = new ExportPageSource(scene.Presentation, new RenderOptions(), SlidePageLayout.Default))
        {
            session = source.Session;
            Assert.HasCount(2, source.Build(source.GetPages(ExportPageSelection.All), 2, CancellationToken.None).ToArray());
            Assert.AreSame(session, source.Session);
        }

        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => session.GetPages(PageSelection.AllSlides));
    }
}
