// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Export.Web.Html;
using PowerSharp.Export.Web.Layouts;

namespace PowerSharp.Export.Web.Tests.Templates;

// The pages of the static export written element by element, as the export did before it had templates (T30.02.02 to T30.02.04). The templates must give the same bytes.

/// <summary>What the pages have in common.</summary>
internal static class DirectParts
{
    /// <summary>Writes one file of an export.</summary>
    public static void WriteFile(HtmlExportSession session, string path, Action<HtmlWriter> write, CancellationToken ct)
    {
        session.WriteFile(
            path,
            page =>
            {
                using var writer = new HtmlWriter(page);
                write(writer);
            },
            ct);
    }

    /// <summary>Writes the list of links to all slides.</summary>
    public static void WriteSlideList(HtmlWriter writer, HtmlExportSession session)
    {
        _ = writer.StartElement("nav").Attribute("class", "ps-nav").Attribute("aria-label", "Slides");
        _ = writer.StartElement("ol").NewLine();
        foreach (SlideEntry slide in session.Slides)
        {
            _ = writer.StartElement("li").StartElement("a").UrlAttribute("href", session.Links.GetPageHref(slide.PageIndex));
            _ = writer.Text(slide.Title).EndElement().EndElement().NewLine();
        }

        _ = writer.EndElement().EndElement().NewLine();
    }

    /// <summary>Opens the section of the deck that a slide belongs to, closing that of the slide before it (SR-WEB-001).</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="session">The export.</param>
    /// <param name="slide">The slide that comes next.</param>
    /// <param name="open">The section that is open, or <see langword="null"/>.</param>
    /// <returns>The section that is open now, or <see langword="null"/>.</returns>
    public static Section? EnterSection(HtmlWriter writer, HtmlExportSession session, SlideEntry slide, Section? open)
    {
        if (!session.HasSections || slide.Slide.Section is not { } section || ReferenceEquals(section, open))
        {
            return open;
        }

        LeaveSection(writer, open);
        string id = FormattableString.Invariant($"section-{slide.Position}");
        string name = HtmlExportSession.OneLine(section.Name);
        _ = writer.StartElement("section").Attribute("class", "ps-section").Attribute("aria-labelledby", id);
        _ = writer.StartElement("h2").Attribute("id", id).Text(name.Length == 0 ? "Untitled section" : name).EndElement().NewLine();
        return section;
    }

    /// <summary>Closes the section that is open.</summary>
    public static void LeaveSection(HtmlWriter writer, Section? open)
    {
        if (open is not null)
        {
            _ = writer.EndElement().NewLine();
        }
    }
}

/// <summary>Writes the page with all slides below each other (T30.02.02, FR-WEB-020).</summary>
internal static class DocumentLayoutWriter
{
    /// <summary>Writes the page.</summary>
    public static void Write(HtmlWriter writer, HtmlExportSession session, string pagePath, CancellationToken ct)
    {
        PageShell.Begin(writer, session, pagePath, session.Title, "ps-document");
        PageShell.WriteHeader(writer, session);
        DirectParts.WriteSlideList(writer, session);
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
            section = DirectParts.EnterSection(writer, session, slide.Entry, section);
            session.SlideWriter.Write(writer, slide, session.HasSections ? 3 : 2, isShow ? session.Slides.Count : null, ct);
        }

        DirectParts.LeaveSection(writer, section);
    }
}

/// <summary>Writes the page that shows one slide at a time (T30.02.03, FR-WEB-021). Without its script it is the document layout: the controls are hidden until the script runs.</summary>
internal static class SlideShowLayoutWriter
{
    /// <summary>Writes the page.</summary>
    public static void Write(HtmlWriter writer, HtmlExportSession session, string pagePath, CancellationToken ct)
    {
        PageShell.Begin(writer, session, pagePath, session.Title, "ps-slideshow");
        PageShell.WriteHeader(writer, session);
        DirectParts.WriteSlideList(writer, session);
        _ = PageShell.BeginMain(writer).NewLine();
        _ = writer.StartElement("div")
            .Attribute("class", "ps-show")
            .Attribute("role", "region")
            .Attribute("aria-roledescription", "carousel")
            .Attribute("aria-label", session.Title)
            .NewLine();
        WriteControls(writer, session);
        DocumentLayoutWriter.WriteSlides(writer, session, isShow: true, ct);
        _ = writer.EndElement().NewLine().EndElement().NewLine();
        PageShell.End(writer, session, pagePath, () => HtmlLayoutWriter.WriteScript(writer, session, pagePath));
    }

    private static void WriteControls(HtmlWriter writer, HtmlExportSession session)
    {
        _ = writer.StartElement("div").Attribute("class", "ps-controls").BooleanAttribute("hidden");
        PageShell.WriteInterfaceLanguage(writer, session);
        WriteButton(writer, "ps-previous", "Previous slide", "\u2039");
        _ = writer.StartElement("span").Attribute("class", "ps-position").Attribute("aria-hidden", "true");
        _ = writer.Text("1 / " + session.Slides.Count.ToString(CultureInfo.InvariantCulture)).EndElement();
        WriteButton(writer, "ps-next", "Next slide", "\u203A");
        _ = writer.EndElement().NewLine();
        _ = writer.StartElement("p").Attribute("class", "ps-status ps-hidden").Attribute("aria-live", "polite").Attribute("aria-atomic", "true").EndElement().NewLine();
    }

    private static void WriteButton(HtmlWriter writer, string name, string label, string sign)
    {
        _ = writer.StartElement("button").Attribute("type", "button").Attribute("class", name).Attribute("aria-label", label);
        _ = writer.StartElement("span").Attribute("aria-hidden", "true").Text(sign).EndElement().EndElement();
    }
}

/// <summary>Writes a page for each slide and one with the table of contents (T30.02.04, FR-WEB-022).</summary>
internal static class SlidePerFileLayoutWriter
{
    private const string IndexPath = "index.html";

    /// <summary>Writes the pages.</summary>
    public static void Write(HtmlExportSession session, CancellationToken ct)
    {
        DirectParts.WriteFile(session, IndexPath, writer => WriteIndex(writer, session), ct);
        foreach (RenderedSlide slide in session.BuildSlides(ct))
        {
            string path = slide.Entry.Anchor + ".html";
            DirectParts.WriteFile(session, path, writer => WriteSlide(writer, session, slide, path, ct), ct);
        }
    }

    private static void WriteIndex(HtmlWriter writer, HtmlExportSession session)
    {
        PageShell.Begin(writer, session, IndexPath, session.Title, "ps-index");
        PageShell.WriteHeader(writer, session);
        _ = PageShell.BeginMain(writer).NewLine();
        DirectParts.WriteSlideList(writer, session);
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
        Section? section = DirectParts.EnterSection(writer, session, slide.Entry, null);
        session.SlideWriter.Write(writer, slide, session.HasSections ? 3 : 2, null, ct);
        DirectParts.LeaveSection(writer, section);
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
