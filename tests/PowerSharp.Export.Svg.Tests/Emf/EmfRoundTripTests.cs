// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing.Corpus;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Svg.Tests.Emf;

/// <summary>Every slide of the cached corpus as an EMF file, read back by both record sets and compared with the slide (T29.14.06, FR-SVG-134, RR-SVG-010, TR-SVG-008).</summary>
[TestClass]
public sealed class EmfRoundTripTests
{
    private const double MinPlus = 0.98;
    private const double MinGdi = 0.95;

    // What a slide of s_finer reaches at 96 pixels per inch, by both record sets.
    private const double MinListed = 0.97;

    private const string PresetPatterns =
        "All preset patterns on one slide, whose cells are one pixel at 96 dpi and do not start on whole pixels: the replay samples a finer tile and mixes neighbouring cells. "
        + "0.9750 by EMF+ and 0.9745 by GDI at 96 pixels per inch, 1.0000 and 1.0000 at 192.";

    // Slides that are compared at 192 pixels per inch, and why. A slide that reaches both limits at 96 pixels per inch must not be here.
    private static readonly Dictionary<string, string> s_finer = new(StringComparer.Ordinal)
    {
        ["team-authored/chartex-regionmap-1"] =
            "One line of 9-point text on white and nothing else. The raster backend places glyphs on quarter pixels, the text of the file is drawn as exact outlines, 0.12 pixels lower: "
            + "0.9758 by EMF+ and 0.9755 by GDI at 96 pixels per inch, 0.9967 and 0.9951 at 192.",
        ["team-authored/activex-forms-properties-1"] =
            "Dither pattern finer than a pixel at 96 dpi: the scroll bar track of a control preview, which the replay averages to flat gray: "
            + "0.9777 by EMF+ and 0.9779 by GDI at 96 pixels per inch, 0.9963 and 0.9956 at 192.",
        ["team-authored/ppt-shape-formats-converted-3"] = PresetPatterns,
        ["team-authored/ppt-shape-custom-geometry-converted-3"] = PresetPatterns,
        ["team-authored/ppt-shape-word-art-converted-3"] = PresetPatterns,
    };

    // Slides of s_finer whose numbers hold for the glyphs of one typeface: with another one in its place the slide may reach the limits at 96 pixels per inch.
    private static readonly Dictionary<string, string> s_typefaces = new(StringComparer.Ordinal)
    {
        ["team-authored/chartex-regionmap-1"] = "Calibri",
    };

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

        using var fonts = FontProvider.Create();
        var installed = fonts.GetFamilies().Select(static family => family.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var results = new ConcurrentBag<(string Slide, double Plus, double Gdi, int Bytes, int Islands)>();
        var listed = new ConcurrentBag<string>();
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
                // As the export does it: what a perspective camera sees is a picture with the exact view of the camera (T24.06.09).
                var islands = new Islands();
                using var session = RenderSession.Create(presentation, new RenderOptions { Contributors = SceneContributors.Default with { Islands = islands } });
                islands.Pictures = session.ImageMaterializer;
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
                    if (s_finer.ContainsKey(name))
                    {
                        TestContext.WriteLine(FormattableString.Invariant($"{name} at 96 DPI: EMF+ {plus:F4}, GDI {gdi:F4}."));
                        if (plus < MinListed || gdi < MinListed)
                        {
                            listed.Add(FormattableString.Invariant($"{name} {plus:F4} {gdi:F4} is below {MinListed} at 96 DPI"));
                        }
                        else if (plus >= MinPlus && gdi >= MinGdi && (!s_typefaces.TryGetValue(name, out string? typeface) || installed.Contains(typeface)))
                        {
                            listed.Add(FormattableString.Invariant($"{name} {plus:F4} {gdi:F4} reaches the limits at 96 DPI: remove it from s_finer"));
                        }

                        plus = EmfScene.Compare(expected, written.Bytes, gdi: false, session.ImageMaterializer, dpi: 192f, name: name.Replace('/', '-'));
                        gdi = EmfScene.Compare(expected, written.Bytes, gdi: true, session.ImageMaterializer, dpi: 192f, name: name.Replace('/', '-'));
                    }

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
        string[] poor = [.. listed, .. slides.Where(s => s.Plus < MinPlus || s.Gdi < MinGdi).Select(s => FormattableString.Invariant($"{s.Slide} {s.Plus:F4} {s.Gdi:F4}"))];
        Assert.IsEmpty(poor, string.Join('\n', poor));
    }

    private sealed class Islands : IRasterIslandRenderer
    {
        public IImageMaterializer? Pictures { get; set; }

        public RasterIsland Render(IslandRequest request, CancellationToken ct)
        {
            return new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = Pictures! }).Render(request, ct);
        }
    }
}
