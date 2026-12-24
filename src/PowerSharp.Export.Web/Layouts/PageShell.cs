// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.Export.Web.Assets;
using PowerSharp.Export.Web.Html;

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
        WriteStyles(writer, session, pagePath);
        _ = writer.NewLine().EndElement().NewLine();
        _ = writer.StartElement("body").Attribute("class", bodyClass).NewLine();
        _ = writer.StartElement("a").Attribute("class", "ps-skip").UrlAttribute("href", "#" + MainId);
        WriteInterfaceLanguage(writer, session);
        _ = writer.Text("Skip to slides").EndElement().NewLine();
        session.Hooks.StartDocument(writer, slide);
    }

    /// <summary>Writes the style sheet of the page or the link to it, and allows it and the empty icon.</summary>
    public static void WriteStyles(HtmlWriter writer, HtmlExportSession session, string pagePath)
    {
        session.Csp.Allow(CspDirective.Image, CspSource.Data);
        string styles = StylesheetProvider.GetStyles(session);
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

    /// <summary>Opens the main content.</summary>
    public static HtmlWriter BeginMain(HtmlWriter writer)
    {
        return writer.StartElement("main").Attribute("id", MainId).Attribute("tabindex", "-1");
    }

    /// <summary>Gets the ID of the heading of a section of the deck.</summary>
    /// <param name="first">The first slide of the section on the page.</param>
    public static string GetSectionId(SlideEntry first)
    {
        return FormattableString.Invariant($"section-{first.Position}");
    }

    /// <summary>Gets the name of the section of a slide, on one line.</summary>
    public static string GetSectionName(SlideEntry slide)
    {
        string name = HtmlExportSession.OneLine(slide.Slide.Section?.Name);
        return name.Length == 0 ? "Untitled section" : name;
    }

    /// <summary>Gets the language of the words that the export itself writes, or <see langword="null"/> when the page is in that language.</summary>
    public static string? GetInterfaceLanguage(HtmlExportSession session)
    {
        return string.Equals(session.Language.Split('-')[0], InterfaceLanguage, StringComparison.OrdinalIgnoreCase) ? null : InterfaceLanguage;
    }

    /// <summary>Says that the text of an element is English when the page is in another language.</summary>
    public static void WriteInterfaceLanguage(HtmlWriter writer, HtmlExportSession session)
    {
        if (GetInterfaceLanguage(session) is { } language)
        {
            _ = writer.Attribute("lang", language);
        }
    }
}
