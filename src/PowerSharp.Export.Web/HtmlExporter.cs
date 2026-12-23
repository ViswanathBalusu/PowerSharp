// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Web.Diagnostics;
using PowerSharp.Export.Web.Html;
using PowerSharp.Export.Web.Layouts;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Web;

// One static HTML export (spec 30 section 6.1): the session, the layout, the shared files, the result. A page is written into memory first, because
// an archive has one open file at a time and a failed export leaves no half page.
internal static class HtmlExporter
{
    private const string IndexPath = "index.html";

    public static WebExportResult Export(Presentation presentation, IExportOutput output, HtmlExportOptions options, CancellationToken ct)
    {
        return Run(presentation, output, null, options, session =>
        {
            if (options.Layout == HtmlLayout.SlidePerFile)
            {
                SlidePerFileLayoutWriter.Write(session, ct);
            }
            else
            {
                session.WriteFile(IndexPath, writer => WritePage(writer, session, ct), ct);
            }

            session.Fonts.WriteFiles(ct);
            return session.Complete();
        }, ct);
    }

    public static WebExportResult Export(Presentation presentation, Stream output, HtmlExportOptions options, CancellationToken ct)
    {
        if (options.Layout == HtmlLayout.SlidePerFile)
        {
            throw new ArgumentException("A page for each slide needs an export output, not one stream.", nameof(options));
        }

        string? name = output is FileStream file ? Path.GetFileNameWithoutExtension(file.Name) : null;
        return Run(presentation, null, name, options, session =>
        {
            using var page = new MemoryStream();
            using (var writer = new HtmlWriter(page))
            {
                WritePage(writer, session, ct);
            }

            session.ThrowIfChanged();
            session.Count(page.Length);
            WebExportResult result = session.Complete();
            page.WriteTo(output);
            return result;
        }, ct);
    }

    public static string ToFragment(Presentation presentation, Slide slide, HtmlExportOptions options)
    {
        options = options with { Pages = ExportPageSelection.FromRefs([ElementRef.Of(slide)]) with { IncludeHidden = true }, Layout = HtmlLayout.Document };
        return Run(presentation, null, null, options, session =>
        {
            using var output = new StringWriter(new StringBuilder(), System.Globalization.CultureInfo.InvariantCulture) { NewLine = "\n" };
            using (var writer = new HtmlWriter(output))
            {
                _ = session.Csp.WriteInlineStyle(writer, HtmlAssets.SlideStyles);
                _ = writer.NewLine();
                foreach (RenderedSlide page in session.BuildSlides(CancellationToken.None))
                {
                    session.SlideWriter.Write(writer, page, 2, null, CancellationToken.None);
                }

                session.Fonts.WriteStyle(writer, IndexPath);
            }

            session.ThrowIfChanged();
            _ = session.Complete();
            return output.ToString();
        }, CancellationToken.None);
    }

    private static void WritePage(HtmlWriter writer, HtmlExportSession session, CancellationToken ct)
    {
        if (session.Options.Layout == HtmlLayout.SlideShow)
        {
            SlideShowLayoutWriter.Write(writer, session, IndexPath, ct);
        }
        else
        {
            DocumentLayoutWriter.Write(writer, session, IndexPath, ct);
        }
    }

    internal static T Run<T>(Presentation presentation, IExportOutput? output, string? fileName, HtmlExportOptions options, Func<HtmlExportSession, T> export, CancellationToken ct)
    {
        options.Validate();
        ct.ThrowIfCancellationRequested();
        using var session = new HtmlExportSession(presentation, options, output, fileName, ct);
        try
        {
            return export(session);
        }
        catch (Exception exception) when (exception is not (OperationCanceledException or WebExportException) && session.HasChanged)
        {
            // However a change of the presentation shows, it is PS3001.
            WebExportException.Throw(session.Reporter, DiagnosticDescriptors.PresentationChangedDuringExport2, "The export was abandoned.", innerException: exception);
            throw;
        }
    }
}
