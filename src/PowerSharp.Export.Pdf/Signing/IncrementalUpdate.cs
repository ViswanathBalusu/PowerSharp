// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Export.Pdf.Writer;

namespace PowerSharp.Export.Pdf.Signing;

/// <summary>
/// One incremental update of a finished file (ISO 32000-2 section 7.5.6): new objects and new versions of old ones, and a cross-reference section of the
/// style of the file, with <c>/Prev</c>. Only the signatures of levels B-LT and B-LTA have updates (spec 27 FR-PDF-039).
/// </summary>
internal sealed class IncrementalUpdate : IDisposable
{
    private readonly PdfRevision _previous;
    private readonly CountingOutput _output;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="file">The file; the update is written at its end.</param>
    /// <param name="previous">The file up to here.</param>
    public IncrementalUpdate(Stream file, PdfRevision previous)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(previous);
        _previous = previous;
        _output = new CountingOutput(file, start: file.Length);
        Objects = new PdfObjectWriter(_output, previous.ObjectCount) { EncryptionHook = previous.Encryption };
        Streams = new PdfStreamWriter(Objects, previous.CompressionLevel);
    }

    /// <summary>Gets the object layer. A number below that of the previous revision replaces the object.</summary>
    public PdfObjectWriter Objects { get; }

    /// <summary>Gets the writer of streams.</summary>
    public PdfStreamWriter Streams { get; }

    /// <summary>Writes the cross-reference section and the trailer.</summary>
    /// <param name="revisionId">16 bytes that differ from those of every other revision, the second half of the file identifier.</param>
    /// <returns>The file with the update.</returns>
    public PdfRevision Finish(ReadOnlySpan<byte> revisionId)
    {
        int stream = _previous.HasCrossReferenceStream ? Objects.AllocateObjectNumber() : 0;
        long start = _output.Position;
        List<(int First, int Count)> sections = FindSections(stream);
        if (stream != 0)
        {
            CrossReferenceStream.WriteUpdate(Objects, Streams, stream, sections, _previous.FileId.Span, revisionId, _previous.InfoObject, _previous.EncryptObject, _previous.CrossReferenceOffset);
        }
        else
        {
            CrossReferenceTable.WriteUpdate(Objects, sections);
            PdfValueWriter values = Objects.Values;
            _output.Write("trailer\n"u8);
            values.BeginDictionary();
            PdfFileStructure.WriteTrailerEntries(values, Objects.ObjectCount, _previous.FileId.Span, _previous.InfoObject, _previous.EncryptObject, revisionId);
            values.WriteName("Prev"u8);
            values.WriteInteger(_previous.CrossReferenceOffset);
            values.EndDictionary();
            values.WriteLineFeed();
        }

        _output.Write("startxref\n"u8);
        Objects.Values.WriteInteger(start);
        Objects.Values.WriteLineFeed();
        _output.Write("%%EOF\n"u8);
        _output.Flush();
        return _previous with { ObjectCount = Objects.ObjectCount, CrossReferenceOffset = start };
    }

    /// <summary>Returns the buffers.</summary>
    public void Dispose()
    {
        Streams.Dispose();
        _output.Dispose();
    }

    // The runs of object numbers that the update has.
    private List<(int First, int Count)> FindSections(int stream)
    {
        var sections = new List<(int First, int Count)>();
        for (int number = 1; number < Objects.ObjectCount; number++)
        {
            if (number != stream && !Objects.IsWritten(number))
            {
                if (number >= _previous.ObjectCount)
                {
                    throw new InvalidOperationException("An object of the update has a number and was never written.");
                }

                continue;
            }

            if (sections is [.., var last] && last.First + last.Count == number)
            {
                sections[^1] = (last.First, last.Count + 1);
            }
            else
            {
                sections.Add((number, 1));
            }
        }

        return sections;
    }
}
