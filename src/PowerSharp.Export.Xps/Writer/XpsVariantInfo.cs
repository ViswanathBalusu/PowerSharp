// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Export.Xps.Writer;

/// <summary>What differs between MS XPS 1.0 and OpenXPS (spec 28 section 6.1, FR-XPS-012, FR-XPS-100): the markup of both is otherwise the same.</summary>
/// <param name="MarkupNamespace">The namespace of the fixed payload markup.</param>
/// <param name="RelationshipTypeBase">The start of the relationship types.</param>
/// <param name="DocumentStructureNamespace">The namespace of the document structure part.</param>
/// <param name="PackageMediaType">The media type of the package.</param>
/// <param name="FileExtension">The extension of files, with its period.</param>
internal sealed record XpsVariantInfo(
    string MarkupNamespace,
    string RelationshipTypeBase,
    string DocumentStructureNamespace,
    string PackageMediaType,
    string FileExtension)
{
    private static readonly XpsVariantInfo s_msXps = new(
        "http://schemas.microsoft.com/xps/2005/06",
        "http://schemas.microsoft.com/xps/2005/06",
        "http://schemas.microsoft.com/xps/2005/06/documentstructure",
        "application/vnd.ms-xpsdocument",
        ".xps");

    private static readonly XpsVariantInfo s_openXps = new(
        "http://schemas.openxps.org/oxps/v1.0",
        "http://schemas.openxps.org/oxps/v1.0",
        "http://schemas.openxps.org/oxps/v1.0/documentstructure",
        "application/oxps",
        ".oxps");

    /// <summary>Gets the table of a variant.</summary>
    /// <param name="variant">The variant.</param>
    /// <returns>The table.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The variant is not defined.</exception>
    public static XpsVariantInfo Get(XpsVariant variant)
    {
        return variant switch
        {
            XpsVariant.MsXps => s_msXps,
            XpsVariant.OpenXps => s_openXps,
            _ => throw new ArgumentOutOfRangeException(nameof(variant)),
        };
    }
}
