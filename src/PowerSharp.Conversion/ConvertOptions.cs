// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Conversion.Diagnostics;
using PowerSharp.Export.Pdf;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Web;
using PowerSharp.Export.Xps;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Conversion;

/// <summary>What a conversion makes, and of which slides (spec 34 section 3.2). A format takes the options that have its name.</summary>
/// <remarks>
/// <see cref="Slides"/> and <see cref="IncludeHidden"/> choose the slides for every format; a page selection in the options of a format has no effect. Options of another format
/// than the target are not used, and diagnostic PS3401 says so (FR-LOW-026).
/// </remarks>
public sealed record ConvertOptions
{
    /// <summary>The default of <see cref="NamePattern"/>.</summary>
    internal const string DefaultNamePattern = "{name}_{number:000}.{ext}";

    /// <summary>Gets the format to write, or <see langword="null"/> for the one of the extension of the output.</summary>
    public ExportFormat? Format { get; init; }

    /// <summary>Gets the slides to take. The default is all of them.</summary>
    public SlideSelection Slides { get; init; } = SlideSelection.All;

    /// <summary>
    /// Gets a value indicating whether hidden slides are written to formats for reading, to images and to text. A document format keeps the hidden slides among
    /// <see cref="Slides"/> either way (FR-LOW-023).
    /// </summary>
    public bool IncludeHidden { get; init; }

    /// <summary>Gets the options of loading the input, with its password, or <see langword="null"/> for the defaults.</summary>
    public LoadOptions? Load { get; init; }

    /// <summary>Gets the options of the document formats, or <see langword="null"/> for the defaults.</summary>
    public SaveOptions? Save { get; init; }

    /// <summary>Gets the options of <see cref="ExportFormat.Pdf"/>, or <see langword="null"/> for the defaults.</summary>
    public PdfExportOptions? Pdf { get; init; }

    /// <summary>Gets the options of <see cref="ExportFormat.Xps"/>, or <see langword="null"/> for the defaults.</summary>
    public XpsExportOptions? Xps { get; init; }

    /// <summary>Gets the options of <see cref="ExportFormat.Tiff"/>, or <see langword="null"/> for the defaults.</summary>
    public TiffOptions? Tiff { get; init; }

    /// <summary>Gets the options of <see cref="ExportFormat.Gif"/>, or <see langword="null"/> for the defaults.</summary>
    public GifExportOptions? Gif { get; init; }

    /// <summary>Gets the options of <see cref="ExportFormat.Html"/>, or <see langword="null"/> for the defaults.</summary>
    public HtmlExportOptions? Html { get; init; }

    /// <summary>Gets the options of <see cref="ExportFormat.Html5"/>, or <see langword="null"/> for the defaults.</summary>
    public Html5ExportOptions? Html5 { get; init; }

    /// <summary>Gets the options of <see cref="ExportFormat.Markdown"/>, or <see langword="null"/> for the defaults. The name of the file is the one of the output.</summary>
    public MarkdownExportOptions? Markdown { get; init; }

    /// <summary>Gets the options of <see cref="ExportFormat.Xaml"/>, or <see langword="null"/> for the defaults. The names of the files come from the output.</summary>
    public XamlExportOptions? Xaml { get; init; }

    /// <summary>Gets the options of <see cref="ExportFormat.Svg"/>, or <see langword="null"/> for the defaults.</summary>
    public SvgExportOptions? Svg { get; init; }

    /// <summary>Gets the options of <see cref="ExportFormat.Emf"/>, or <see langword="null"/> for the defaults.</summary>
    public EmfExportOptions? Emf { get; init; }

    /// <summary>
    /// Gets the options of the images (<see cref="ExportFormat.Png"/>, <see cref="ExportFormat.Jpeg"/>, <see cref="ExportFormat.Bmp"/>, <see cref="ExportFormat.TiffPerSlide"/>,
    /// <see cref="ExportFormat.GifPerSlide"/>), or <see langword="null"/> for the defaults. The format is the one of the conversion.
    /// </summary>
    public RasterOptions? Raster { get; init; }

    /// <summary>Gets how the slides of the images of <see cref="Raster"/> are drawn, or <see langword="null"/> for the defaults. The other formats have this among their own options.</summary>
    public RenderOptions? Rendering { get; init; }

    /// <summary>Gets the options of <see cref="ExportFormat.Text"/>, or <see langword="null"/> for the defaults.</summary>
    public TextExtractionOptions? Text { get; init; }

    /// <summary>
    /// Gets the names of the files of a format with one file for each slide (FR-LOW-024): <c>{name}</c> is the name of the input without its extension, <c>{index}</c> counts from
    /// 0, <c>{number}</c> from 1, <c>{id}</c> is the identifier of the slide and <c>{ext}</c> the extension. A number can have a format, as in <c>{number:000}</c>.
    /// </summary>
    public string NamePattern { get; init; } = DefaultNamePattern;

    /// <summary>Gets a value indicating whether files that exist are replaced. By default they end the conversion.</summary>
    public bool Overwrite { get; init; }

    /// <summary>Gets how many slides are drawn, or inputs of a batch converted, at the same time. The output does not depend on it.</summary>
    public int MaxDegreeOfParallelism { get; init; } = 1;

    /// <summary>Gets what receives the diagnostics as they are found, or <see langword="null"/>. The result has a summary of them.</summary>
    public IDiagnosticsSink? Diagnostics { get; init; }

    /// <summary>Checks the options.</summary>
    /// <exception cref="ArgumentException">An option has a value that it cannot have.</exception>
    public void Validate()
    {
        if (Format is { } format && !Enum.IsDefined(format))
        {
            throw new ArgumentOutOfRangeException(nameof(Format), format, "The format is not defined.");
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(MaxDegreeOfParallelism, 1);
        OutputNaming.Validate(NamePattern);
        Save?.Validate();
        Pdf?.Validate();
        Xps?.Validate();
        Gif?.Validate();
        Html?.Validate();
        Html5?.Validate();
        Markdown?.Validate();
        Xaml?.Validate();
        Svg?.Validate();
        Emf?.Validate();
        Raster?.Validate();
    }

    /// <summary>Gets the names of the options that are set and that a format does not use.</summary>
    internal IEnumerable<string> IgnoredFor(ExportFormat format)
    {
        bool image = format is ExportFormat.Png or ExportFormat.Jpeg or ExportFormat.Bmp or ExportFormat.TiffPerSlide or ExportFormat.GifPerSlide;
        (string Name, bool Set, bool Used)[] all =
        [
            (nameof(Save), Save is not null, ExportFormats.GetKind(format) == ExportFormatKind.Document),
            (nameof(Pdf), Pdf is not null, format == ExportFormat.Pdf),
            (nameof(Xps), Xps is not null, format == ExportFormat.Xps),
            (nameof(Tiff), Tiff is not null, format == ExportFormat.Tiff),
            (nameof(Gif), Gif is not null, format == ExportFormat.Gif),
            (nameof(Html), Html is not null, format == ExportFormat.Html),
            (nameof(Html5), Html5 is not null, format == ExportFormat.Html5),
            (nameof(Markdown), Markdown is not null, format == ExportFormat.Markdown),
            (nameof(Xaml), Xaml is not null, format == ExportFormat.Xaml),
            (nameof(Svg), Svg is not null, format == ExportFormat.Svg),
            (nameof(Emf), Emf is not null, format == ExportFormat.Emf),
            (nameof(Raster), Raster is not null, image),
            (nameof(Rendering), Rendering is not null, image),
            (nameof(Text), Text is not null, format == ExportFormat.Text),
        ];
        foreach ((string name, bool set, bool used) in all)
        {
            if (set && !used)
            {
                yield return name;
            }
        }
    }

    /// <summary>Reports PS3401 when options are set that a format does not use (FR-LOW-026).</summary>
    internal void ReportIgnored(ExportFormat format, IDiagnosticsSink sink)
    {
        if (IgnoredFor(format).Any())
        {
            new DiagnosticsReporter(sink).Report(DiagnosticDescriptors.OptionsIgnored);
        }
    }
}
