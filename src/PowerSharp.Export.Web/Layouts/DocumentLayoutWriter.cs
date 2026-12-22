// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.Export.Web.Html;

namespace PowerSharp.Export.Web.Layouts;

/// <summary>Writes the page with all slides below each other (T30.02.02, FR-WEB-020).</summary>
internal static class DocumentLayoutWriter
{
    /// <summary>Writes the page.</summary>
    public static void Write(HtmlWriter writer, HtmlExportSession session, string pagePath, CancellationToken ct)
    {
        PageShell.Begin(writer, session, pagePath, session.Title, "ps-document");
        PageShell.WriteHeader(writer, session);
        PageShell.WriteSlideList(writer, session);
        _ = PageShell.BeginMain(writer).NewLine();
        WriteSlides(writer, session, isShow: false, ct);
        _ = writer.EndElement().NewLine();
        PageShell.End(writer, session, pagePath);
    }

    /// <summary>Writes all slides in their sections.</summary>
    public static void WriteSlides(HtmlWriter writer, HtmlExportSession session, bool isShow, CancellationToken ct)
    {
        Section? section = null;
        foreach (RenderedSlide slide in session.BuildSlides(ct))
        {
            section = PageShell.EnterSection(writer, session, slide.Entry, section);
            session.SlideWriter.Write(writer, slide, session.HasSections ? 3 : 2, isShow ? session.Slides.Count : null, ct);
        }

        PageShell.LeaveSection(writer, section);
    }
}
