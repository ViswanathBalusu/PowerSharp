// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Export.Web.Html;
using PowerSharp.Export.Web.Html5;
using PowerSharp.Export.Web.Layouts;

namespace PowerSharp.Export.Web.Tests.Templates;

/// <summary>The page of the HTML5 export written element by element, as the export did before it had templates (T30.17.01). The templates must give the same bytes.</summary>
internal static class DirectHtml5Writer
{
    private const string IndexPath = "index.html";

    // The first line of the head, after which the policy is written: it counts for what comes after it.
    private static readonly byte[] s_headStart = Encoding.UTF8.GetBytes("<meta charset=\"utf-8\">\n");

    /// <summary>Writes the page.</summary>
    public static byte[] WritePage(HtmlExportSession session, Html5Show player, Html5ExportOptions options, CancellationToken ct)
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
                _ = writer.JsonScript("ps-timeline", player.Document.ToJson()).NewLine();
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
