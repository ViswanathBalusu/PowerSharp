// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Session;

/// <summary>Pages built in parallel (FR-SCN-470, FR-SCN-471, FR-SCN-472, T24.19.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ParallelBuildTests
{
    private const int Slides = 12;

    [TestMethod]
    [Requirement("FR-SCN-470")]
    [DataRow(2)]
    [DataRow(4)]
    public void PagesComeInPageOrder_WithNoMoreBuildsAtATimeThanTheDegree(int degree)
    {
        var builder = new SlowBuilder();
        using TestSceneEnvironment scene = Deck(builder);
        using RenderSession session = scene.NewSession(new RenderOptions { MaxDegreeOfParallelism = degree });

        List<int> order = [.. session.BuildPages(PageSelection.AllSlides).Select(static page => page.Page.Index)];

        CollectionAssert.AreEqual(Enumerable.Range(0, Slides).ToList(), order);
        Assert.IsLessThanOrEqualTo(degree, builder.Most);
        Assert.HasCount(Slides, builder.Built);
    }

    [TestMethod]
    [Requirement("FR-SCN-471")]
    public void DegreeOne_BuildsOnTheCallingThread_AsThePagesAreTaken()
    {
        var builder = new SlowBuilder();
        using TestSceneEnvironment scene = Deck(builder);
        using RenderSession session = scene.NewSession(new RenderOptions { MaxDegreeOfParallelism = 1 });

        _ = session.BuildPages(PageSelection.AllSlides).First();

        CollectionAssert.AreEqual(new[] { Environment.CurrentManagedThreadId }, builder.Built.ToArray());
    }

    [TestMethod]
    [Requirement("FR-SCN-472")]
    public void ParallelPages_AreTheSameAsSequentialOnes()
    {
        using TestSceneEnvironment scene = Deck(builder: null);
        using RenderSession parallel = scene.NewSession(new RenderOptions { MaxDegreeOfParallelism = 8 });
        using RenderSession sequential = scene.NewSession(new RenderOptions { MaxDegreeOfParallelism = 1 });

        string[] together = [.. parallel.BuildPages(PageSelection.AllSlides).Select(TestSceneEnvironment.Text)];
        string[] oneByOne = [.. sequential.BuildPages(PageSelection.AllSlides).Select(TestSceneEnvironment.Text)];

        CollectionAssert.AreEqual(oneByOne, together);
    }

    private static TestSceneEnvironment Deck(ISceneBuilder? builder)
    {
        var scene = new TestSceneEnvironment(slides: Slides) { Builder = builder };
        for (int i = 0; i < Slides; i++)
        {
            _ = TestSceneEnvironment.AddBox(scene.Presentation.Slides[i].Shapes.Shapes, "box", x: i * 10);
        }

        return scene;
    }

    // Delays that differ from page to page, so later pages are often done first.
    private sealed class SlowBuilder : ISceneBuilder
    {
        private int _now;
        private int _most;

        public int Most => _most;

        public ConcurrentQueue<int> Built { get; } = new();

        public ScenePage Build(PageBuildRequest request, CancellationToken ct)
        {
            int now = Interlocked.Increment(ref _now);
            int most;
            while (now > (most = _most))
            {
                _ = Interlocked.CompareExchange(ref _most, now, most);
            }

            Built.Enqueue(Environment.CurrentManagedThreadId);
            Thread.Sleep(request.Page.Index * 7 % 5 * 4);
            ScenePage page = SceneBuilder.Instance.Build(request, ct);
            _ = Interlocked.Decrement(ref _now);
            return page;
        }
    }
}
