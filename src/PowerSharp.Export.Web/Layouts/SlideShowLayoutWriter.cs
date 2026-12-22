// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Threading;
using PowerSharp.Export.Web.Html;

namespace PowerSharp.Export.Web.Layouts;

/// <summary>Writes the page that shows one slide at a time (T30.02.03, FR-WEB-021). Without its script it is the document layout: the controls are hidden until the script runs.</summary>
internal static class SlideShowLayoutWriter
{
    /// <summary>Writes the page.</summary>
    public static void Write(HtmlWriter writer, HtmlExportSession session, string pagePath, CancellationToken ct)
    {
        PageShell.Begin(writer, session, pagePath, session.Title, "ps-slideshow");
        PageShell.WriteHeader(writer, session);
        PageShell.WriteSlideList(writer, session);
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
        PageShell.End(writer, session, pagePath, () => WriteScript(writer, session, pagePath));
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

    private static void WriteScript(HtmlWriter writer, HtmlExportSession session, string pagePath)
    {
        WebResource script = session.Registry.Register(WebResourceKind.Script, "text/javascript", Encoding.UTF8.GetBytes(HtmlAssets.SlideShowScript));
        (bool isInline, string? url) = session.Policy.ResolveText(script, pagePath, CspDirective.Script);
        if (isInline)
        {
            _ = session.Csp.WriteInlineScript(writer, HtmlAssets.SlideShowScript);
            _ = writer.NewLine();
        }
        else if (url is not null)
        {
            _ = writer.StartElement("script").UrlAttribute("src", url).EndElement().NewLine();
        }
    }
}