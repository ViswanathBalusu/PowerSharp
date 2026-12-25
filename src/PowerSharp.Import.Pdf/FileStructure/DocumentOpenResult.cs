// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Pdf.Security;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.FileStructure;

/// <summary>
/// An opened PDF file: its objects, what its trailer says, and whether it had to be repaired (spec 31 FR-IMP-054). <see cref="DocumentOpener"/> makes it.
/// </summary>
/// <remarks>Linearized files (ISO 32000-2 annex F) are ordinary files here: the cross-reference sections of both parts are read, and nothing looks at the hint streams (FR-IMP-047).</remarks>
internal sealed class DocumentOpenResult : IDisposable
{
    private readonly RepairState _repair;

    internal DocumentOpenResult(PdfObjectStore store, PdfHeader? header, PdfReference root, PdfDictionary catalog, PdfObject? info, PdfSecurity? security, RepairState repair)
    {
        Store = store;
        Header = header;
        Root = root;
        Catalog = catalog;
        Info = info;
        Security = security;
        _repair = repair;
    }

    /// <summary>Gets the objects of the document.</summary>
    public PdfObjectStore Store { get; }

    /// <summary>Gets the header, or <see langword="null"/> when the file has none.</summary>
    public PdfHeader? Header { get; }

    /// <summary>Gets the reference to the catalog.</summary>
    public PdfReference Root { get; }

    /// <summary>Gets the catalog; its <c>/Pages</c> is a dictionary.</summary>
    public PdfDictionary Catalog { get; }

    /// <summary>Gets the <c>/Info</c> of the trailer, a reference or a dictionary, or <see langword="null"/>.</summary>
    public PdfObject? Info { get; }

    /// <summary>Gets the encryption of the document, or <see langword="null"/> when it is not encrypted.</summary>
    public PdfSecurity? Security { get; }

    /// <summary>
    /// Gets a value that tells whether the cross-reference information was rebuilt, for all objects or for one whose entry was wrong (FR-IMP-046). The second
    /// happens when the object is read, so the value is final when the document was.
    /// </summary>
    public bool Repaired => _repair.Repaired;

    /// <summary>Gets the number of objects that the repair found; 0 without a repair.</summary>
    public int RecoveredCount => _repair.RecoveredCount;

    /// <summary>Clears the file key of an encrypted document; its objects cannot be read after that.</summary>
    public void Dispose()
    {
        Security?.Dispose();
    }
}
