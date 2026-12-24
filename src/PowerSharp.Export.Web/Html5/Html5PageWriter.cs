// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using PowerSharp.Animation;
using PowerSharp.Export.Web.Html;
using PowerSharp.Export.Web.Layouts;
using PowerSharp.Export.Web.Templating;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Web.Html5;

/// <summary>Writes the page of the HTML5 export with its templates (T30.17.01, T30.14.02, FR-WEB-160, FR-WEB-179, FR-WEB-207): the slides as the document layout has them, the data of the player, and the player.</summary>
internal static class Html5PageWriter
{
    private const string IndexPath = "index.html";

    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Writes the files of an export.</summary>
    public static WebExportResult Export(Presentation presentation, IExportOutput output, Html5ExportOptions options, CancellationToken ct)
    {
        options.Validate();
        bool isSingle = options.Resources == HtmlResourceMode.Embed;
        return Run(presentation, isSingle ? null : output, null, options, (session, player) =>
        {
            byte[] page = WritePage(session, player, options, ct);
            if (!isSingle)
            {
                session.WriteFile(IndexPath, "text/html", page);
                if (options.Player.ExternalScript)
                {
                    session.WriteFile(PlayerScript.FileName, "text/javascript", PlayerScript.Utf8);
                }

                session.Fonts.WriteFiles(ct);
                return session.Complete();
            }

            session.ThrowIfChanged();
            var files = new List<string> { IndexPath };
            Write(IndexPath, "text/html", page);
            if (options.Player.ExternalScript)
            {
                files.Add(PlayerScript.FileName);
                Write(PlayerScript.FileName, "text/javascript", PlayerScript.Utf8);
            }

            return session.Complete() with { Files = files.AsReadOnly() };

            void Write(string path, string contentType, byte[] content)
            {
                using Stream file = output.CreateFile(path, contentType);
                file.Write(content);
                session.Count(content.Length);
            }
        }, ct);
    }

    /// <summary>Writes one page.</summary>
    public static WebExportResult Export(Presentation presentation, Stream output, Html5ExportOptions options, CancellationToken ct)
    {
        options.Validate();
        if (options.Player.ExternalScript)
        {
            throw new ArgumentException("A script beside the page needs an export output, not one stream.", nameof(options));
        }

        string? name = output is FileStream file ? Path.GetFileNameWithoutExtension(file.Name) : null;
        return Run(presentation, null, name, options with { Resources = HtmlResourceMode.Embed }, (session, player) =>
        {
            byte[] page = WritePage(session, player, options, ct);
            session.ThrowIfChanged();
            session.Count(page.Length);
            WebExportResult result = session.Complete();
            output.Write(page);
            return result;
        }, ct);
    }

    /// <summary>Compiles the animations and runs an export of which a function writes the page.</summary>
    internal static WebExportResult Run(
        Presentation presentation, IExportOutput? output, string? name, Html5ExportOptions options, Func<HtmlExportSession, Html5Show, WebExportResult> export, CancellationToken ct)
    {
        (IReadOnlyDictionary<Slide, SlideTimeline> timelines, bool hasCharacterRanges) = Html5Show.Compile(presentation, ct);
        HtmlExportOptions html = options.ToHtml() with { ElementMarkers = hasCharacterRanges ? ElementMarkerLevel.Letter : ElementMarkerLevel.Paragraph };
        return HtmlExporter.Run(presentation, output, name, html, session =>
        {
            var player = new Html5Show(session, options, timelines, ct);
            session.Player = player;
            return export(session, player);
        }, ct);
    }

    // The parts are made in the order of the page, because a hook, a file name or a font may depend on what came before.
    private static byte[] WritePage(HtmlExportSession session, Html5Show player, Html5ExportOptions options, CancellationToken ct)
    {
        List<KeyValuePair<string, WebValue>> model =
        [
            new("title", WebValue.From(session.Title)),
            new("description", WebValue.From(session.Description)),
            new("language", WebValue.From(session.Language)),
            new("interfaceLanguage", WebValue.From(PageShell.GetInterfaceLanguage(session))),
            new("generator", WebValue.From(HtmlDocumentHeader.GeneratorContent())),
            new("slideCount", WebValue.From(session.Slides.Count)),
            new("controls", WebValue.From(options.Player.Controls)),
            new("panel", WebValue.From(session.Options.Notes is { Notes: not HtmlSidePlacement.None } or { Comments: not HtmlSidePlacement.None })),
            new("styles", HtmlLayoutWriter.Markup(writer => PageShell.WriteStyles(writer, session, IndexPath))),
            new("start", HtmlLayoutWriter.Markup(writer => session.Hooks.StartDocument(writer, null))),
        ];
        var slides = new List<WebValue>();
        foreach (RenderedSlide slide in session.BuildSlides(ct))
        {
            WebValue html = HtmlLayoutWriter.Markup(writer => session.SlideWriter.Write(writer, slide, 2, null, ct));
            slides.Add(WebValue.Object([.. HtmlLayoutWriter.Members(session, slide.Entry), new("html", html)]));
        }

        model.Add(new("slides", WebValue.Array(slides)));
        model.Add(new("end", HtmlLayoutWriter.Markup(writer => session.Hooks.EndDocument(writer, null))));
        model.Add(new("fonts", HtmlLayoutWriter.Markup(writer => session.Fonts.WriteStyle(writer, IndexPath))));
        model.Add(new("timeline", WebValue.Json(Encoding.UTF8.GetBytes(player.Document.ToJson()))));
        model.Add(new("script", HtmlLayoutWriter.Markup(writer => WriteScript(writer, session, options))));

        // Known only now: the last state of each slide, and the policy with the hashes of everything in the page.
        model.Add(new("lastState", HtmlLayoutWriter.Markup(writer => WriteLastState(writer, session, player))));
        model.Add(new("policy", HtmlLayoutWriter.Markup(writer => WritePolicy(writer, session))));

        // The size of a page is that of its deck, which the caller has already loaded; the other limits stop a template that never ends.
        var pipeline = new WebExportPipeline(new WebPipelineOptions { Runtime = options.Runtime, Limits = new WebTemplateLimits { MaxOutputBytes = long.MaxValue } });
        options.Templates.AddTo(pipeline.Templates);
        using var page = new MemoryStream();
        using (var writer = new StreamWriter(page, s_utf8, 16 * 1024, leaveOpen: true) { NewLine = "\n" })
        {
            pipeline.RenderTemplate(Html5TemplateSet.Page, WebValue.Object(model), IndexPath, writer, ct);
        }

        return page.ToArray();
    }

    private static void WriteLastState(HtmlWriter writer, HtmlExportSession session, Html5Show player)
    {
        if (player.FinalStyles is { Length: > 0 } styles)
        {
            _ = writer.StartElement("noscript");
            _ = session.Csp.WriteInlineStyle(writer, styles);
            _ = writer.EndElement().NewLine();
        }
    }

    // A page that is opened from a disk has no origin whose files 'self' could allow, so that page leaves the policy to the server.
    private static void WritePolicy(HtmlWriter writer, HtmlExportSession session)
    {
        string policy = session.Csp.Build();
        if (!policy.Contains("'self'", StringComparison.Ordinal))
        {
            _ = writer.StartElement("meta")
                .Attribute("http-equiv", "Content-Security-Policy")
                .Attribute("content", policy + "; base-uri 'none'; form-action 'none'")
                .EndElement()
                .NewLine();
        }
    }

    private static void WriteScript(HtmlWriter writer, HtmlExportSession session, Html5ExportOptions options)
    {
        if (options.Player.ExternalScript)
        {
            session.Csp.Allow(CspDirective.Script, CspSource.Self);
            _ = writer.StartElement("script").UrlAttribute("src", PlayerScript.FileName).EndElement();
        }
        else
        {
            _ = session.Csp.WriteInlineScript(writer, PlayerScript.Text);
        }

        _ = writer.NewLine();
    }
}
