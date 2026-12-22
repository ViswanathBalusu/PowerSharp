// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Packaging.FlatOpc;

/// <summary>
/// One write of a package as a flat OPC document (spec 06 section 6.14): the envelope, the parts in the order that the save planned, and for each
/// part either its XML element or its base64 text.
/// </summary>
internal sealed class FlatOpcWriteSession
{
    // 57 bytes are 76 base64 characters, so a chunk of whole lines never splits a line.
    private const int BytesPerLine = 57;
    private const int CharsPerLine = 76;
    private const int LinesPerChunk = 256;
    private const string Prefix = "pkg";
    private const string Namespace = FlatOpcReader.PackageNamespace;

    private static readonly SafeXmlReaderOptions s_xmlOptions = new(XmlDtdPolicy.Prohibit, RecoverInvalidCharacters: false);
    private static readonly SafeXmlWriterOptions s_writerOptions = new(WriteDeclaration: false);

    private readonly OpcPackage _package;
    private readonly List<OpcPart> _order;
    private readonly OperationScope _scope;
    private readonly bool _relationshipsFirst;

    public FlatOpcWriteSession(OpcPackage package, List<OpcPart> order, bool relationshipsFirst, OperationScope scope)
    {
        _package = package;
        _order = order;
        _relationshipsFirst = relationshipsFirst;
        _scope = scope;
    }

    // The declaration is written by hand, as Office writes it, because the writer of the safe XML stack writes only the one of OOXML parts.
    private static ReadOnlySpan<byte> Declaration => "<?xml version=\"1.0\" standalone=\"yes\"?>\n"u8;

    /// <summary>Tells whether a content type is an XML media type, the kind of part that a flat document holds as <c>pkg:xmlData</c> (FR-PKG-385).</summary>
    /// <param name="contentType">The content type of a part.</param>
    /// <returns><see langword="true"/> for <c>application/xml</c>, <c>text/xml</c> and the <c>application</c> and <c>text</c> types whose subtype ends with <c>+xml</c>.</returns>
    internal static bool IsXmlContentType(string contentType)
    {
        if (!ContentType.TryParse(contentType, out ContentType parsed))
        {
            return false;
        }

        bool textual = string.Equals(parsed.Type, "application", StringComparison.OrdinalIgnoreCase)
            || string.Equals(parsed.Type, "text", StringComparison.OrdinalIgnoreCase);
        return textual
            && (string.Equals(parsed.Subtype, "xml", StringComparison.OrdinalIgnoreCase) || parsed.Subtype.EndsWith("+xml", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Writes the document to a stream.</summary>
    /// <param name="output">The writable stream; it is neither closed nor sought.</param>
    public void Write(Stream output)
    {
        using ProgressScope progress = _scope.Progress.BeginPhase(ProgressPhase.Writing, 1, null, ProgressUnit.Bytes);
        var counted = new CountingStream(output);
        counted.Write(Declaration);
        CancellationCheckpoint checkpoint = _scope.CreateCheckpoint(1);
        using (XmlWriter writer = SafeXml.CreateWriter(counted, s_writerOptions))
        {
            writer.WriteProcessingInstruction("mso-application", "progid=\"PowerPoint.Show\"");
            writer.WriteWhitespace("\n");
            writer.WriteStartElement(Prefix, "package", Namespace);
            if (_package.Relationships.Count > 0)
            {
                WriteRelationshipsPart(writer, PartName.PackageRelationships, _package.Relationships);
            }

            foreach (OpcPart part in _order)
            {
                checkpoint.Tick();
                if (_relationshipsFirst && part.Relationships.Count > 0)
                {
                    WriteRelationshipsPart(writer, part.Name.GetRelationshipsPartName(), part.Relationships);
                }

                WritePartElement(writer, part.Name.Value, part.ContentType, part.FlatAttributes, () => part.Content.OpenRead(), knownXml: false);
                if (!_relationshipsFirst && part.Relationships.Count > 0)
                {
                    WriteRelationshipsPart(writer, part.Name.GetRelationshipsPartName(), part.Relationships);
                }

                writer.Flush();
                progress.SetCompleted(counted.Written, part.Name.Value);
            }

            writer.WriteWhitespace("\n");
            writer.WriteEndElement();
            writer.Flush();
        }

        progress.SetCompleted(counted.Written);
        progress.Complete();
    }

    // A relationships part is written from the collection, as the ZIP writer does, so a part that lost its relationships has none.
    private void WriteRelationshipsPart(XmlWriter writer, PartName name, RelationshipCollection relationships)
    {
        byte[] content;
        using (var buffer = new MemoryStream())
        {
            _ = RelationshipsWriter.Write(relationships, buffer);
            content = buffer.ToArray();
        }

        WritePartElement(writer, name.Value, ConventionalContentTypes.Relationships, null, () => new MemoryStream(content, writable: false), knownXml: true);
    }

    private void WritePartElement(XmlWriter writer, string name, string contentType, FlatPartAttributes? attributes, Func<Stream> open, bool knownXml)
    {
        writer.WriteWhitespace("\n  ");
        writer.WriteStartElement(Prefix, "part", Namespace);
        writer.WriteAttributeString(Prefix, "name", Namespace, name);
        writer.WriteAttributeString(Prefix, "contentType", Namespace, contentType);
        if (attributes?.Compression is { } compression)
        {
            writer.WriteAttributeString(Prefix, "compression", Namespace, compression);
        }

        if (attributes?.Padding is { } padding)
        {
            writer.WriteAttributeString(Prefix, "padding", Namespace, padding);
        }

        writer.WriteWhitespace("\n    ");
        if (knownXml || (IsXmlContentType(contentType) && IsOneElementDocument(open, name)))
        {
            writer.WriteStartElement(Prefix, "xmlData", Namespace);
            CopyXml(writer, open, name);
        }
        else
        {
            writer.WriteStartElement(Prefix, "binaryData", Namespace);
            CopyBase64(writer, open);
        }

        writer.WriteFullEndElement();
        writer.WriteWhitespace("\n  ");
        writer.WriteEndElement();
    }

    // ---- pkg:xmlData ----------------------------------------------------------------------------------------------------------------------

    // The first pass over an XML part: whether it is one well-formed document, which has exactly one root element (SR-PKG-016), with DTDs prohibited
    // and characters checked. Nothing is reported for a part that is not: it is written as binary data, which loses nothing. The size limit applies,
    // so a part that is too large fails here and not in the middle of the document.
    private bool IsOneElementDocument(Func<Stream> open, string name)
    {
        var location = new DiagnosticLocation(PartName: MessageText.Sanitize(name));
        using Stream stream = open();
        var limited = new LimitedReadStream(stream, _scope.Budget, LimitIds.MaxXmlPartBytes, location, leaveOpen: true);
        XmlEncodingPolicy.PreparedInput prepared = XmlEncodingPolicy.Prepare(limited, s_xmlOptions, null, location);
        XmlReaderSettings settings = SafeXml.CreateReaderSettings(s_xmlOptions, _scope.Limits);
        try
        {
            using XmlReader reader = prepared.Text is { } text ? XmlReader.Create(text, settings) : XmlReader.Create(prepared.Stream!, settings);
            CancellationCheckpoint checkpoint = _scope.CreateCheckpoint(1024);
            while (reader.Read())
            {
                checkpoint.Tick();
            }

            return true;
        }
        catch (XmlException)
        {
            return false;
        }
    }

    // The second pass: the root element and everything under it, written by the writer of the document, which declares the namespaces that the
    // element uses. The declaration of the part and what stands outside its root element are not written (SR-PKG-016).
    private void CopyXml(XmlWriter writer, Func<Stream> open, string name)
    {
        using Stream stream = open();
        using XmlReader reader = SafeXml.CreateReader(stream, s_xmlOptions, _scope, MessageText.Sanitize(name));
        _ = reader.MoveToContent();
        writer.WriteNode(reader, defattr: true);
    }

    // ---- pkg:binaryData -------------------------------------------------------------------------------------------------------------------

    // FR-PKG-385: base64 in lines of 76 characters, a line feed between two lines and none after the last.
    private void CopyBase64(XmlWriter writer, Func<Stream> open)
    {
        const int ChunkBytes = BytesPerLine * LinesPerChunk;
        byte[] bytes = ArrayPool<byte>.Shared.Rent(ChunkBytes);
        char[] chars = ArrayPool<char>.Shared.Rent((CharsPerLine + 1) * LinesPerChunk);
        try
        {
            using Stream stream = open();
            CancellationCheckpoint checkpoint = _scope.CreateCheckpoint(16);
            bool first = true;
            int filled;
            do
            {
                checkpoint.Tick();
                filled = ReadFull(stream, bytes.AsSpan(0, ChunkBytes));
                int length = 0;
                for (int offset = 0; offset < filled; offset += BytesPerLine)
                {
                    if (!first)
                    {
                        chars[length++] = '\n';
                    }

                    first = false;
                    int take = Math.Min(BytesPerLine, filled - offset);
                    _ = Convert.TryToBase64Chars(bytes.AsSpan(offset, take), chars.AsSpan(length), out int written);
                    length += written;
                }

                if (length > 0)
                {
                    writer.WriteChars(chars, 0, length);
                }
            }
            while (filled == ChunkBytes);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(bytes);
            ArrayPool<char>.Shared.Return(chars);
        }
    }

    // Reads until the buffer is full or the stream ends, so that only the last chunk can end inside a line.
    private static int ReadFull(Stream stream, Span<byte> buffer)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int read = stream.Read(buffer[total..]);
            if (read <= 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }

    /// <summary>A write-only stream that counts the bytes that pass, for the progress of the save.</summary>
    private sealed class CountingStream : Stream
    {
        private readonly Stream _inner;

        public CountingStream(Stream inner)
        {
            _inner = inner;
        }

        public long Written { get; private set; }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => Written;

        public override long Position
        {
            get => Written;
            set => throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            ValidateBufferArguments(buffer, offset, count);
            Write(buffer.AsSpan(offset, count));
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            _inner.Write(buffer);
            Written += buffer.Length;
        }

        public override void Flush()
        {
            _inner.Flush();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }
    }
}
