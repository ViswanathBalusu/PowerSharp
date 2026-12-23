// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Threading;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Session;

/// <summary>Pages built one at a time on the thread of the caller (FR-SCN-471, T24.19.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-471")]
public sealed class SequentialBuildTests
{
    private const int Slides = 5;

    [TestMethod]
    public void DegreeOne_BuildsEveryPageOnTheCallersThread_WhenMoveNextReachesIt()
    {
        AssertSequential(new RenderOptions { MaxDegreeOfParallelism = 1 });
    }

    // The switch stands for browser-wasm: ParallelismPolicy takes the same path for both.
    [TestMethod]
    [DoNotParallelize] // The switch is one of the process.
    public void WithoutThreads_EveryDegreeBuildsOnTheCallersThread()
    {
        AppContext.SetSwitch(ParallelismPolicy.ForceSequentialSwitchName, true);
        try
        {
            AssertSequential(new RenderOptions());
            AssertSequential(new RenderOptions { MaxDegreeOfParallelism = 8 });
        }
        finally
        {
            AppContext.SetSwitch(ParallelismPolicy.ForceSequentialSwitchName, false);
        }
    }

    [TestMethod]
    public void OnePage_NeedsNoOtherThread()
    {
        var builder = new RecordingBuilder();
        using var scene = new TestSceneEnvironment(Slides) { Builder = builder };
        using RenderSession session = scene.NewSession(new RenderOptions { MaxDegreeOfParallelism = 8 });

        Assert.HasCount(1, session.BuildPages(PageSelection.Slides(2)).ToList());

        CollectionAssert.AreEqual(new[] { (2, Environment.CurrentManagedThreadId) }, builder.Built);
    }

    [TestMethod]
    public void PagesThatAreNotTaken_AreNotBuilt()
    {
        var builder = new RecordingBuilder();
        using var scene = new TestSceneEnvironment(Slides) { Builder = builder };
        using RenderSession session = scene.NewSession(new RenderOptions { MaxDegreeOfParallelism = 1 });

        Assert.HasCount(2, session.BuildPages(PageSelection.AllSlides).Take(2).ToList());

        Assert.HasCount(2, builder.Built);
    }

    private static void AssertSequential(RenderOptions options)
    {
        var builder = new RecordingBuilder();
        using var scene = new TestSceneEnvironment(Slides) { Builder = builder };
        using RenderSession session = scene.NewSession(options);

        // A thread of its own is not one of the thread pool, so a build there cannot run on this thread by chance.
        Exception? failure = null;
        var caller = new Thread(() =>
        {
            try
            {
                using IEnumerator<ScenePage> pages = session.BuildPages(PageSelection.AllSlides).GetEnumerator();
                Assert.IsEmpty(builder.Built, "Nothing is built before the first page is asked for.");
                for (int i = 0; i < Slides; i++)
                {
                    Assert.IsTrue(pages.MoveNext());
                    Assert.AreEqual(i, pages.Current.Page.Index);
                    Assert.HasCount(i + 1, builder.Built);
                    Assert.AreEqual((i, Environment.CurrentManagedThreadId), builder.Built[i]);
                }

                Assert.IsFalse(pages.MoveNext());
                Assert.HasCount(Slides, builder.Built);
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        caller.Start();
        caller.Join();
        if (failure is not null)
        {
            throw new AssertFailedException(failure.Message, failure);
        }
    }

    private sealed class RecordingBuilder : ISceneBuilder
    {
        private readonly Lock _gate = new();
        private readonly List<(int Page, int Thread)> _built = [];

        public List<(int Page, int Thread)> Built
        {
            get
            {
                lock (_gate)
                {
                    return [.. _built];
                }
            }
        }

        public ScenePage Build(PageBuildRequest request, CancellationToken ct)
        {
            lock (_gate)
            {
                _built.Add((request.Page.Index, Environment.CurrentManagedThreadId));
            }

            return SceneBuilder.Instance.Build(request, ct);
        }
    }
}
