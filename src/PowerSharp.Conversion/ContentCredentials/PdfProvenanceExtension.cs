// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Export.Pdf;
using PowerSharp.Provenance.Embedding;

namespace PowerSharp.Conversion;

/// <summary>Reserves the space for a C2PA manifest store in a PDF while it is exported (T40.23.02). When the PDF is complete, <see cref="Reserved"/> signs it.</summary>
/// <param name="reserve">Prepares the manifest. It gets the digest of what the PDF has so far.</param>
/// <param name="inner">The extension of the caller, which runs first.</param>
/// <param name="isRequired">Whether the export fails when the profile allows no associated files. Otherwise nothing is reserved.</param>
internal sealed class PdfProvenanceExtension(Func<ReadOnlyMemory<byte>, ReservedManifest> reserve, IPdfExportExtension? inner, bool isRequired) : IPdfExportExtension
{
    internal const string PdfMediaType = "application/pdf";

    // C2PA 2.x, "Embedding manifests into PDFs": the values of /AFRelationship and /Subtype. The chapter does not state them.
    private const string Relationship = "C2PA_Manifest";
    private const string MediaType = "application/c2pa";

    /// <summary>Gets the manifest that waits for the file, or <see langword="null"/> when there is no place for one.</summary>
    internal ReservedManifest? Reserved { get; private set; }

    /// <inheritdoc/>
    public void OnFinishDocument(PdfExtensionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        inner?.OnFinishDocument(context);
        if (!context.AllowsAssociatedFiles && !isRequired)
        {
            return;
        }

        Reserved = reserve(context.ContentDigestSha256.ToArray());
        context.ReserveAssociatedFile("content_credential.c2pa", MediaType, Reserved.Placeholder, Relationship, "The signed C2PA manifest of this file.");
    }
}
