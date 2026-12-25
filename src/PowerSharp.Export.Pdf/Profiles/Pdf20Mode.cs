// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Writer;

namespace PowerSharp.Export.Pdf.Profiles;

/// <summary>
/// What the version of a file changes in how it is written (spec 27 FR-PDF-440, FR-PDF-443; ISO 32000-2). Every writer asks here instead of comparing version numbers.
/// </summary>
/// <param name="Major">The major version, 1 or 2.</param>
/// <param name="Minor">The minor version.</param>
/// <param name="PdfAPart">The part of ISO 19005 that the file claims, or 0.</param>
internal readonly record struct Pdf20Mode(int Major, int Minor, int PdfAPart)
{
    /// <summary>Gets the mode of a file.</summary>
    /// <param name="settings">The settings of its writer.</param>
    public static Pdf20Mode Of(PdfDocumentWriterSettings settings)
    {
        return new Pdf20Mode(settings.MajorVersion, settings.MinorVersion, settings.Xmp?.Identification?.PdfAPart ?? 0);
    }

    /// <summary>Gets a value indicating whether the file is PDF 2.0.</summary>
    public bool IsPdf20 => Major >= 2;

    /// <summary>Gets the spelling of dates: PDF 2.0 drops the apostrophe after the minutes.</summary>
    public PdfDateForm DateForm => IsPdf20 ? PdfDateForm.Pdf2 : PdfDateForm.Pdf1;

    /// <summary>Gets the keys of the information dictionary; ISO 32000-2 section 14.3.3 deprecates all but the dates.</summary>
    public PdfInformationKeys InformationKeys => InfoDictionaryWriter.KeysFor(Major, PdfAPart == 4);

    /// <summary>Gets a value indicating whether the file has an information dictionary: PDF/A-4 allows one only beside a <c>/PieceInfo</c> of the catalog, which no file has (ISO 19005-4 section 6.1.3).</summary>
    public bool HasInformation => PdfAPart != 4;

    /// <summary>Gets a value indicating whether structure elements name the namespace of their type and have the types of PDF 2.0.</summary>
    public bool HasStructureNamespaces => IsPdf20;

    /// <summary>Gets a value indicating whether destinations also name a structure element (ISO 32000-2 section 12.3.2.3), which PDF/UA-2 asks for.</summary>
    public bool HasStructureDestinations => IsPdf20;

    /// <summary>Gets a value indicating whether structure elements can have associated files (ISO 32000-2 section 14.13.5).</summary>
    public bool HasElementFiles => IsPdf20;

    /// <summary>Gets a value indicating whether link annotations may have <c>/QuadPoints</c>: PDF 1.6 or later, not PDF/A-1 (FR-PDF-235).</summary>
    public bool HasQuadPoints => (IsPdf20 || Minor >= 6) && PdfAPart != 1;
}
