// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Web;

/// <summary>Static HTML export of decks and slides (spec 30 section 3.3).</summary>
/// <remarks>All text of the deck is escaped. No script and no address of a resource comes from the deck, and links that would run a program or a macro are left out.</remarks>
#pragma warning disable RS0026 // spec 30 section 3.3: both overloads take optional options and a token
public static class HtmlExport
{
    /// <summary>Writes a presentation as HTML files.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="output">Receives the files; <c>index.html</c> is the first page.</param>
    /// <param name="options">The options; <see langword="null"/> for the defaults.</param>
    /// <param name="ct">Cancels the export.</param>
    /// <returns>The result.</returns>
    /// <exception cref="WebExportException">The selection has no page (<c>PS3021</c>), the presentation changed (<c>PS3001</c>) or a hook threw (<c>PS3005</c>).</exception>
    /// <exception cref="NotSupportedException">An option asks for something that cannot be written yet.</exception>
    public static WebExportResult SaveAsHtml(this Presentation presentation, IExportOutput output, HtmlExportOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(output);
        return HtmlExporter.Export(presentation, output, options ?? new HtmlExportOptions(), ct);
    }

    /// <summary>Writes a presentation as one HTML page that needs no other file.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="singleFile">The stream; it is not closed, and nothing is written to it when the export fails.</param>
    /// <param name="options">The options; <see langword="null"/> for the defaults.</param>
    /// <param name="ct">Cancels the export.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentException">The stream is not writable, or the layout is <see cref="HtmlLayout.SlidePerFile"/>.</exception>
    /// <exception cref="WebExportException">The selection has no page (<c>PS3021</c>), the presentation changed (<c>PS3001</c>) or a hook threw (<c>PS3005</c>).</exception>
    /// <exception cref="NotSupportedException">An option asks for something that cannot be written yet.</exception>
    public static WebExportResult SaveAsHtml(this Presentation presentation, Stream singleFile, HtmlExportOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(singleFile);
        if (!singleFile.CanWrite)
        {
            throw new ArgumentException("The stream is not writable.", nameof(singleFile));
        }

        return HtmlExporter.Export(presentation, singleFile, options ?? new HtmlExportOptions(), ct);
    }

    /// <summary>Gets a slide as an HTML fragment: its section with the style and the fonts that it needs, everything embedded.</summary>
    /// <param name="slide">The slide, part of a presentation.</param>
    /// <param name="options">The options; <see cref="HtmlExportOptions.Layout"/>, <see cref="HtmlExportOptions.Pages"/> and <see cref="HtmlExportOptions.Css"/> are not used.</param>
    /// <returns>The markup.</returns>
    /// <exception cref="ArgumentException">The slide is not part of a presentation.</exception>
    public static string ToHtml(this Slide slide, HtmlExportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(slide);
        Presentation presentation = slide.Presentation ?? throw new ArgumentException("The slide is not part of a presentation.", nameof(slide));
        return HtmlExporter.ToFragment(presentation, slide, options ?? new HtmlExportOptions());
    }
}
