// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.Export.Web.Html;

namespace PowerSharp.Export.Web.Layouts;

/// <summary>Writes a page for each slide and one with the table of contents (T30.02.04, FR-WEB-022).</summary>
internal static class SlidePerFileLayoutWriter
{
    private const string IndexPath = "index.html";

    /// <summary>Writes the pages.</summary>
    public static void Write(HtmlExportSession session, CancellationToken ct)
    {
        session.WriteFile(IndexPath, writer => WriteIndex(writer, session), ct);
        foreach (RenderedSlide slide in session.BuildSlides(ct))
        {
            string path = slide.Entry.Anchor + ".html";
            session.WriteFile(path, writer => WriteSlide(writer, session, slide, path, ct), ct);
        }
    }

    private static void WriteIndex(HtmlWriter writer, HtmlExportSession session)
    {
        PageShell.Begin(writer, session, IndexPath, session.Title, "ps-index");
        PageShell.WriteHeader(writer, session);
        _ = PageShell.BeginMain(writer).NewLine();
        PageShell.WriteSlideList(writer, session);
        _ = writer.EndElement().NewLine();
        PageShell.End(writer, session, IndexPath);
    }

    private static void WriteSlide(HtmlWriter writer, HtmlExportSession session, RenderedSlide slide, string path, CancellationToken ct)
    {
        session.Fonts.BeginPage();
        PageShell.Begin(writer, session, path, slide.Entry.Title + " - " + session.Title, "ps-single", slide.Entry);
        PageShell.WriteHeader(writer, session);
        WriteNavigation(writer, session, slide.Entry.PageIndex);
        _ = PageShell.BeginMain(writer).NewLine();
        Section? section = PageShell.EnterSection(writer, session, slide.Entry, null);
        session.SlideWriter.Write(writer, slide, session.HasSections ? 3 : 2, null, ct);
        PageShell.LeaveSection(writer, section);
        _ = writer.EndElement().NewLine();
        PageShell.End(writer, session, path, slide: slide.Entry);
    }

    private static void WriteNavigation(HtmlWriter writer, HtmlExportSession session, int index)
    {
        _ = writer.StartElement("nav").Attribute("class", "ps-steps").Attribute("aria-label", "Slide navigation");
        PageShell.WriteInterfaceLanguage(writer, session);
        _ = writer.StartElement("ul");
        WriteLink(writer, session.Links.GetPageHref(0), null, "First");
        if (index > 0)
        {
            WriteLink(writer, session.Links.GetPageHref(index - 1), "prev", "Previous");
        }

        if (index < session.Slides.Count - 1)
        {
            WriteLink(writer, session.Links.GetPageHref(index + 1), "next", "Next");
        }

        WriteLink(writer, IndexPath, null, "All slides");
        _ = writer.EndElement().EndElement().NewLine();
    }

    private static void WriteLink(HtmlWriter writer, string href, string? relation, string text)
    {
        _ = writer.StartElement("li").StartElement("a").UrlAttribute("href", href);
        if (relation is not null)
        {
            _ = writer.Attribute("rel", relation);
        }

        _ = writer.Text(text).EndElement().EndElement();
    }
}
