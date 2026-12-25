// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Export.Pdf;
using PowerSharp.Provenance.Embedding;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Signing;

namespace PowerSharp.Conversion;

/// <summary>
/// Exports a presentation to a PDF file with a signed C2PA manifest in it (spec 40 FR-ENH-161, T40.23.02): an associated file of the document whose relationship is <c>C2PA_Manifest</c>. The
/// data hash covers every byte of the PDF except those of the manifest.
/// </summary>
public static class PdfProvenance
{
    /// <summary>Exports a presentation and signs the PDF.</summary>
    /// <param name="presentation">The presentation. It is not changed.</param>
    /// <param name="output">Receives the PDF. It is not closed.</param>
    /// <param name="pdf">The options of the export, or <see langword="null"/> for the default ones. An extension in them runs first.</param>
    /// <param name="manifest">What the manifest says. Its data hash is added here.</param>
    /// <param name="signer">Signs the claim; the library never sees the key.</param>
    /// <param name="options">The options of the manifest, or <see langword="null"/> for the default ones.</param>
    /// <param name="cancellationToken">The token that cancels the export.</param>
    /// <returns>The result of the export.</returns>
    /// <exception cref="ArgumentNullException">An argument that is needed is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The PDF would be encrypted, so that nobody could check the manifest without the password, or it would have a signature of its own, which the manifest would break. Sign the finished
    /// file with a <see cref="SidecarWriter"/> instead.
    /// </exception>
    /// <exception cref="PdfExportException">The profile allows no associated files, as PDF/A-1, PDF/A-2 and PDF/A-4 without f do not (<c>PS2726</c>), or the export failed for another reason.</exception>
    /// <exception cref="InvalidOperationException">The manifest breaks a rule of C2PA or is larger than the limit, or the signer or the time-stamp client gave something unusable.</exception>
    public static PdfExportResult Export(
        Presentation presentation, Stream output, PdfExportOptions? pdf, ProvenanceManifest manifest, IProvenanceSigner signer, ProvenanceEmbeddingOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(signer);
        pdf ??= new PdfExportOptions();
        options ??= ProvenanceEmbeddingOptions.Default;
        options.Validate();
        if (!CanEmbed(pdf))
        {
            throw new ArgumentException("A PDF that is encrypted or has a signature takes no manifest. Write a sidecar for it.", nameof(pdf));
        }

        var extension = new PdfProvenanceExtension(_ => new ReservedManifest(manifest, signer, PdfProvenanceExtension.PdfMediaType, options), pdf.Extension, isRequired: true);
        using var file = new MemoryStream();
        PdfExportResult result = presentation.SaveAsPdf(file, pdf with { Extension = extension }, cancellationToken);
        Span<byte> content = file.GetBuffer().AsSpan(0, checked((int)file.Length));
        extension.Reserved!.Complete(content);
        output.Write(content);
        return result;
    }

    internal static bool CanEmbed(PdfExportOptions pdf)
    {
        return pdf.Encryption is null && pdf.Signature is null;
    }
}
