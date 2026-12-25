// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO.Compression;
using PowerSharp.Export.Pdf.Writer;

namespace PowerSharp.Export.Pdf.Signing;

/// <summary>What an incremental update needs to know of the file that it is appended to.</summary>
internal sealed record PdfRevision
{
    /// <summary>Gets the number of object numbers in use, 0 included.</summary>
    public required int ObjectCount { get; init; }

    /// <summary>Gets the offset of the last cross-reference section.</summary>
    public required long CrossReferenceOffset { get; init; }

    /// <summary>Gets the identifier of the file, which stays.</summary>
    public required ReadOnlyMemory<byte> FileId { get; init; }

    /// <summary>Gets the object number of the information dictionary, or 0.</summary>
    public required int InfoObject { get; init; }

    /// <summary>Gets the object number of the encryption dictionary, or 0.</summary>
    public required int EncryptObject { get; init; }

    /// <summary>Gets what encrypts strings and streams, or <see langword="null"/>.</summary>
    public required IPdfEncryptionHook? Encryption { get; init; }

    /// <summary>Gets a value indicating whether the file has cross-reference streams.</summary>
    public required bool HasCrossReferenceStream { get; init; }

    /// <summary>Gets the catalog.</summary>
    public required PdfCatalogEntries Catalog { get; init; }

    /// <summary>Gets how hard to compress.</summary>
    public required CompressionLevel CompressionLevel { get; init; }
}
