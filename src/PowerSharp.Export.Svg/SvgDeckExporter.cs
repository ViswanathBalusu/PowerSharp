// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using PowerSharp.Export.Shared;
using PowerSharp.Export.Svg.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Scene;

namespace PowerSharp.Export.Svg;

// The deck export of spec 29 section 6.2: pages in order, scene construction ahead in parallel, one file per page (FR-SVG-003). The files that
// SharedResources concerns are shared by the document writer, which writes the linked fonts after the last page.
internal static class SvgDeckExporter
{
    private const string MediaType = "image/svg+xml";

    public static SvgDeckExportResult Export(Presentation presentation, IExportOutput output, SvgDeckOptions options, CancellationToken ct)
    {
        options.Validate();
        ct.ThrowIfCancellationRequested();
        SvgExportOptions svg = options.Svg;
        using var writer = SvgDocumentWriter.Start(presentation, svg, options.Layout, options.SharedResources);
        return writer.Guard(() =>
        {
            IReadOnlyList<PageRef> pages = writer.Scene.GetPages(options.Pages);
            if (pages.Count == 0)
            {
                SvgExportException.Throw(writer.Reporter, DiagnosticDescriptors.SelectionProducesNoPages3, "The presentation has no slide to export.");
            }

            // A callback may change the model that a build on another thread is reading, so callbacks make the builds sequential.
            int degree = svg.Callbacks is null ? svg.Runtime.MaxDegreeOfParallelism : 1;
            var files = new List<string>(pages.Count);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long bytes = 0;
            using var document = new MemoryStream();
            foreach (ScenePage page in writer.Scene.Build(pages, degree, ct))
            {
                ct.ThrowIfCancellationRequested();
                writer.ThrowIfChanged();

                // A handout page has a number of its own.
                Slide? slide = page.Page.Kind == ScenePageKind.HandoutPage ? null : presentation.Slides[page.Page.Index];
                int number = slide?.Number ?? page.Page.Index + 1;
                document.SetLength(0);
                _ = writer.WritePage(page, document, slide is null ? FormattableString.Invariant($"Page {number}") : slide.GetTitle(), number, declaration: true, ct);
                string name = Unique(names, options.FileName(number));
                using (Stream file = output.CreateFile(name, MediaType))
                {
                    document.WriteTo(file);
                }

                files.Add(name);
                bytes += document.Length;
                svg.Runtime.Progress?.Report(new ExportProgress(files.Count, pages.Count, ExportProgress.WritePhase));
            }

            writer.WriteSharedFiles();
            return new SvgDeckExportResult(writer.Summarize(files.Count, bytes), files.AsReadOnly());
        });
    }

    // Spec 29 section 6.6: a name that is taken gets -2, -3, ... before its extension.
    private static string Unique(HashSet<string> names, string name)
    {
        string candidate = name;
        int dot = name.LastIndexOf('.');
        if (dot <= name.LastIndexOf('/') + 1)
        {
            dot = name.Length;
        }

        for (int suffix = 2; !names.Add(candidate); suffix++)
        {
            candidate = string.Create(CultureInfo.InvariantCulture, $"{name.AsSpan(0, dot)}-{suffix}{name.AsSpan(dot)}");
        }

        return candidate;
    }
}
