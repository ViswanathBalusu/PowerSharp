// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Rendering.Tests.Scene.Suites;

/// <summary>
/// The pages of a deck do not depend on how they are built (T24.25.08, TR-SCN-017): in order or from the last to the first, on 1, 2, 4 or 8 threads, with and without
/// caches. The display lists, the metrics and the diagnostics are compared in their text forms.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-SCN-017")]
[Requirement("NFR-SCN-009")]
public sealed class DeterminismSuite
{
    // As many as there are threads at most, so that every thread has work.
    private const int Copies = 8;

    public static IEnumerable<object[]> Fixtures => FixtureCatalog.All.Select(static fixture => new object[] { fixture.Group, fixture.Name });

    [TestMethod]
    [DynamicData(nameof(Fixtures))]
    public void AFixture_IsTheSameHoweverItIsBuilt(string group, string name)
    {
        CatalogFixture fixture = FixtureCatalog.InGroup(group).Single(candidate => candidate.Name == name);
        using TestSceneEnvironment scene = SuiteRunner.NewEnvironment(fixture.Fixture);
        SlideBase[] sources = [.. Enumerable.Range(0, Copies).Select(_ => fixture.Build(scene))];

        AssertSame(scene, fixture.Options, sources, hasPageLinks: group == "links");
    }

    /// <summary>All fixtures without options of their own, but for the links, as one deck, whose pages share caches with pages of other kinds.</summary>
    [TestMethod]
    public void AllFixtures_InOneDeck_AreTheSameHoweverTheyAreBuilt()
    {
        CatalogFixture[] fixtures = [.. FixtureCatalog.All.Where(static fixture => fixture.Options is null && fixture.Group != "links")];
        using TestSceneEnvironment scene = SuiteRunner.NewEnvironment(fixtures.First(static fixture => fixture.HasFonts).Fixture);
        SlideBase[] sources = [.. fixtures.Select(fixture => fixture.Build(scene))];

        AssertSame(scene, null, sources);
    }

    private static void AssertSame(TestSceneEnvironment scene, RenderOptions? options, IReadOnlyList<SlideBase> sources, bool hasPageLinks = false)
    {
        // Several fixtures return the only layout or master, which is a page once.
        PageRef[] pages = [.. sources.Distinct().Select(source => GetPage(scene.Presentation, source))];
        int[] forward = [.. Enumerable.Range(0, pages.Length)];
        int[] reverse = [.. forward.Reverse()];

        string expected = BuildAll(forward, threads: 1, CacheSwitch.Disabled);

        // A link to a slide has the position of its page in the output, which the order of the pages changes.
        string expectedReverse = hasPageLinks ? BuildAll(reverse, threads: 1, CacheSwitch.Disabled) : expected;
        foreach (CacheSwitch caches in new[] { CacheSwitch.Enabled, CacheSwitch.Disabled })
        {
            foreach (int threads in new[] { 1, 2, 4, 8 })
            {
                Assert.AreEqual(expected, BuildAll(forward, threads, caches), $"{caches}, {threads}");
                Assert.AreEqual(expectedReverse, BuildAll(reverse, threads, caches), $"{caches}, reverse, {threads}");
            }
        }

        // One by one the output is the whole deck, whatever the order.
        string expectedAlone = BuildEach(forward, CacheSwitch.Disabled);
        Assert.AreEqual(expectedAlone, BuildEach(forward, CacheSwitch.Enabled));
        Assert.AreEqual(expectedAlone, BuildEach(reverse, CacheSwitch.Enabled));
        Assert.AreEqual(expectedAlone, BuildEach(reverse, CacheSwitch.Disabled));

        string BuildAll(int[] order, int threads, CacheSwitch caches)
        {
            return Build(order, caches, session => session.BuildPages([.. order.Select(index => pages[index])], threads, CancellationToken.None));
        }

        string BuildEach(int[] order, CacheSwitch caches)
        {
            return Build(order, caches, session => order.Select(index => session.BuildPage(pages[index])));
        }

        string Build(int[] order, CacheSwitch caches, Func<RenderSession, IEnumerable<ScenePage>> build)
        {
            // A sink of its own for each run: a session reports some things once.
            var sink = new RecordingDiagnosticsSink();
            RenderOptions own = (options ?? new RenderOptions()) with { Diagnostics = sink };
            using var session = RenderSession.Create(scene.Presentation, own, scene.Fonts, scene.Builder, caches);
            string[] texts = new string[pages.Length];
            int next = 0;
            foreach (ScenePage page in build(session))
            {
                texts[order[next++]] = TestSceneEnvironment.Text(page) + "\n" + MetricsSerializer.ToText(page.Metrics);
            }

            Assert.AreEqual(pages.Length, next);

            // Threads report in any order.
            return string.Join("\n==== page\n", texts) + "\n" + string.Join(' ', sink.Codes.Order(StringComparer.Ordinal));
        }
    }

    private static PageRef GetPage(Presentation presentation, SlideBase source)
    {
        return source switch
        {
            Slide slide => new PageRef(ScenePageKind.Slide, slide.Index, ElementRef.Of(slide)),
            SlideLayout layout => new PageRef(ScenePageKind.Layout, presentation.Layouts.ToList().IndexOf(layout), ElementRef.Of(layout)),
            _ => new PageRef(ScenePageKind.Master, presentation.Masters.ToList().IndexOf((SlideMaster)source), ElementRef.Of(source)),
        };
    }
}
