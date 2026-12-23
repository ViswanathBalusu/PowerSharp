// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using PowerSharp.Animation;
using PowerSharp.Export.Web.Html;
using PowerSharp.Export.Web.Layouts;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Web.Html5;

/// <summary>Writes the page of the HTML5 export (T30.17.01, FR-WEB-160, FR-WEB-179): the slides as the document layout has them, the data of the player, and the player.</summary>
internal static class Html5PageWriter
{
    private const string IndexPath = "index.html";

    // The first line of the head, after which the policy is written: it counts for what comes after it.
    private static readonly byte[] s_headStart = Encoding.UTF8.GetBytes("<meta charset=\"utf-8\">\n");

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

    private static WebExportResult Run(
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

    private static byte[] WritePage(HtmlExportSession session, Html5Show player, Html5ExportOptions options, CancellationToken ct)
    {
        using var page = new MemoryStream();
        using (var writer = new HtmlWriter(page))
        {
            PageShell.Begin(writer, session, IndexPath, session.Title, "ps-html5");
            PageShell.WriteHeader(writer, session);
            _ = PageShell.BeginMain(writer).NewLine();
            _ = writer.StartElement("div")
                .Attribute("class", "ps-show")
                .Attribute("role", "region")
                .Attribute("aria-roledescription", "slide show")
                .Attribute("aria-label", session.Title)
                .Attribute("tabindex", "-1")
                .NewLine();
            _ = writer.StartElement("div").Attribute("class", "ps-stage").NewLine();
            foreach (RenderedSlide slide in session.BuildSlides(ct))
            {
                session.SlideWriter.Write(writer, slide, 2, null, ct);
            }

            _ = writer.EndElement().NewLine();
            _ = writer.StartElement("p").Attribute("class", "ps-status ps-hidden").Attribute("aria-live", "polite").Attribute("aria-atomic", "true").EndElement().NewLine();
            if (HasPanel(session))
            {
                _ = writer.StartElement("div")
                    .Attribute("class", "ps-panel")
                    .Attribute("role", "region")
                    .Attribute("aria-label", "Notes and comments")
                    .Attribute("tabindex", "0")
                    .BooleanAttribute("hidden")
                    .EndElement()
                    .NewLine();
            }

            if (options.Player.Controls)
            {
                WriteControls(writer, session);
            }

            _ = writer.EndElement().NewLine().EndElement().NewLine();
            PageShell.End(writer, session, IndexPath, () =>
            {
                player.Document.Write(writer);
                WriteScript(writer, session, options);
            });
        }

        // Known only now: the last state of each slide, and the policy with the hashes of everything in the page.
        byte[] final = player.FinalStyles is { Length: > 0 } styles
            ? WritePart(writer =>
            {
                _ = writer.StartElement("noscript");
                _ = session.Csp.WriteInlineStyle(writer, styles);
                _ = writer.EndElement().NewLine();
            })
            : [];
        string policy = session.Csp.Build();

        // A page that is opened from a disk has no origin whose files 'self' could allow, so that page leaves the policy to the server.
        byte[] meta = policy.Contains("'self'", StringComparison.Ordinal)
            ? []
            : WritePart(writer => writer.StartElement("meta")
                .Attribute("http-equiv", "Content-Security-Policy")
                .Attribute("content", policy + "; base-uri 'none'; form-action 'none'")
                .EndElement()
                .NewLine());
        ReadOnlySpan<byte> written = page.GetBuffer().AsSpan(0, (int)page.Length);
        int at = written.IndexOf(s_headStart) + s_headStart.Length;
        return [.. written[..at], .. meta, .. final, .. written[at..]];
    }

    private static byte[] WritePart(Action<HtmlWriter> write)
    {
        using var part = new MemoryStream();
        using (var writer = new HtmlWriter(part))
        {
            write(writer);
        }

        return part.ToArray();
    }

    private static bool HasPanel(HtmlExportSession session)
    {
        return session.Options.Notes is { Notes: not HtmlSidePlacement.None } or { Comments: not HtmlSidePlacement.None };
    }

    // The buttons do nothing without the script, which shows them.
    private static void WriteControls(HtmlWriter writer, HtmlExportSession session)
    {
        _ = writer.StartElement("div").Attribute("class", "ps-bar").Attribute("role", "group").Attribute("aria-label", "Slide show controls").BooleanAttribute("hidden");
        PageShell.WriteInterfaceLanguage(writer, session);
        _ = writer.NewLine();
        WriteButton(writer, "previous", "Previous", "M15 5 8 12l7 7");
        WriteButton(writer, "play", "Play", "M8 5v14l11-7z");
        WriteButton(writer, "next", "Next", "m9 5 7 7-7 7");
        WriteButton(writer, "restart", "Restart", "M6 12a6 6 0 1 0 2-4.5M8 3v5h5");
        _ = writer.StartElement("span").Attribute("class", "ps-counter").Attribute("aria-hidden", "true").EndElement().NewLine();
        if (HasPanel(session))
        {
            WriteButton(writer, "notes", "Notes", "M5 4h14v16H5zM8 9h8M8 13h8");
        }

        WriteButton(writer, "full", "Full screen", "M4 9V4h5M15 4h5v5M20 15v5h-5M9 20H4v-5");
        _ = writer.EndElement().NewLine();
    }

    private static void WriteButton(HtmlWriter writer, string action, string label, string icon)
    {
        _ = writer.StartElement("button").Attribute("type", "button").Attribute("data-do", action).Attribute("aria-label", label);
        _ = writer.Raw("<svg viewBox=\"0 0 24 24\" aria-hidden=\"true\" focusable=\"false\"><path d=\"" + icon + "\"/></svg>").EndElement().NewLine();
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
