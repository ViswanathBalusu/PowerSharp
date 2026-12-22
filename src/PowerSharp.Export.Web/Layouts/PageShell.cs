// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.Export.Svg.Text;
using PowerSharp.Export.Web.Diagnostics;
using PowerSharp.Export.Web.Html;
using PowerSharp.Themes;

namespace PowerSharp.Export.Web.Layouts;

/// <summary>What the pages of every layout have in common: the head, the skip link and the list of slides (spec 30 section 6.1).</summary>
internal static class PageShell
{
    /// <summary>The ID of the main content, the target of the skip link.</summary>
    public const string MainId = "main";

    // The words that the export itself writes are English.
    private const string InterfaceLanguage = "en";

    /// <summary>Writes the head and opens the body with the skip link as its first element (FR-WEB-023).</summary>
    public static void Begin(HtmlWriter writer, HtmlExportSession session, string pagePath, string title, string bodyClass, SlideEntry? slide = null)
    {
        _ = HtmlDocumentHeader.Write(writer, session.Language);
        _ = writer.StartElement("title").Text(title).EndElement().NewLine();
        if (session.Description.Length != 0)
        {
            _ = writer.StartElement("meta").Attribute("name", "description").Attribute("content", session.Description).EndElement().NewLine();
        }

        // Without an icon a browser asks the server for one that is not there.
        _ = writer.StartElement("link").Attribute("rel", "icon").Attribute("href", "data:,").EndElement().NewLine();
        session.Csp.Allow(CspDirective.Image, CspSource.Data);
        string styles = GetStyles(session);
        WebResource sheet = session.Registry.Register(WebResourceKind.Stylesheet, "text/css", Encoding.UTF8.GetBytes(styles));
        (bool isInline, string? url) = session.Policy.ResolveText(sheet, pagePath, CspDirective.Style);
        if (isInline)
        {
            _ = session.Csp.WriteInlineStyle(writer, styles);
        }
        else if (url is not null)
        {
            _ = writer.StartElement("link").Attribute("rel", "stylesheet").UrlAttribute("href", url).EndElement();
        }
        _ = writer.NewLine().EndElement().NewLine();
        _ = writer.StartElement("body").Attribute("class", bodyClass).NewLine();
        _ = writer.StartElement("a").Attribute("class", "ps-skip").UrlAttribute("href", "#" + MainId);
        WriteInterfaceLanguage(writer, session);
        _ = writer.Text("Skip to slides").EndElement().NewLine();
        session.Hooks.StartDocument(writer, slide);
    }

    /// <summary>Writes the fonts of the page, what comes after them, and closes it.</summary>
    public static void End(HtmlWriter writer, HtmlExportSession session, string pagePath, Action? writeScript = null, SlideEntry? slide = null)
    {
        session.Hooks.EndDocument(writer, slide);
        session.Fonts.WriteStyle(writer, pagePath);
        writeScript?.Invoke();
        _ = writer.EndElement().NewLine().EndElement().NewLine();
    }

    /// <summary>Writes the title of the deck (FR-WEB-024).</summary>
    public static void WriteHeader(HtmlWriter writer, HtmlExportSession session)
    {
        _ = writer.StartElement("header").Attribute("class", "ps-header");
        _ = writer.StartElement("h1").Text(session.Title).EndElement().EndElement().NewLine();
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

    /// <summary>Opens the main content.</summary>
    public static HtmlWriter BeginMain(HtmlWriter writer)
    {
        return writer.StartElement("main").Attribute("id", MainId).Attribute("tabindex", "-1");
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

    /// <summary>Says that the text of an element is English when the page is in another language.</summary>
    public static void WriteInterfaceLanguage(HtmlWriter writer, HtmlExportSession session)
    {
        if (!string.Equals(session.Language.Split('-')[0], InterfaceLanguage, StringComparison.OrdinalIgnoreCase))
        {
            _ = writer.Attribute("lang", InterfaceLanguage);
        }
    }

    private static string GetStyles(HtmlExportSession session)
    {
        StringBuilder styles = new StringBuilder(HtmlAssets.SlideStyles).Append(HtmlAssets.PageStyles);

        // FR-WEB-075: transcripts name the fonts of the theme and carry none.
        FontScheme fonts = session.Slides[0].Slide.GetEffectiveTheme().Fonts;
        _ = styles.Append(":root{--ps-font:").Append(FontList(fonts.Minor)).Append(";--ps-heading-font:").Append(FontList(fonts.Major)).Append("}\n");
        if (session.Options.Css is { } css && !string.IsNullOrWhiteSpace(css))
        {
            if (CssCheck.IsSafe(css))
            {
                _ = styles.Append(css.ReplaceLineEndings("\n")).Append('\n');
            }
            else
            {
                session.Reporter.Report(DiagnosticDescriptors.CustomCSSSanitized, deduplicationKey: "PS3003");
            }
        }

        return styles.ToString();
    }

    private static string FontList(ThemeFontCollection fonts)
    {
        string name = fonts.Latin.Typeface;
        return string.IsNullOrWhiteSpace(name) ? "sans-serif" : HtmlEscaper.CssString(name) + "," + SvgTextWriter.GenericFamily(name);
    }
}
