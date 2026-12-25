// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.Export.Pdf;
using PowerSharp.Provenance.Agent;
using PowerSharp.Provenance.Embedding;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Conversion;

/// <summary>
/// An output that signs each file with what the operation <c>addProvenance</c> stated about the deck (spec 40 FR-ENH-160, FR-ENH-161, T40.23.05): the manifest goes into JPEG, PNG and PDF
/// files, and every other file gets a sidecar next to it.
/// </summary>
/// <remarks>
/// A file is signed when the next one begins or in <see cref="Complete"/>, and not when it is closed: an export that fails closes its file too, and nobody should sign the half of one.
/// </remarks>
internal sealed class SealedOutput : IExportOutput
{
    private readonly Presentation _presentation;
    private readonly DeckSealer _sealer;
    private readonly IExportOutput _output;
    private readonly List<PendingFile> _pending = [];
    private readonly HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase);
    private PdfProvenanceExtension? _extension;

    private SealedOutput(Presentation presentation, DeckSealer sealer, IExportOutput output)
    {
        _presentation = presentation;
        _sealer = sealer;
        _output = output;
    }

    /// <summary>Makes the output of a deck that is signed.</summary>
    /// <param name="presentation">The deck.</param>
    /// <param name="output">Where the files go.</param>
    /// <returns>The output, or <see langword="null"/> when no operation asked for signed files.</returns>
    internal static SealedOutput? For(Presentation presentation, IExportOutput output)
    {
        return presentation.PackageSealer is DeckSealer sealer ? new SealedOutput(presentation, sealer, output) : null;
    }

    /// <summary>Gives the options of a PDF export the place for the manifest. A PDF that cannot have one gets a sidecar.</summary>
    internal PdfExportOptions Prepare(PdfExportOptions options)
    {
        if (!PdfProvenance.CanEmbed(options))
        {
            return options;
        }

        _extension = new PdfProvenanceExtension(
            digest => _sealer.Reserve(_presentation, PdfProvenanceExtension.PdfMediaType, digest.Span), options.Extension, isRequired: false);
        return options with { Extension = _extension };
    }

    /// <inheritdoc/>
    public Stream CreateFile(string relativePath, string contentType)
    {
        SealClosed();
        var file = new PendingFile(relativePath, contentType);
        _pending.Add(file);
        _ = _names.Add(relativePath);
        return file;
    }

    /// <inheritdoc/>
    public bool Exists(string relativePath)
    {
        return _names.Contains(relativePath) || _output.Exists(relativePath);
    }

    /// <summary>Signs and writes the last files. Call it when the export has succeeded.</summary>
    internal void Complete()
    {
        SealClosed();
        if (_pending.Count > 0)
        {
            throw new InvalidOperationException("The export has left the file '" + _pending[0].Name + "' open.");
        }
    }

    private void SealClosed()
    {
        foreach (PendingFile file in _pending.Where(static file => file.IsClosed).ToList())
        {
            _ = _pending.Remove(file);
            Seal(file);
        }
    }

    private void Seal(PendingFile file)
    {
        Memory<byte> content = file.GetContent();
        if (_extension?.Reserved is { } reserved && file.ContentType == PdfProvenanceExtension.PdfMediaType)
        {
            reserved.Complete(content.Span);
            Write(file.Name, file.ContentType, content.Span);
            return;
        }

        (byte[] result, bool isSidecar) = _sealer.SealExport(_presentation, content);
        if (!isSidecar)
        {
            Write(file.Name, file.ContentType, result);
            return;
        }

        Write(file.Name, file.ContentType, content.Span);

        // Two files that differ in their extension only cannot share the name.
        string name = SidecarWriter.GetFileName(file.Name);
        name = _names.Add(name) ? name : file.Name + SidecarWriter.Extension;
        _ = _names.Add(name);
        Write(name, "application/c2pa", result);
    }

    private void Write(string name, string contentType, ReadOnlySpan<byte> content)
    {
        using Stream stream = _output.CreateFile(name, contentType);
        stream.Write(content);
    }

    private sealed class PendingFile(string name, string contentType) : MemoryStream
    {
        public string Name { get; } = name;

        public string ContentType { get; } = contentType;

        public bool IsClosed { get; private set; }

        public Memory<byte> GetContent()
        {
            // The buffer stays readable after the stream is closed; its length is that of the content.
            byte[] content = ToArray();
            return content;
        }

        protected override void Dispose(bool disposing)
        {
            IsClosed = true;
            base.Dispose(disposing);
        }
    }
}
