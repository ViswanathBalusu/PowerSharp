// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using PowerSharp.Export.Web.Html;
using PowerSharp.Export.Web.Templating;

namespace PowerSharp.Export.Web.Layouts;

/// <summary>Writes the pages of the static export with its templates (T30.14.01, FR-WEB-020 to FR-WEB-022, FR-WEB-207).</summary>
internal sealed class HtmlLayoutWriter
{
    private const string IndexPath = "index.html";

    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly HtmlExportSession _session;
    private readonly WebExportPipeline _pipeline;

    /// <summary>Creates the writer of an export.</summary>
    /// <param name="session">The export.</param>
    public HtmlLayoutWriter(HtmlExportSession session)
    {
        _session = session;

        // The size of a page is that of its deck, which the caller has already loaded; the other limits stop a template that never ends.
        _pipeline = new WebExportPipeline(new WebPipelineOptions { Runtime = session.Options.Runtime, Limits = new WebTemplateLimits { MaxOutputBytes = long.MaxValue } });
        session.Options.Templates.AddTo(_pipeline.Templates);
    }

    /// <summary>Writes the page that has all slides.</summary>
    /// <param name="output">Takes the page.</param>
    /// <param name="ct">Cancels the export.</param>
    public void WritePage(Stream output, CancellationToken ct)
    {
        bool isShow = _session.Options.Layout == HtmlLayout.SlideShow;
        List<KeyValuePair<string, WebValue>> model = Begin(IndexPath, _session.Title, isShow ? "ps-slideshow" : "ps-document", null);
        model.Add(new("groups", Groups(_session.BuildSlides(ct), isShow, ct)));
        End(model, IndexPath, null);
        if (isShow)
        {
            model.Add(new("script", Markup(writer => WriteScript(writer, _session, IndexPath))));
        }

        Render(isShow ? HtmlTemplateSet.SlideShow : HtmlTemplateSet.Document, model, IndexPath, output, ct);
    }

    /// <summary>Writes a page for each slide and one with the table of contents.</summary>
    /// <param name="ct">Cancels the export.</param>
    public void WriteFiles(CancellationToken ct)
    {
        List<KeyValuePair<string, WebValue>> index = Begin(IndexPath, _session.Title, "ps-index", null);
        End(index, IndexPath, null);
        _session.WriteFile(IndexPath, page => Render(HtmlTemplateSet.Index, index, IndexPath, page, ct), ct);
        foreach (RenderedSlide slide in _session.BuildSlides(ct))
        {
            WriteSlide(slide, ct);
        }
    }

    /// <summary>Writes the script of the slide show.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="session">The export.</param>
    /// <param name="pagePath">The path of the page.</param>
    internal static void WriteScript(HtmlWriter writer, HtmlExportSession session, string pagePath)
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

    /// <summary>Makes a value of markup that the export itself writes.</summary>
    /// <param name="write">Writes it.</param>
    internal static WebValue Markup(Action<HtmlWriter> write)
    {
        using var output = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        using (var writer = new HtmlWriter(output))
        {
            write(writer);
        }

        return WebValue.Trusted(new TrustedHtml(output.ToString()));
    }

    private void WriteSlide(RenderedSlide slide, CancellationToken ct)
    {
        SlideEntry entry = slide.Entry;
        string path = entry.Anchor + ".html";
        int index = entry.PageIndex;
        _session.Fonts.BeginPage();
        List<KeyValuePair<string, WebValue>> model = Begin(path, entry.Title + " - " + _session.Title, "ps-single", entry);
        model.Add(new("first", Href(0)));
        model.Add(new("previous", index > 0 ? Href(index - 1) : WebValue.Null));
        model.Add(new("next", index < _session.Slides.Count - 1 ? Href(index + 1) : WebValue.Null));
        model.Add(new("index", WebValue.From(IndexPath)));
        model.Add(new("groups", Groups([slide], isShow: false, ct)));
        End(model, path, entry);
        _session.WriteFile(path, page => Render(HtmlTemplateSet.Slide, model, path, page, ct), ct);
    }

    // The parts are made in the order of the page, because a hook, a file name or a font may depend on what came before.
    private List<KeyValuePair<string, WebValue>> Begin(string pagePath, string title, string bodyClass, SlideEntry? slide)
    {
        return
        [
            new("title", WebValue.From(title)),
            new("deckTitle", WebValue.From(_session.Title)),
            new("description", WebValue.From(_session.Description)),
            new("language", WebValue.From(_session.Language)),
            new("interfaceLanguage", WebValue.From(PageShell.GetInterfaceLanguage(_session))),
            new("generator", WebValue.From(HtmlDocumentHeader.GeneratorContent())),
            new("bodyClass", WebValue.From(bodyClass)),
            new("slideCount", WebValue.From(_session.Slides.Count)),
            new("slides", WebValue.Array(_session.Slides.Select(entry => WebValue.Object(Members(entry))))),
            new("styles", Markup(writer => PageShell.WriteStyles(writer, _session, pagePath))),
            new("start", Markup(writer => _session.Hooks.StartDocument(writer, slide))),
        ];
    }

    private void End(List<KeyValuePair<string, WebValue>> model, string pagePath, SlideEntry? slide)
    {
        model.Add(new("end", Markup(writer => _session.Hooks.EndDocument(writer, slide))));
        model.Add(new("fonts", Markup(writer => _session.Fonts.WriteStyle(writer, pagePath))));
    }

    // SR-WEB-001: slides that follow each other in a section of the deck are in one element.
    private WebValue Groups(IEnumerable<RenderedSlide> slides, bool isShow, CancellationToken ct)
    {
        var groups = new List<WebValue>();
        var open = new List<WebValue>();
        SlideEntry? first = null;
        foreach (RenderedSlide slide in slides)
        {
            if (first is not null && _session.HasSections && !ReferenceEquals(slide.Entry.Slide.Section, first.Slide.Section))
            {
                groups.Add(Group(first, open));
                open.Clear();
                first = null;
            }

            first ??= slide.Entry;
            WebValue html = Markup(writer => _session.SlideWriter.Write(writer, slide, _session.HasSections ? 3 : 2, isShow ? _session.Slides.Count : null, ct));
            open.Add(WebValue.Object([.. Members(slide.Entry), new("html", html)]));
        }

        if (first is not null)
        {
            groups.Add(Group(first, open));
        }

        return WebValue.Array(groups);
    }

    private WebValue Group(SlideEntry first, List<WebValue> slides)
    {
        if (!_session.HasSections)
        {
            return WebValue.Object([new("slides", WebValue.Array(slides))]);
        }

        return WebValue.Object(
        [
            new("id", WebValue.From(PageShell.GetSectionId(first))),
            new("name", WebValue.From(PageShell.GetSectionName(first))),
            new("slides", WebValue.Array(slides)),
        ]);
    }

    private KeyValuePair<string, WebValue>[] Members(SlideEntry slide)
    {
        return Members(_session, slide);
    }

    /// <summary>Gets what every model says about a slide.</summary>
    /// <param name="session">The export.</param>
    /// <param name="slide">The slide.</param>
    internal static KeyValuePair<string, WebValue>[] Members(HtmlExportSession session, SlideEntry slide)
    {
        return
        [
            new("title", WebValue.From(slide.Title)),
            new("number", WebValue.From(slide.Position)),
            new("ref", WebValue.From(slide.Reference)),
            new("href", WebValue.From(session.Links.GetPageHref(slide.PageIndex))),
        ];
    }

    private WebValue Href(int pageIndex)
    {
        return WebValue.From(_session.Links.GetPageHref(pageIndex));
    }

    private void Render(string key, List<KeyValuePair<string, WebValue>> model, string pagePath, Stream output, CancellationToken ct)
    {
        using var writer = new StreamWriter(output, s_utf8, 16 * 1024, leaveOpen: true) { NewLine = "\n" };
        _pipeline.RenderTemplate(key, WebValue.Object(model), pagePath, writer, ct);
    }
}
