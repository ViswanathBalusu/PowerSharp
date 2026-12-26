// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Pdf;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Web;
using PowerSharp.Export.Xps;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Conversion.Export;

/// <summary>What the command line sets for every export and what no request of an agent has: fonts, the renderer, limits, and a folder for the files.</summary>
internal sealed record ExportExecution
{
    /// <summary>Gets what an agent gets.</summary>
    public static ExportExecution Default { get; } = new();

    /// <summary>Gets the fonts.</summary>
    public FontOptions Fonts { get; init; } = FontOptions.Default;

    /// <summary>Gets the renderer of images.</summary>
    public RasterBackendKind Backend { get; init; }

    /// <summary>Gets the limits, or <see langword="null"/> for those of the exporters.</summary>
    public ResourceLimits? Limits { get; init; }

    /// <summary>Gets how many pages are made at the same time.</summary>
    public int MaxDegreeOfParallelism { get; init; } = 1;

    /// <summary>Gets what receives the diagnostics too, or <see langword="null"/>.</summary>
    public IDiagnosticsSink? Diagnostics { get; init; }

    /// <summary>Gets what charts have beyond what PowerPoint draws, which a request sets, or <see langword="null"/> for the options of the formats.</summary>
    public ChartRenderOptions? Charts { get; init; }

    /// <summary>Gets the files of an export that can write several, or <see langword="null"/> when the output of the request takes the one file.</summary>
    public AtomicOutputSet? Files { get; init; }

    /// <summary>Gets the name of <see cref="Files"/> without its extension.</summary>
    public string BaseName { get; init; } = "presentation";

    /// <summary>Gets the pattern of the names of <see cref="Files"/> for a format with one file for each slide.</summary>
    public string NamePattern { get; init; } = ConvertOptions.DefaultNamePattern;

    /// <summary>Sets the fonts, the renderer, the limits and the options of charts in the options of every format, and leaves the rest of them as it is.</summary>
    public ConvertOptions Apply(ConvertOptions options)
    {
        RasterOptions raster = options.Raster ?? new RasterOptions();
        TiffOptions tiff = options.Tiff ?? new TiffOptions();
        PdfExportOptions pdf = options.Pdf ?? new PdfExportOptions();
        XpsExportOptions xps = options.Xps ?? new XpsExportOptions();
        HtmlExportOptions html = options.Html ?? new HtmlExportOptions();
        Html5ExportOptions html5 = options.Html5 ?? new Html5ExportOptions();
        MarkdownExportOptions markdown = options.Markdown ?? new MarkdownExportOptions();
        XamlExportOptions xaml = options.Xaml ?? new XamlExportOptions();
        GifExportOptions gif = options.Gif ?? new GifExportOptions();
        SvgExportOptions svg = options.Svg ?? SvgExportOptions.Default;
        EmfExportOptions emf = options.Emf ?? EmfExportOptions.Default;
        return options with
        {
            MaxDegreeOfParallelism = MaxDegreeOfParallelism,
            Rendering = Own(options.Rendering ?? new RenderOptions()),
            Raster = Own(raster),
            Tiff = tiff with { Raster = Own(tiff.Raster), Render = Own(tiff.Render) },
            Pdf = pdf with { Rendering = Own(pdf.Rendering), Runtime = Own(pdf.Runtime) },
            Xps = xps with { Rendering = Own(xps.Rendering), Runtime = Own(xps.Runtime) },
            Html = html with { Rendering = Own(html.Rendering), Runtime = Own(html.Runtime) },
            Html5 = html5 with { Rendering = Own(html5.Rendering), Runtime = Own(html5.Runtime) },
            Markdown = markdown with { Rendering = Own(markdown.Rendering), Runtime = Own(markdown.Runtime) },
            Xaml = xaml with { Rendering = Own(xaml.Rendering), Runtime = Own(xaml.Runtime) },
            Gif = gif with { Rendering = Own(gif.Rendering), Runtime = Own(gif.Runtime) },
            Svg = svg with { Rendering = Own(svg.Rendering), Runtime = Own(svg.Runtime) },
            Emf = emf with { Rendering = Own(emf.Rendering), Runtime = Own(emf.Runtime) },
        };
    }

    /// <summary>Sets the fonts and the options of charts.</summary>
    public RenderOptions Own(RenderOptions rendering)
    {
        rendering = Fonts == FontOptions.Default ? rendering : rendering with { Fonts = Fonts };
        return Charts is null ? rendering : rendering with { Charts = Charts };
    }

    /// <summary>Sets the renderer.</summary>
    public RasterOptions Own(RasterOptions raster)
    {
        return Backend == RasterBackendKind.Auto ? raster : raster with { Backend = Backend };
    }

    private ExportRuntimeOptions Own(ExportRuntimeOptions runtime)
    {
        return Limits is null ? runtime : runtime with { Limits = Limits };
    }
}
