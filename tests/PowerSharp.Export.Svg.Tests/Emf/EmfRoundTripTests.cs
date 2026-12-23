// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Export.Svg.Tests.Emf;

/// <summary>Every slide of the cached corpus as an EMF file, read back by both record sets and compared with the slide (T29.14.06, FR-SVG-134, RR-SVG-010, TR-SVG-008).</summary>
[TestClass]
public sealed class EmfRoundTripTests
{
    private const double MinPlus = 0.98;
    private const double MinGdi = 0.95;

    // Pictures keep their pixels: reduced for 220 DPI and then again for the comparison, a 24-point icon reaches 0.976 only, and 1.000 without that.
    private static readonly EmfExportOptions s_options = EmfExportOptions.Default with { SufficientResolution = null };

    public required TestContext TestContext { get; set; }

    [TestMethod]
    [Timeout(1_200_000)]
    public void EverySlide_LooksTheSameByBothRecordSets()
    {
        CorpusFile[] files = [.. Corpus.Default.Files.Where(f => f.Format == "pptx" && f.IsCached)];
        if (files.Length == 0)
        {
            Assert.Inconclusive("The corpus cache is empty. Run: " + Corpus.FetchCommand);
        }

        var results = new ConcurrentBag<(string Slide, double Plus, double Gdi, int Bytes, int Islands)>();
        var unreadable = new ConcurrentBag<string>();
        _ = Parallel.ForEach(files, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, file =>
        {
            Presentation presentation;
            try
            {
                presentation = Presentation.Load(file.CachePath);
            }
            catch (PowerSharpException)
            {
                unreadable.Add(file.Id);
                return;
            }

            using (presentation)
            {
                using var session = RenderSession.Create(presentation);
                foreach (PageRef page in session.GetPages(PageSelection.AllSlides with { IncludeHidden = true }))
                {
                    Slide slide = presentation.Slides[page.Index];
                    using var output = new MemoryStream();
                    EmfExportResult result = slide.SaveAsEmf(output, s_options);
                    var written = new EmfFile(output.ToArray());
                    Graphics.DisplayList expected = session.BuildPage(page).DisplayList;
                    string name = FormattableString.Invariant($"{file.Id}-{slide.Number}");
                    double plus = EmfScene.Compare(expected, written.Bytes, gdi: false, session.ImageMaterializer, dpi: 96f, name: name.Replace('/', '-'));
                    double gdi = EmfScene.Compare(expected, written.Bytes, gdi: true, session.ImageMaterializer, dpi: 96f, name: name.Replace('/', '-'));
                    results.Add((name, plus, gdi, written.Bytes.Length, result.RasterIslands));
                }
            }
        });

        (string Slide, double Plus, double Gdi, int Bytes, int Islands)[] slides = [.. results.OrderBy(r => r.Slide, StringComparer.Ordinal)];
        foreach ((string slide, double plus, double gdi, int bytes, int islands) in slides)
        {
            TestContext.WriteLine(FormattableString.Invariant($"{slide}: EMF+ {plus:F4}, GDI {gdi:F4}, {bytes} bytes, {islands} islands."));
        }

        TestContext.WriteLine(FormattableString.Invariant($"{files.Length} files, {unreadable.Count} not loaded, {slides.Length} slides."));
        string[] poor = [.. slides.Where(s => s.Plus < MinPlus || s.Gdi < MinGdi).Select(s => FormattableString.Invariant($"{s.Slide} {s.Plus:F4} {s.Gdi:F4}"))];
        Assert.IsEmpty(poor, string.Join('\n', poor));
    }
}
