// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Export.Svg.Text;
using PowerSharp.Export.Web.Html;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Web.Fonts;

/// <summary>
/// The fonts of the inline SVG slides of an export (T30.05.01, FR-WEB-070 to FR-WEB-073): one registry for all slides, so that a face is declared once and
/// its subset holds the characters of every slide. A page declares its fonts at its end.
/// </summary>
internal sealed class PageFontCollector
{
    private readonly HtmlExportSession _session;
    private readonly FontFaceWriter _writer;
    private readonly List<SvgFontFace> _onPage = [];

    /// <summary>Creates the collector of an export.</summary>
    /// <param name="session">The export.</param>
    /// <param name="hook">Says which faces are not carried.</param>
    public PageFontCollector(HtmlExportSession session, FontHookInvoker hook)
    {
        _session = session;
        Faces = new SvgFontFaces("ps-", SvgSlideWriterMode(session), session.Reporter, shared: false, byName: hook.IsNamed);
        _writer = new FontFaceWriter(session);
    }

    /// <summary>Gets the registry that the slides are written with.</summary>
    public SvgFontFaces Faces { get; }

    /// <summary>Gets the faces of the current page in the order of first use.</summary>
    public IReadOnlyList<SvgFontFace> PageFaces => _onPage;

    /// <summary>Starts a page of an export with several.</summary>
    public void BeginPage()
    {
        _onPage.Clear();
    }

    /// <summary>Notes the faces of the slide that was just written.</summary>
    public void CollectSlide()
    {
        foreach (SvgFontFace face in Faces.Fonts)
        {
            if (Faces.IsOnPage(face) && !_onPage.Contains(face))
            {
                _onPage.Add(face);
            }
        }
    }

    /// <summary>Gets the rules of the faces of the page and what each of them loads.</summary>
    public (string Rules, IReadOnlyList<(string Family, IReadOnlyList<(string Url, string Format)> Sources)> Faces) GetFaces(string pagePath)
    {
        return _onPage.Count == 0 ? (string.Empty, []) : (_writer.GetRules(_onPage, pagePath), [.. _writer.GetSources(_onPage, pagePath)]);
    }

    /// <summary>Writes the <c>style</c> element with the faces of the page, or nothing.</summary>
    /// <remarks>
    /// HTML allows a <c>style</c> element only in the head, and the faces are known only after the last slide (FR-WEB-070). A picture may hold one anywhere, so it stands in a picture that shows nothing.
    /// </remarks>
    public void WriteStyle(HtmlWriter writer, string pagePath)
    {
        string rules = _onPage.Count == 0 ? string.Empty : _writer.GetRules(_onPage, pagePath);
        if (rules.Length != 0)
        {
            _ = writer.StartElement("svg").Attribute("aria-hidden", "true").Attribute("display", "none");

            // In a picture the browser reads references in a style sheet, so none may be there: the escapes of CSS say the same.
            _ = _session.Csp.WriteInlineStyle(writer, rules.Replace("&", "\\26 ", StringComparison.Ordinal).Replace("<", "\\3c ", StringComparison.Ordinal));
            _ = writer.EndElement().NewLine();
        }
    }

    /// <summary>Tells whether the resource policy leaves out every file of a face.</summary>
    public bool IsIgnored(FontFace face)
    {
        return _writer.IsIgnored(face);
    }

    /// <summary>Writes the font files, once every slide has been written.</summary>
    public void WriteFiles(CancellationToken ct)
    {
        _writer.WriteFiles(ct);
    }

    private static Svg.SvgFontMode SvgSlideWriterMode(HtmlExportSession session)
    {
        return Visual.SvgSlideWriter.GetOptions(session.Options).Fonts;
    }
}
