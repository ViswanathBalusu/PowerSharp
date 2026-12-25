// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Export.Pdf.Signing;

/// <summary>What the document writer writes for a signature that is made when the file is complete.</summary>
internal sealed record PdfSignatureFieldSettings
{
    /// <summary>Gets the reason, or <see langword="null"/>.</summary>
    public string? Reason { get; init; }

    /// <summary>Gets the place, or <see langword="null"/>.</summary>
    public string? Location { get; init; }

    /// <summary>Gets the contact information, or <see langword="null"/>.</summary>
    public string? ContactInfo { get; init; }

    /// <summary>Gets the signing time.</summary>
    public DateTimeOffset SigningTime { get; init; }

    /// <summary>Gets the room for the signature in bytes.</summary>
    public int ReservedBytes { get; init; }

    /// <summary>Gets a value indicating whether the file gets a field for a document time-stamp too, which an incremental update signs.</summary>
    public bool HasDocumentTimestamp { get; init; }
}
