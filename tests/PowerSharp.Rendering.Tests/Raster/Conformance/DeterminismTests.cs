// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Testing;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Conformance;

/// <summary>
/// A scene has the same pixels however often it is drawn, with which caches, on which thread and with which kernels (T25.13.03, RR-RAS-012). The comparison across platforms is that of
/// <see cref="ConformanceSceneTests"/> and <see cref="Reference.SimdEquivalenceTests"/> with committed files, on every Tier 1 leg.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Determinism)]
[Requirement("RR-RAS-012")]
public sealed class DeterminismTests
{
    private const int Dpi = 96;
    private const int Repeats = 5;
    private const int Threads = 4;

    private static readonly int[] s_widths = [0, 128, 256, 512];

    public static IEnumerable<string> Scenes => ConformanceScenes.All.Select(static scene => scene.Name).Append(SceneRenders.TypicalSlide);

    [TestMethod]
    [DynamicData(nameof(Scenes))]
    [Timeout(TestTimeouts.Slow)]
    public void Scene_DrawnAgain_IsTheSame(string name)
    {
        using var scenes = new SceneRenders([name]);

        // Without caches nothing is left of an earlier page.
        ManagedRasterBackend uncached = scenes.CreateBackend(hasCaches: false);
        using RenderedImage expected = scenes.Draw(uncached, name, Dpi);
        List<string> failures = [];

        ManagedRasterBackend reused = scenes.CreateBackend();
        for (int i = 0; i < Repeats; i++)
        {
            Check(scenes, reused, i == 0 ? "cold caches" : "warm caches, render " + (i + 1));
            Check(scenes, scenes.CreateBackend(), "a new backend, render " + (i + 1));
        }

        foreach (int width in s_widths)
        {
            using var forced = new SceneRenders([name], width);
            ManagedRasterBackend backend = forced.CreateBackend();
            Check(forced, backend, "forced width " + width);
            Check(forced, backend, "forced width " + width + ", warm caches");
        }

        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));

        void Check(SceneRenders source, ManagedRasterBackend backend, string what)
        {
            using RenderedImage actual = source.Draw(backend, name, Dpi);
            if (SceneRenders.Difference(expected, uncached, actual, backend) is { } difference)
            {
                failures.Add($"{name}, {what}: {difference}");
            }
        }
    }

    /// <summary>The gradient tables and the stroke outlines belong to a page, so a page that draws its scene twice finds them the second time.</summary>
    [TestMethod]
    [DynamicData(nameof(Scenes))]
    public void Scene_DrawnTwiceOnAPage_IsTheSameWithTheCachesOfThePage(string name)
    {
        using var scenes = new SceneRenders([name]);
        DisplayList scene = scenes.Pages[name];
        ManagedRasterBackend cold = scenes.CreateBackend(hasCaches: false);
        ManagedRasterBackend warm = scenes.CreateBackend();

        using RenderedImage once = scenes.Draw(cold, name, SceneRenders.OnWhite(scene, drawFirst: false), Dpi);
        using RenderedImage twice = scenes.Draw(warm, name, SceneRenders.OnWhite(scene, drawFirst: true), Dpi);

        Assert.IsNull(SceneRenders.Difference(once, cold, twice, warm));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Threads_DrawingDifferentPages_DrawWhatOneThreadDraws()
    {
        string[] names = [.. Scenes];
        using var scenes = new SceneRenders(names);
        ManagedRasterBackend single = scenes.CreateBackend(hasCaches: false);
        string[] expected = [.. names.Select(name => Hash(single, name))];

        // One backend for all threads. Each starts at another scene, so that at any time the pages are different ones and share the glyph masks.
        ManagedRasterBackend shared = scenes.CreateBackend();
        string[][] actual = [.. Enumerable.Range(0, Threads).Select(_ => new string[names.Length])];
        var errors = new Exception?[Threads];
        using var start = new Barrier(Threads);
        Thread[] threads =
        [
            .. Enumerable.Range(0, Threads).Select(thread => new Thread(() =>
            {
                try
                {
                    start.SignalAndWait();
                    for (int i = 0; i < names.Length; i++)
                    {
                        int page = (i + (thread * names.Length / Threads)) % names.Length;
                        actual[thread][page] = Hash(shared, names[page]);
                    }
                }
                catch (Exception exception)
                {
                    errors[thread] = exception;
                }
            })),
        ];
        Array.ForEach(threads, static thread => thread.Start());
        Array.ForEach(threads, static thread => thread.Join());

        Assert.IsEmpty(errors.OfType<Exception>(), string.Join(Environment.NewLine, errors.OfType<Exception>()));
        string[] failures = [.. from thread in Enumerable.Range(0, Threads) from page in Enumerable.Range(0, names.Length) where actual[thread][page] != expected[page] select $"thread {thread}: {names[page]}"];
        Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));

        string Hash(ManagedRasterBackend backend, string name)
        {
            using RenderedImage image = scenes.Draw(backend, name, 72);
            return SceneRenders.Hash(image);
        }
    }

    [TestMethod]
    public void Difference_NamesTheFirstPixelAndTheKernels()
    {
        string name = ConformanceScenes.All[0].Name;
        using var scenes = new SceneRenders([name], 0);
        using var others = new SceneRenders([name], 128);
        ManagedRasterBackend scalar = scenes.CreateBackend();
        ManagedRasterBackend vector = others.CreateBackend();
        using RenderedImage first = scenes.Draw(scalar, name, 72);
        using RenderedImage second = others.Draw(vector, name, 72);
        second.Pixels.GetRowSpan(3)[(7 * 4) + 1] ^= 1;

        string? difference = SceneRenders.Difference(first, scalar, second, vector);

        Assert.IsNotNull(difference);
        StringAssert.Contains(difference, "1 of ");
        StringAssert.Contains(difference, "first at (7, 3), scalar (forced 0) against vector128 (forced 128) kernels");
    }
}
