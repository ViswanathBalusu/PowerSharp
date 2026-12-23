// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Caching;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using PowerSharp.Text.Tests.Layout;

namespace PowerSharp.Text.Tests.Caching;

/// <summary>The counters of the text caches and clearing them (T12.14.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-414")]
public sealed class TextCacheMetricsTests
{
    /// <summary>Other tests use the same meter at the same time, so the caches have names of their own.</summary>
    [TestMethod]
    public void HitsAndMisses_AreReportedUnderTheNameOfTheCache()
    {
        const string Name = "text-cache-metrics-test";
        var counts = new Dictionary<string, long>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = static (instrument, listener) =>
        {
            if (instrument.Meter.Name == "PowerSharp")
            {
                listener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
        {
            foreach (KeyValuePair<string, object?> tag in tags)
            {
                if (tag.Key == PowerSharpTelemetry.TagNames.CacheName && Equals(tag.Value, Name))
                {
                    lock (counts)
                    {
                        counts[instrument.Name] = counts.GetValueOrDefault(instrument.Name) + value;
                    }
                }
            }
        });
        listener.Start();

        var cache = new ByteBoundedLru<int, string>(Name, 100);
        Assert.IsFalse(cache.TryGet(1, out _));
        _ = cache.Add(1, "one", 10);
        Assert.IsTrue(cache.TryGet(1, out _));
        Assert.IsTrue(cache.TryGet(1, out _));
        Assert.IsFalse(cache.TryGet(2, out _));
        Assert.IsTrue(cache.TryPeek(1, out _));
        cache.Clear();
        Assert.IsFalse(cache.TryGet(1, out _));

        Assert.AreEqual((2L, 3L), (cache.Hits, cache.Misses));
        Assert.HasCount(2, counts);
        Assert.AreEqual(2, counts[PowerSharpTelemetry.InstrumentNames.CacheHits]);
        Assert.AreEqual(3, counts[PowerSharpTelemetry.InstrumentNames.CacheMisses]);
    }

    /// <summary>Counting allocates nothing.</summary>
    [TestMethod]
    public void Counting_AllocatesNothing()
    {
        var metrics = new TextCacheMetrics("text-cache-metrics-allocation-test");
        metrics.AddHit();
        metrics.AddMiss();

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            metrics.AddHit();
            metrics.AddMiss();
        }

        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.AreEqual((1001L, 1001L), (metrics.Hits, metrics.Misses));
    }

    [TestMethod]
    public void ClearCaches_EmptiesFacesOutlinesAndShapedWords_AndTheResultStays()
    {
        using FontProvider fonts = LayoutTestFonts.Provider(LayoutTestFonts.Font("Latin", null, ("abc ", 500)));
        TextLayout first = LayOut();
        ReadAnOutline(fonts);
        Assert.IsGreaterThan(0, fonts.Faces.Count);
        Assert.IsGreaterThan(0, fonts.Outlines.Count);
        Assert.IsGreaterThan(0, fonts.Shaping.Count);

        fonts.ClearCaches();

        Assert.AreEqual((0, 0, 0), (fonts.Faces.Count, fonts.Outlines.Count, fonts.Shaping.Count));
        Assert.AreEqual(first.Lines[0], LayOut().Lines[0]);

        TextLayout LayOut()
        {
            return TextLayoutEngine.Layout(
                new TextLayoutInput { TextRectangle = new SizeF(100, 100), Box = LayoutTestFonts.NoInsets, Paragraphs = LayoutTestFonts.Paragraphs(null, "abc cab") },
                fonts);
        }
    }

    private static void ReadAnOutline(FontProvider fonts)
    {
        FontFace face = fonts.Resolve(new FontRequest("Latin")).Face!;
        Assert.IsTrue(face.TryGetGlyph('a', out ushort glyph));
        _ = face.GetOutline(glyph);
    }
}
