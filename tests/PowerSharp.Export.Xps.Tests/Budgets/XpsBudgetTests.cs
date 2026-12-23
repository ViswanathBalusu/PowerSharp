// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;

namespace PowerSharp.Export.Xps.Tests.Budgets;

/// <summary>T28.13.02: the memory of a long export and concurrent exports of one presentation.</summary>
[TestClass]
[DoNotParallelize]
public sealed class XpsBudgetTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Requirement("NFR-XPS-002")]
    public void SaveAsXps_Of500Slides_StaysWithinTheMemoryBudget()
    {
        using Presentation deck = Deck(500);
        var options = new XpsExportOptions { Thumbnail = null };

        // The first export builds what the loaded model materializes on demand, which is not the exporter's.
        using (var warm = new MemoryStream())
        {
            _ = deck.SaveAsXps(Stream.Null, options);
        }

        long loaded = GC.GetTotalMemory(forceFullCollection: true);
        var memory = new Sampler();
        _ = deck.SaveAsXps(Stream.Null, options with { Runtime = new ExportRuntimeOptions { Progress = memory } });

        long peak = memory.Peak - loaded;
        long perPage = (memory.At450 - memory.At50) / 400;
        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Peak {peak / 1024} KB above the loaded deck, {perPage} bytes kept per page."));
        Assert.IsLessThan(64L * 1024 * 1024, peak);
        Assert.IsLessThan(2048L, perPage);
    }

    [TestMethod]
    [Requirement("NFR-XPS-005")]
    public async Task SaveAsXps_Concurrently_GivesTheBytesOfASequentialExport()
    {
        using Presentation deck = Deck(20);
        string expected = Export(deck);

        string[] concurrent = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => Export(deck))));

        CollectionAssert.AreEqual(Enumerable.Repeat(expected, 4).ToArray(), concurrent);
    }

    private static string Export(Presentation deck)
    {
        using var output = new MemoryStream();
        _ = deck.SaveAsXps(output);
        return Convert.ToHexString(SHA256.HashData(output.ToArray()));
    }

    private static Presentation Deck(int slides)
    {
        var deck = Presentation.Create();
        var box = new Rect2D(Length.FromPoints(40), Length.FromPoints(40), Length.FromPoints(400), Length.FromPoints(60));
        for (int number = 1; number <= slides; number++)
        {
            Slide slide = deck.Slides.Add(deck.Layouts[^1]);
            _ = slide.Shapes.Shapes.AddTextBox(box, "Page " + number.ToString(CultureInfo.InvariantCulture) + " of the budget deck");
        }

        return deck;
    }

    private sealed class Sampler : IProgress<ExportProgress>
    {
        public long Peak { get; private set; }

        public long At50 { get; private set; }

        public long At450 { get; private set; }

        public void Report(ExportProgress value)
        {
            if (value.PagesDone % 50 != 0)
            {
                return;
            }

            long now = GC.GetTotalMemory(forceFullCollection: true);
            Peak = Math.Max(Peak, now);
            At50 = value.PagesDone == 50 ? now : At50;
            At450 = value.PagesDone == 450 ? now : At450;
        }
    }
}
