// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.CorpusGen;
using PowerSharp.Export.Pdf;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Xps;
using PowerSharp.Formatting;
using PowerSharp.Primitives;

namespace PowerSharp.Benchmarks.Export;

/// <summary>
/// T35.05.03: PDF (plain, PDF/A-2b, PDF/UA), XPS, SVG and EMF export and raster islands (NFR-NFR-040 to 044). Every export runs on one thread.
/// The added time of NFR-NFR-041 and 044 is a median less that of the plain benchmark of the same input.
/// </summary>
internal static class ExportBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        var xs = Input.Deck(SizeClass.XS);
        var m = Input.Deck(SizeClass.M);
        yield return Pdf(xs, "export.pdf.XS", Plain(), "NFR-NFR-040");
        yield return Pdf(m, "export.pdf.M", Plain(), "NFR-NFR-040");
        yield return Pdf(m, "export.pdfa2b.M", Plain() with { Compliance = new PdfCompliance(PdfVersion.Pdf17, PdfAPart.A2b) }, "NFR-NFR-041");
        yield return Pdf(
            m,
            "export.pdfua.M",
            Plain() with { Compliance = new PdfCompliance(PdfVersion.Pdf17, PdfUa: PdfUaPart.Ua1), Accessibility = new PdfAccessibilityOptions { Tagged = true } },
            "NFR-NFR-041");

        yield return Slide(xs, "export.xps.XS", "NFR-NFR-042", static (presentation, output) => _ = presentation.SaveAsXps(output));
        yield return Slide(xs, "export.svg.XS", "NFR-NFR-042", static (presentation, output) => _ = presentation.Slides[0].SaveAsSvg(output));
        yield return Slide(xs, "export.emf.XS", "NFR-NFR-042", static (presentation, output) => _ = presentation.Slides[0].SaveAsEmf(output));

        yield return Pdf(Input.Built("built/no-islands.pptx", "XS", () => IslandsDeck(softEdges: false)), "export.pdf.shapes3", Plain(), "NFR-NFR-044");
        yield return Pdf(Input.Built("built/islands.pptx", "XS", () => IslandsDeck(softEdges: true)), "export.pdf.islands3", Plain(), "NFR-NFR-044");
    }

    private static PdfExportOptions Plain()
    {
        var options = new PdfExportOptions();
        return options with
        {
            Metadata = options.Metadata with { Title = "Benchmark", Language = "en-US" },
            Runtime = options.Runtime with { MaxDegreeOfParallelism = 1 },
        };
    }

    private static Case<Tuple<Presentation, MemoryStream>> Pdf(Input deck, string id, PdfExportOptions options, string budget)
    {
        return Slide(deck, id, budget, (presentation, output) => _ = presentation.SaveAsPdf(output, options));
    }

    private static Case<Tuple<Presentation, MemoryStream>> Slide(Input deck, string id, string budget, Action<Presentation, MemoryStream> export)
    {
        return new Case<Tuple<Presentation, MemoryStream>>(
            () => deck.Describe(id, "export", budget),
            () => Tuple.Create(Presentation.Load(deck.Bytes), new MemoryStream()),
            state => export(state.Item1, state.Item2),
            before: static state => state.Item2.SetLength(0));
    }

    // Three rectangles; with soft edges each of them is drawn as a raster island, at 300 DPI as the default of the image options.
    private static byte[] IslandsDeck(bool softEdges)
    {
        (Presentation presentation, Slide slide) = Input.OneSlide();
        using Presentation owned = presentation;
        for (int i = 0; i < 3; i++)
        {
            PowerSharp.Shapes.AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PowerSharp.Shapes.Geometry.PresetShape.Rectangle, TypicalSlide.Box(40 + (i * 300), 180, 260, 180));
            if (softEdges)
            {
                shape.Format.Effects = new EffectList(SoftEdge: new SoftEdge(Length.FromPoints(6)));
            }
        }

        return CorpusGenerator.Save(presentation, DocumentFormat.Pptx);
    }
}
