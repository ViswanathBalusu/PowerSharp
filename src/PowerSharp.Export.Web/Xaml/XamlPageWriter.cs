// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Threading;
using PowerSharp.Export.Xps;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Graphics;

namespace PowerSharp.Export.Web;

/// <summary>Writes a slide as a WPF canvas with the writers of the XPS export (T30.24.01, FR-WEB-280, FR-WEB-281).</summary>
internal static class XamlPageWriter
{
    /// <summary>Writes the markup of a page.</summary>
    /// <param name="rendition">The export, which collects the fonts and images of the page.</param>
    /// <param name="list">What the page shows.</param>
    /// <param name="language">The language of the deck, or <see langword="null"/> when it has no valid one.</param>
    /// <param name="ct">Cancels the work.</param>
    /// <returns>The markup, in which the files are not named yet.</returns>
    public static XpsHeldPage Write(XpsRendition rendition, DisplayList list, string? language, CancellationToken ct)
    {
        using var markup = new MemoryStream();
        var brushes = XpsPageBrushResources.ScanXaml(list, paint => XpsRasterIslandWriter.NeedsPaint(rendition, list, paint, 0));
        using (var page = FixedPageWriter.BeginXaml(
            list.PageSize.Width,
            list.PageSize.Height,
            language,
            markup,
            (xml, ns) => _ = brushes.Write(xml, ns, list, rendition.Write, rendition.ResolveTile)))
        {
            new XpsPageEmitter(page, rendition.Write, resources: brushes, images: rendition.ResolveTile) { Rendition = rendition }.EmitPage(list, ct);
            page.Complete();
        }

        return rendition.Hold(markup, dictionary: null);
    }
}
