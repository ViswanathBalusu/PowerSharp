// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using PowerSharp.Objects;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Shapes;

namespace PowerSharp.Export.Pdf.Attachments;

/// <summary>
/// Maps the embedded OLE objects of slides to files of the PDF (spec 27 FR-PDF-295, FR-PDF-403, section 6.14). A payload that several frames
/// show is one file, which the pages of all of them list when the file is an associated one.
/// </summary>
/// <param name="files">The writer of the files.</param>
/// <param name="associated">Whether the files are associated files: in PDF 2.0 and PDF/A.</param>
internal sealed class EmbeddedFilesWriter(AssociatedFileWriter files, bool associated)
{
    private readonly Dictionary<BlobId, AssociatedFilePayload> _payloads = [];

    /// <summary>Adds the embedded objects of a slide that a page shows.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="pageIndex">The zero-based index of the page.</param>
    /// <returns>The frames that have a file, each with the object number of its file specification.</returns>
    public IReadOnlyList<(OleObjectFrame Frame, int File)> Add(Slide slide, int pageIndex)
    {
        var added = new List<(OleObjectFrame, int)>();
        foreach (Shape shape in slide.Shapes.Descendants())
        {
            if (shape is not OleObjectFrame { Source: EmbeddedOle { Data: { } data } } frame)
            {
                continue;
            }

            if (!_payloads.TryGetValue(data.Data, out AssociatedFilePayload? payload))
            {
                _payloads.Add(data.Data, payload = Describe(slide, frame, data));
            }

            added.Add((frame, associated ? files.Add(payload, pageIndex) : files.Add(payload)));
        }

        return added;
    }

    private AssociatedFilePayload Describe(Slide slide, OleObjectFrame frame, OleEmbeddedData data)
    {
        using Stream native = data.OpenNativeData();
        var bytes = new MemoryStream();
        native.CopyTo(bytes);

        // The name of the file comes from the deck: only its last part is used.
        string? name = data.FileName;
        name = name?[(name.AsSpan().LastIndexOfAny('/', '\\') + 1)..];
        name = string.IsNullOrWhiteSpace(name) ? null : name;
        (string mediaType, string extension) = OleMediaTypes.Get(data.Package is null ? frame.ProgId : "Package", name);
        string description = string.Create(CultureInfo.InvariantCulture, $"slide {slide.Number}, {frame.Name}");
        return new AssociatedFilePayload(name, mediaType, bytes.ToArray(), PdfAfRelationship.Data, description)
        {
            Extension = extension,
            IsAssociated = associated,
        };
    }
}
