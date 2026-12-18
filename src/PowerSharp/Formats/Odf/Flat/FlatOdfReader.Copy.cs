// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Formats.Odf.Flat;

/// <summary>The copy of the elements of a flat file into the virtual parts.</summary>
internal sealed partial class FlatOdfReader
{
    // White space between a start tag and its first child is held back until the first child is known; more than this much is written at once.
    private const int MaxHeldWhitespace = 64 * 1024;

    // The size of the pieces in which text is copied, in characters.
    private const int TextChunk = 4096;

    private static bool IsOffice(XmlReader reader, string localName)
    {
        return reader.NamespaceURI == OfficeNamespace && reader.LocalName == localName;
    }

    // Copies the element that the reader is on, with everything in it, to the outputs; the reader ends on its end element. The start tag is written
    // when the first child is known: an office:binary-data or office:document child is replaced by an xlink:href on the start tag.
    private void CopyElement(XmlReader reader, FlatOdfPartOutput[] targets, DocumentState state)
    {
        state.Observe(reader);
        var start = FlatElementStart.Capture(reader);
        if (reader.IsEmptyElement)
        {
            WriteStart(targets, start);
            WriteEnd(targets);
            return;
        }

        bool started = false;
        string? heldWhitespace = null;
        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    if (IsOffice(reader, "binary-data"))
                    {
                        AttachBinary(reader, started ? null : start, start.LocalName, state);
                        started = StartNow(targets, start, started, ref heldWhitespace, discardHeld: true);
                        break;
                    }

                    if (IsOffice(reader, "document"))
                    {
                        AttachSubdocument(reader, started ? null : start, state);
                        started = StartNow(targets, start, started, ref heldWhitespace, discardHeld: true);
                        break;
                    }

                    started = StartNow(targets, start, started, ref heldWhitespace, discardHeld: false);
                    CopyElement(reader, targets, state);
                    break;
                case XmlNodeType.Whitespace:
                case XmlNodeType.SignificantWhitespace:
                    if (started)
                    {
                        WriteString(targets, reader.Value);
                    }
                    else
                    {
                        heldWhitespace = (heldWhitespace ?? string.Empty) + reader.Value;
                        if (heldWhitespace.Length > MaxHeldWhitespace)
                        {
                            started = StartNow(targets, start, started, ref heldWhitespace, discardHeld: false);
                        }
                    }

                    break;
                case XmlNodeType.Text:
                case XmlNodeType.CDATA:
                    started = StartNow(targets, start, started, ref heldWhitespace, discardHeld: false);
                    CopyText(reader, targets);
                    break;
                case XmlNodeType.EndElement:
                    _ = StartNow(targets, start, started, ref heldWhitespace, discardHeld: false);
                    WriteEnd(targets);
                    return;
                default:
                    // Comments and processing instructions carry nothing the mapping reads.
                    break;
            }
        }
    }

    // Writes the start tag (and the white space held back) unless that was done; returns true, the new value of "started". With discardHeld the
    // held white space is dropped: it only separated the start tag from the child that became an attribute.
    private static bool StartNow(FlatOdfPartOutput[] targets, FlatElementStart start, bool started, ref string? heldWhitespace, bool discardHeld)
    {
        if (!started)
        {
            WriteStart(targets, start);
            if (heldWhitespace is not null && !discardHeld)
            {
                WriteString(targets, heldWhitespace);
            }
        }

        heldWhitespace = null;
        return true;
    }

    private static void WriteStart(FlatOdfPartOutput[] targets, FlatElementStart start)
    {
        foreach (FlatOdfPartOutput target in targets)
        {
            target.WriteStart(start);
        }
    }

    private static void WriteEnd(FlatOdfPartOutput[] targets)
    {
        foreach (FlatOdfPartOutput target in targets)
        {
            target.WriteEnd();
        }
    }

    private static void WriteString(FlatOdfPartOutput[] targets, string text)
    {
        foreach (FlatOdfPartOutput target in targets)
        {
            target.WriteString(text);
        }
    }

    // Copies the text of the current text node in pieces, so that a very long text is never one string. A high surrogate at the end of a piece waits
    // for its low surrogate in the next one.
    private void CopyText(XmlReader reader, FlatOdfPartOutput[] targets)
    {
        if (!reader.CanReadValueChunk)
        {
            WriteString(targets, reader.Value);
            return;
        }

        char[] buffer = ArrayPool<char>.Shared.Rent(TextChunk + 1);
        try
        {
            int carried = 0;
            while (true)
            {
                // A text node can be as large as the part limit allows, and the XML reader counts nodes, not pieces of one.
                _chunks.Tick();
                int read = reader.ReadValueChunk(buffer, carried, TextChunk);
                if (read == 0)
                {
                    return;
                }

                int total = carried + read;
                carried = char.IsHighSurrogate(buffer[total - 1]) ? 1 : 0;
                foreach (FlatOdfPartOutput target in targets)
                {
                    target.WriteChars(buffer, 0, total - carried);
                }

                if (carried == 1)
                {
                    buffer[0] = buffer[total - 1];
                }
            }
        }
        finally
        {
            ArrayPool<char>.Shared.Return(buffer);
        }
    }

    // Decodes the office:binary-data element that the reader is on into a blob and, when the parent's start tag is still to be written, puts the
    // blob's package path into its xlink:href.
    private void AttachBinary(XmlReader reader, FlatElementStart? parent, string parentLocalName, DocumentState state)
    {
        DiagnosticLocation? location = Locate(reader);
        Base64BlobResult blob = Base64BlobDecoder.Decode(reader, _blobs, _scope, _odp);
        switch (blob.Status)
        {
            case Base64BlobStatus.Stored:
                FlatResourceKind kind = FlatOdfResourceNames.KindOf(parentLocalName);
                string path = state.Register(kind, blob);
                parent?.SetAttribute("xlink", XlinkNamespace, "href", kind == FlatResourceKind.Object ? FlatOdfResourceNames.ObjectLink(path) : path);
                break;
            case Base64BlobStatus.Invalid:
                ReportInvalidBinary(parentLocalName, location);
                break;
            default:
                break;
        }
    }

    // Splits the inline office:document that the reader is on into a subdocument and, when the parent's start tag is still to be written, links it
    // as ./Object n, the way the draw:object of a package refers to its directory.
    private void AttachSubdocument(XmlReader reader, FlatElementStart? parent, DocumentState state)
    {
        DiagnosticLocation? location = Locate(reader);
        _odp.RequireSubdocumentDepth(_scope.Diagnostics, state.Level + 1, location);
        using DepthScope depth = _scope.Budget.EnterDepth(LimitIds.MaxEmbeddedPackageDepth, location);
        FlatOdfDocument document = SplitDocument(reader, state.Level + 1);
        string path = state.NextObjectPath();
        state.Subdocuments.Add(new FlatOdfSubdocument(path, document.MediaType, document));
        parent?.SetAttribute("xlink", XlinkNamespace, "href", FlatOdfResourceNames.ObjectLink(path));
    }
}
