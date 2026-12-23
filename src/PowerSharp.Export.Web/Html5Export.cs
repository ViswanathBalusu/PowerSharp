// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Export.Web.Html5;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Web;

/// <summary>Export of a deck as a page that plays it: with transitions, animations, triggers, links and media (spec 30 section 3.4).</summary>
/// <remarks>All text of the deck is escaped, and no script comes from the deck. The page needs no network. Without its script it shows every slide in its last state.</remarks>
#pragma warning disable RS0026 // spec 30 section 3.4: both overloads take optional options and a token
public static class Html5Export
{
    /// <summary>Writes a presentation as <c>index.html</c>, with files beside it when the options say so.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="output">Receives the files.</param>
    /// <param name="options">The options; <see langword="null"/> for the defaults.</param>
    /// <param name="ct">Cancels the export.</param>
    /// <returns>The result. Its policy is also in the page when the page refers to no file.</returns>
    /// <exception cref="ArgumentException">An option is not allowed.</exception>
    /// <exception cref="WebExportException">The selection has no page (<c>PS3021</c>) or the presentation changed (<c>PS3001</c>).</exception>
    public static WebExportResult SaveAsHtml5(this Presentation presentation, IExportOutput output, Html5ExportOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(output);
        return Html5PageWriter.Export(presentation, output, options ?? new Html5ExportOptions(), ct);
    }

    /// <summary>Writes a presentation as one page that needs no other file.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="singleFile">The stream; it is not closed, and nothing is written to it when the export fails.</param>
    /// <param name="options">The options; <see langword="null"/> for the defaults.</param>
    /// <param name="ct">Cancels the export.</param>
    /// <returns>The result. Its policy is also in the page.</returns>
    /// <exception cref="ArgumentException">The stream is not writable, an option is not allowed, or <see cref="Html5PlayerOptions.ExternalScript"/> asks for a second file.</exception>
    /// <exception cref="WebExportException">The selection has no page (<c>PS3021</c>) or the presentation changed (<c>PS3001</c>).</exception>
    public static WebExportResult SaveAsHtml5(this Presentation presentation, Stream singleFile, Html5ExportOptions? options = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(singleFile);
        if (!singleFile.CanWrite)
        {
            throw new ArgumentException("The stream is not writable.", nameof(singleFile));
        }

        return Html5PageWriter.Export(presentation, singleFile, options ?? new Html5ExportOptions(), ct);
    }
}
