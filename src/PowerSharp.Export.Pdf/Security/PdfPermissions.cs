// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Export.Pdf;

/// <summary>
/// The operations that an encrypted PDF permits to a reader who opened it with the user password (spec 27 section 3.4, FR-PDF-367,
/// SR-PDF-110). Each flag is the value of its bit in the <c>/P</c> entry of the encryption dictionary (ISO 32000-2 table 22).
/// </summary>
[Flags]
public enum PdfPermissions
{
    /// <summary>No operation is permitted.</summary>
    None = 0,

    /// <summary>Print the document (bit 3).</summary>
    Print = 4,

    /// <summary>Modify the contents of the document (bit 4).</summary>
    Modify = 8,

    /// <summary>Copy or otherwise extract text and graphics (bit 5).</summary>
    Copy = 16,

    /// <summary>Add or modify annotations and fill in form fields (bit 6).</summary>
    Annotate = 32,

    /// <summary>Fill in existing form fields (bit 9; revision 3 and later).</summary>
    FillForms = 256,

    /// <summary>Extract text and graphics for accessibility (bit 10; revision 3 and later).</summary>
    ExtractForAccessibility = 512,

    /// <summary>Insert, rotate or delete pages and create bookmarks and thumbnails (bit 11; revision 3 and later).</summary>
    Assemble = 1024,

    /// <summary>Print a faithful high-resolution copy; it has no effect without <see cref="Print"/> (bit 12; revision 3 and later).</summary>
    PrintHighQuality = 2048,

    /// <summary>Every permission.</summary>
    All = Print | Modify | Copy | Annotate | FillForms | ExtractForAccessibility | Assemble | PrintHighQuality,
}
