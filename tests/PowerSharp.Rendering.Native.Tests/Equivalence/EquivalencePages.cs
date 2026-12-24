// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Testing.Parity;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Tests.Fakes;
using PowerSharp.Rendering.Native.Tests.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Suites;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Rendering.Native.Tests.Equivalence;

/// <summary>The pages of the equivalence tests (T26.17.06): every conformance scene and 20 pages of the parity corpus.</summary>
internal static class EquivalencePages
{
    /// <summary>The pages of the parity corpus that are compared.</summary>
    public const int CorpusPages = 20;

    // Steps of fewer pixels than about half a million stay on one thread, so smaller pages would not test the threads.
    private const float LargeSide = 1500f;

    /// <summary>Draws a scene with the core alone; a page that falls back to the managed rasterizer fails.</summary>
    /// <param name="info">The scene.</param>
    /// <param name="threads">The threads of the core.</param>
    /// <param name="large">Whether the longer side has at least 1,500 pixels; otherwise the page is drawn at 96 DPI.</param>
    /// <returns>The premultiplied pixels.</returns>
    public static byte[] Draw(ConformanceSceneInfo info, int threads, bool large = false)
    {
        ConformanceScene scene = ConformanceScenes.Load(info.Name);
        using var blobs = new BlobStore();
        foreach (ReadOnlyMemory<byte> asset in scene.Assets.Values)
        {
            _ = blobs.Add(asset.Span);
        }

        var images = new ImageMaterializer(new ImageMaterializerOptions { Blobs = blobs, Rasterizer = new ManagedRasterBackend(), PlaceholderForUndecodable = false });
        return Draw(info.Name, scene.List, new RasterBackendOptions { ImageMaterializer = images }, threads, large);
    }

    /// <summary>Draws a page with the core alone.</summary>
    /// <param name="name">The name for messages.</param>
    /// <param name="page">The page.</param>
    /// <param name="options">The options of the raster backends.</param>
    /// <param name="threads">The threads of the core.</param>
    /// <param name="large">Whether the longer side has at least 1,500 pixels; otherwise the page is drawn at 96 DPI.</param>
    /// <returns>The premultiplied pixels.</returns>
    public static byte[] Draw(string name, DisplayList page, RasterBackendOptions options, int threads, bool large = false)
    {
        var api = new RecordingNativeApi(NativeBuild.ApiOrInconclusive());
        var sink = new CollectingDiagnosticsSink();
        var backend = new NativeRasterBackend(new NativeRasterResources(api), options, new NativeBackendOptions(NativeMode.Prefer, MaxThreads: threads));

        float scale = ParityScales.BaseDpi / 72f;
        if (large)
        {
            scale = MathF.Max(scale, LargeSide / MathF.Max(page.PageSize.Width, page.PageSize.Height));
        }

        byte[] pixels = EngineDrawing.Draw(page, backend, sink, scale);

        Assert.HasCount(1, api.Renders, $"{name}: {string.Join(' ', sink.Diagnostics.Select(static diagnostic => diagnostic.Message))}");
        Assert.AreEqual(PsStatus.Ok, api.Renders[0].Status, $"{name}: {api.Renders[0].Error}");
        return pixels;
    }

    /// <summary>Lists 20 pages, evenly spread over the parity corpus. The test is inconclusive when the corpus cache does not have the decks.</summary>
    /// <returns>The names and the pages.</returns>
    public static IReadOnlyList<(string Name, DisplayList Page)> CorpusOrInconclusive()
    {
        IReadOnlyList<ParityPage> all = ParityCorpus.Pages(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory));
        ParityPage[] chosen = [.. Enumerable.Range(0, CorpusPages).Select(index => all[index * all.Count / CorpusPages])];
        List<(string, DisplayList)> pages = [];
        foreach (IGrouping<string, ParityPage> group in chosen.GroupBy(static page => page.Tag))
        {
            CorpusFile? file = CorpusApi.Query(group.Key).FirstOrDefault(static file => file.IsCached);
            if (file is null)
            {
                Assert.Inconclusive($"The corpus cache has no file with the tag {group.Key}; fetch it from the corpus store.");
            }

            using var deck = Presentation.Load(file!.ReadAllBytes());
            foreach (ParityPage page in group)
            {
                pages.Add((string.Create(CultureInfo.InvariantCulture, $"{page.Tag} {page.Slide}"), deck.Slides[page.Slide - 1].BuildDisplayList()));
            }
        }

        return pages;
    }

    /// <summary>Tells where two drawings differ.</summary>
    /// <param name="expected">The first drawing.</param>
    /// <param name="actual">The other one.</param>
    /// <returns>The first byte that differs; <see langword="null"/> when they are equal.</returns>
    public static string? Difference(byte[] expected, byte[] actual)
    {
        int same = expected.AsSpan().CommonPrefixLength(actual);
        return same == expected.Length && same == actual.Length
            ? null
            : string.Create(CultureInfo.InvariantCulture, $"byte {same} of {expected.Length} differs");
    }
}
