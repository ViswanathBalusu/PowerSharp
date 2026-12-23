// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Formats.Odf.Masters;

/// <summary>Finds the <c>style:page-layout</c> of master pages, notes and handouts and reads the page size it gives.</summary>
internal static class OdfPageLayouts
{
    /// <summary>Finds a page layout, reporting an unknown name (PS2306).</summary>
    /// <param name="document">The context of the document.</param>
    /// <param name="name">The name, or <see langword="null"/>.</param>
    /// <param name="location">Where the reference is, or <see langword="null"/>.</param>
    /// <returns>The <c>style:page-layout-properties</c>, or <see langword="null"/>.</returns>
    public static OdfStyleElement? Find(OdfReadContext document, string? name, DiagnosticLocation? location)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        if (document.Index.TryFindResource(OdfNamespace.Style, "page-layout", name, OdfStyleSource.Styles, out OdfStyleResource resource))
        {
            return resource.Element.FindChild(OdfNamespace.Style, "page-layout-properties");
        }

        document.Scope.Diagnostics.Report(DiagnosticDescriptors.UnresolvedOrDuplicateReference, location, deduplicationKey: "odf.pagelayout:" + name);
        return null;
    }

    /// <summary>Reads the page size, reporting one that the model cannot hold (PS2308).</summary>
    /// <param name="document">The context of the document.</param>
    /// <param name="layout">What <see cref="Find"/> returned.</param>
    /// <param name="location">Where the reference is, or <see langword="null"/>.</param>
    /// <param name="isExtent">Tells whether a side can be that long.</param>
    /// <returns>The size, or <see langword="null"/> when there is no valid one.</returns>
    public static Size2D? ReadSize(OdfReadContext document, OdfStyleElement? layout, DiagnosticLocation? location, Func<Length, bool> isExtent)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(isExtent);
        if (layout is null
            || !OdfLength.TryRead(layout.GetAttribute(OdfNamespace.Fo, "page-width"), document.Scope, "fo:page-width", location, out Length width)
            || !OdfLength.TryRead(layout.GetAttribute(OdfNamespace.Fo, "page-height"), document.Scope, "fo:page-height", location, out Length height))
        {
            return null;
        }

        if (!isExtent(width) || !isExtent(height))
        {
            OdfValueSupport.ReportInvalid(document.Scope, isExtent(width) ? "fo:page-height" : "fo:page-width", location);
            return null;
        }

        return new Size2D(width, height);
    }

    /// <summary>Tells whether a side of a notes page can be that long (<see cref="Presentation.NotesSize"/>).</summary>
    /// <param name="extent">The length.</param>
    /// <returns><see langword="true"/> for a positive length of at most 56 inches.</returns>
    public static bool IsNotesExtent(Length extent)
    {
        return extent.Emu is > 0 and <= SlideSize.MaxExtentEmu;
    }
}
