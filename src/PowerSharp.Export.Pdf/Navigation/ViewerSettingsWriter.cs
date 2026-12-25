// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Pdf.Writer;

namespace PowerSharp.Export.Pdf.Navigation;

/// <summary>How viewers open the document (spec 27 FR-PDF-254, FR-PDF-255).</summary>
internal static class ViewerSettingsWriter
{
    /// <summary>Adds the page mode and the open action to the entries of the catalog.</summary>
    /// <param name="catalog">The entries, with the outline already set.</param>
    /// <param name="mode">The page mode of the options.</param>
    /// <param name="firstSlidePage">The first page of a slide layout, or none for notes and handouts.</param>
    /// <returns>The entries.</returns>
    public static PdfCatalogEntries Apply(PdfCatalogEntries catalog, PdfPageMode mode, PageDestination firstSlidePage)
    {
        return catalog with
        {
            PageMode = mode switch
            {
                PdfPageMode.UseNone => CatalogPageMode.UseNone,
                PdfPageMode.UseOutlines => CatalogPageMode.UseOutlines,
                PdfPageMode.FullScreen => CatalogPageMode.FullScreen,
                _ => catalog.Outlines != 0 ? CatalogPageMode.UseOutlines : CatalogPageMode.Unspecified,
            },
            OpenAction = firstSlidePage,
            SinglePage = firstSlidePage.Page != 0,
        };
    }
}
