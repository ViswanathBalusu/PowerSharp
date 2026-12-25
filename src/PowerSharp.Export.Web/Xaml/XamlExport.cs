// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Web.Diagnostics;
using PowerSharp.Export.Xps;
using PowerSharp.Export.Xps.Fonts;
using PowerSharp.Export.Xps.Images;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;

namespace PowerSharp.Export.Web;

/// <summary>The export of slides as XAML pages for WPF (spec 30 section 4.14).</summary>
/// <remarks>
/// <para>
/// Each slide is a <c>Canvas</c> of its size in device-independent units, which <c>XamlReader</c> loads. The files are <c>slide-&lt;number&gt;.xaml</c>, <c>fonts/&lt;GUID&gt;.ttf</c> and <c>images/&lt;hash&gt;</c>; a page refers to
/// the others by relative URIs, so give the reader the address of the page as its base URI. The pages have no links, no animations and no code.
/// </para>
/// <para>The same presentation and options give the same bytes.</para>
/// </remarks>
/// <example>
/// <code>
/// WebExportResult result = presentation.SaveAsXaml(new DirectoryExportOutput("pages"));
/// </code>
/// </example>
public static class XamlExport
{
    /// <summary>Writes slides as XAML pages.</summary>
    /// <param name="presentation">The presentation. It is not changed.</param>
    /// <param name="output">The output that takes the files.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults of <see cref="XamlExportOptions"/>.</param>
    /// <param name="ct">The token that cancels the export between two pages and while one is written.</param>
    /// <returns>The summary and the files: the pages, then the fonts and the images. The policy is empty, because the pages are not for a browser.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option is not valid.</exception>
    /// <exception cref="WebExportException">No slide is selected (<c>PS3021</c>), or the presentation changed during the export (<c>PS3001</c>). Nothing was written.</exception>
    /// <exception cref="IOException">The output already holds one of the files, or cannot write it.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static WebExportResult SaveAsXaml(this Presentation presentation, IExportOutput output, XamlExportOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(output);
        ObjectDisposedException.ThrowIf(presentation.IsDisposed, presentation);
        XamlExportOptions used = options ?? new XamlExportOptions();
        used.Validate();
        ct.ThrowIfCancellationRequested();

        var collected = new CollectingDiagnosticsSink();
        IDiagnosticsSink?[] sinks = [collected, used.Runtime.Diagnostics, ReferenceEquals(used.Rendering.Diagnostics, used.Runtime.Diagnostics) ? null : used.Rendering.Diagnostics];
        IDiagnosticsSink sink = DiagnosticsSinks.Composite([.. sinks.OfType<IDiagnosticsSink>()]);
        var reporter = new DiagnosticsReporter(sink);
        long version = presentation.Version;
        using var scene = new ExportPageSource(
            presentation,
            used.Rendering.WithoutChartDataTables() with { Diagnostics = sink, IncludeHiddenSlides = used.IncludeHiddenSlides || used.Rendering.IncludeHiddenSlides },
            SlidePageLayout.Default,
            used.Runtime.Limits);
        IReadOnlyList<PageRef> pages = scene.GetPages(used.Pages);
        if (pages.Count == 0)
        {
            WebExportException.Throw(reporter, DiagnosticDescriptors.SelectionProducesNoPages4, "The presentation has no slide to export.");
        }

        ResourceLimits limits = used.Runtime.Limits ?? ResourceLimits.Server;
        var markup = new XpsExportOptions { Fonts = new XpsFontOptions { Obfuscate = false }, Rendering = used.Rendering, Runtime = used.Runtime };
        var parts = new XpsPartNames();
        var rendition = new XpsRendition(
            markup,
            reporter,
            new XpsFontRegistry(parts, obfuscate: false, reporter),
            new XpsImageRegistry(presentation, scene.Session.ImageMaterializer, markup.Images, parts),
            () => new ManagedRasterBackend(new RasterBackendOptions { ImageMaterializer = scene.Session.ImageMaterializer, Diagnostics = sink, Limits = RasterLimits.From(limits) }),
            isPackage: false)
        {
            OutlinesText = used.Text == XamlTextMode.Outlines,
        };
        string? language = GetLanguage(presentation);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var held = new List<(string Path, XpsHeldPage Page)>(pages.Count);
        try
        {
            foreach (ScenePage page in scene.Build(pages, used.Runtime.MaxDegreeOfParallelism, ct))
            {
                ct.ThrowIfCancellationRequested();
                if (presentation.Version != version)
                {
                    WebExportException.Throw(reporter, DiagnosticDescriptors.PresentationChangedDuringExport2, "The export was abandoned.");
                }

                string path = SvgDeckExporter.Unique(names, used.GetFileName(presentation.Slides[page.Page.Index].Number));
                held.Add((path, XamlPageWriter.Write(rendition, page.DisplayList, language, ct)));
                if ((page.DroppedLinks.Count != 0 || LinkRegions.Of(page.DisplayList).Count != 0) && reporter.IsEnabled(DiagnosticDescriptors.LinksOmittedInXAML))
                {
                    reporter.Report(DiagnosticDescriptors.LinksOmittedInXAML, default, [], path);
                }

                used.Runtime.Progress?.Report(new ExportProgress(held.Count, pages.Count, ExportProgress.WritePhase));
            }
        }
        catch (InvalidOperationException exception) when (exception is not ObjectDisposedException && presentation.Version != version)
        {
            WebExportException.Throw(reporter, DiagnosticDescriptors.PresentationChangedDuringExport2, "The export was abandoned.", innerException: exception);
        }

        // Fonts are named by their glyphs and images by their bytes: both are known only now.
        rendition.Fonts.Seal();
        rendition.Images.Resolve(ct);
        var writer = new XamlResourceWriter(output, rendition);
        for (int i = 0; i < held.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            writer.WritePage(held[i].Path, held[i].Page);
            held[i] = default;
        }

        writer.WriteResources(ct);
        return new WebExportResult(new ExportSummary("xaml", pages.Count, writer.Bytes, [.. collected.Diagnostics]), writer.Files, string.Empty);
    }

    // A document may hold any text as its language; a page takes only a language tag.
    private static string? GetLanguage(Presentation presentation)
    {
        string? language = presentation.Properties.Core.Language;
        try
        {
            return string.IsNullOrWhiteSpace(language) ? null : FixedPageWriter.NormalizeLanguage(language);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
