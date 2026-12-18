// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Detection;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Packaging.FlatOpc;

/// <summary>
/// One read of a flat OPC document into a package (spec 06 section 6.14): the pass over the <c>pkg:part</c> elements, which stores the content of
/// every part as it is read, and the pass over the parts that follows it, which settles content types and relationships.
/// </summary>
internal sealed class FlatOpcSession
{
    private const int CharChunk = 8192;
    private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";

    private readonly OpcPackage _package;
    private readonly OperationScope _scope;
    private readonly ZipPartMapper.PartTree _tree = new();
    private readonly List<LoadedPart> _loaded = [];
    private long _partCount;

    public FlatOpcSession(OpcPackage package, OperationScope scope)
    {
        _package = package;
        _scope = scope;
    }

    /// <summary>The part that a <c>pkg:part</c> element made, with what the second pass needs of its element.</summary>
    private sealed record LoadedPart(OpcPart Part, string? DeclaredContentType, FlatPartAttributes? Attributes);

    /// <summary>Reads the document from its root element to its end into the package.</summary>
    /// <param name="reader">The reader, before the first node.</param>
    /// <exception cref="CorruptDocumentException">The document is not well-formed.</exception>
    /// <exception cref="UnsupportedFormatException">The root is not <c>pkg:package</c>.</exception>
    public void Run(LimitedXmlReader reader)
    {
        try
        {
            if (reader.MoveToContent() != XmlNodeType.Element || !IsFlat(reader, "package"))
            {
                ThrowNotFlat();
            }

            ReadParts(reader);
        }
        catch (XmlException exception)
        {
            ThrowMalformed(exception);
            throw;
        }

        Settle();
    }

    private static bool IsFlat(XmlReader reader, string localName)
    {
        return string.Equals(reader.LocalName, localName, StringComparison.Ordinal)
            && string.Equals(reader.NamespaceURI, FlatOpcReader.PackageNamespace, StringComparison.Ordinal);
    }

    private static DiagnosticLocation LocateAt(XmlReader reader, string? partName)
    {
        if (reader is IXmlLineInfo info && info.HasLineInfo())
        {
            return new DiagnosticLocation(PartName: partName, Line: info.LineNumber, Column: info.LinePosition);
        }

        return new DiagnosticLocation(PartName: partName);
    }

    // ---- The pass over the document -------------------------------------------------------------------------------------------------------

    private void ReadParts(LimitedXmlReader reader)
    {
        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        CancellationCheckpoint checkpoint = _scope.CreateCheckpoint(1);
        _ = reader.Read();
        while (!IsEndOf(reader, depth) && !reader.EOF)
        {
            checkpoint.Tick();
            if (reader.NodeType == XmlNodeType.Element && IsFlat(reader, "part"))
            {
                ReadPart(reader);
            }
            else if (reader.NodeType == XmlNodeType.Element)
            {
                reader.Skip();
            }
            else
            {
                _ = reader.Read();
            }
        }
    }

    private static bool IsEndOf(XmlReader reader, int depth)
    {
        return reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth;
    }

    // Reads one pkg:part element, whatever it holds, and leaves the reader on the node after it.
    private void ReadPart(LimitedXmlReader reader)
    {
        _partCount++;
        long maxParts = _scope.Limits.MaxPackageEntries;
        if (_partCount > maxParts)
        {
            _scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxPackageEntries, maxParts, _partCount, LocateAt(reader, null));
        }

        string? nameText = reader.GetAttribute("name", FlatOpcReader.PackageNamespace);
        DiagnosticLocation location = LocateAt(reader, nameText is null ? null : MessageText.Sanitize(nameText));
        if (!PartName.TryParse(nameText, out PartName name, out _))
        {
            _scope.Diagnostics.Report(DiagnosticDescriptors.InvalidPartName, location);
            reader.Skip();
            return;
        }

        ZipItemKind verdict = _tree.Classify(name.Value);
        if (verdict != ZipItemKind.Part)
        {
            _scope.Diagnostics.Report(verdict == ZipItemKind.DuplicateName ? DiagnosticDescriptors.DuplicatePartName : DiagnosticDescriptors.PartNamePrefixConflict, location);
            reader.Skip();
            return;
        }

        _tree.Add(name.Value);
        string? declared = reader.GetAttribute("contentType", FlatOpcReader.PackageNamespace);
        string? compression = reader.GetAttribute("compression", FlatOpcReader.PackageNamespace);
        string? padding = reader.GetAttribute("padding", FlatOpcReader.PackageNamespace);
        bool usable = declared is not null && ContentType.TryParse(declared, out _);
        OpcPart part = _package.CreateFlatPart(name, usable ? declared! : ConventionalContentTypes.Fallback);

        bool keep = true;
        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            bool dataSeen = false;
            _ = reader.Read();
            while (!IsEndOf(reader, depth) && !reader.EOF)
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    _ = reader.Read();
                }
                else if (!dataSeen && IsFlat(reader, "xmlData"))
                {
                    dataSeen = true;
                    ReadXmlData(reader, part, location);
                }
                else if (!dataSeen && IsFlat(reader, "binaryData"))
                {
                    dataSeen = true;
                    keep = ReadBinaryData(reader, part, location);
                }
                else
                {
                    reader.Skip();
                }
            }
        }

        reader.Skip();
        if (keep)
        {
            _package.AddFlatPart(part);
            FlatPartAttributes? attributes = compression is null && padding is null ? null : new FlatPartAttributes(compression, padding);
            _loaded.Add(new LoadedPart(part, usable ? declared : null, attributes));
        }
    }

    // ---- pkg:xmlData ----------------------------------------------------------------------------------------------------------------------

    // The reader is on the pkg:xmlData element; it ends on the node after it. The first element child is the content of the part.
    private void ReadXmlData(LimitedXmlReader reader, OpcPart part, DiagnosticLocation location)
    {
        if (reader.IsEmptyElement)
        {
            reader.Skip();
            return;
        }

        int depth = reader.Depth;
        bool copied = false;
        _ = reader.Read();
        while (!IsEndOf(reader, depth) && !reader.EOF)
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                _ = reader.Read();
            }
            else if (!copied)
            {
                copied = true;
                CopyRootElement(reader, part, location);
            }
            else
            {
                reader.Skip();
            }
        }

        reader.Skip();
    }

    // FR-PKG-383: the element is written as a standalone document, with every namespace declaration that was in scope for it in a deterministic
    // order, so that prefixes that only attribute values name (mc:Ignorable) stay bound. The flat OPC namespace is left out: it names the
    // envelope, not the part. FR-PKG-387: the serialized part is bounded by MaxXmlPartBytes.
    private void CopyRootElement(LimitedXmlReader reader, OpcPart part, DiagnosticLocation location)
    {
        try
        {
            CopyRootElementCore(reader, part, location);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            // The reader accepts names that XML reserves (an element named xmlns:x, a prefix bound against the rules of Namespaces in XML), and
            // the writer refuses them with a framework exception: damaged input is a corrupt document, never a raw exception.
            ThrowUnwritable(LocateAt(reader, location.PartName), exception);
            throw;
        }
    }

    private void CopyRootElementCore(LimitedXmlReader reader, OpcPart part, DiagnosticLocation location)
    {
        var declarations = new NamespaceDeclarations();
        foreach (KeyValuePair<string, string> binding in ((IXmlNamespaceResolver)reader).GetNamespacesInScope(XmlNamespaceScope.ExcludeXml))
        {
            if (binding.Value.Length > 0 && !string.Equals(binding.Value, FlatOpcReader.PackageNamespace, StringComparison.Ordinal))
            {
                _ = declarations.Add(binding.Key, binding.Value);
            }
        }

        using Stream content = part.OpenWrite();
        using var bounded = new BoundedWriteStream(content, _scope, location);
        using (XmlWriter writer = SafeXml.CreateWriter(bounded, SafeXmlWriterOptions.Default))
        {
            writer.WriteStartElement(reader.Prefix, reader.LocalName, reader.NamespaceURI);
            declarations.WriteTo(writer);
            if (reader.MoveToFirstAttribute())
            {
                do
                {
                    if (!string.Equals(reader.NamespaceURI, XmlnsNamespace, StringComparison.Ordinal))
                    {
                        writer.WriteStartAttribute(reader.Prefix, reader.LocalName, reader.NamespaceURI);
                        writer.WriteString(reader.Value);
                        writer.WriteEndAttribute();
                    }
                }
                while (reader.MoveToNextAttribute());
                _ = reader.MoveToElement();
            }

            if (reader.IsEmptyElement)
            {
                writer.WriteEndElement();
                _ = reader.Read();
                return;
            }

            int depth = reader.Depth;
            _ = reader.Read();
            while (!IsEndOf(reader, depth) && !reader.EOF)
            {
                writer.WriteNode(reader, defattr: true);
            }

            writer.WriteEndElement();
            _ = reader.Read();
        }
    }

    // ---- pkg:binaryData -------------------------------------------------------------------------------------------------------------------

    // The reader is on the pkg:binaryData element; it ends on the node after it. FR-PKG-382: the text is decoded in chunks into the content of
    // the part, white space ignored; FR-PKG-387: a decoded part is bounded by MaxEntryUncompressedBytes. Returns false for text that is not base64.
    private bool ReadBinaryData(LimitedXmlReader reader, OpcPart part, DiagnosticLocation location)
    {
        if (reader.IsEmptyElement)
        {
            reader.Skip();
            return true;
        }

        long maxBytes = _scope.Limits.MaxEntryUncompressedBytes;
        char[] chars = ArrayPool<char>.Shared.Rent(CharChunk);
        byte[] bytes = ArrayPool<byte>.Shared.Rent(CharChunk);
        bool valid = true;
        try
        {
            using Stream content = part.OpenWrite();
            Base64Decoder decoder = default;
            CancellationCheckpoint checkpoint = _scope.CreateCheckpoint(16);
            long total = 0;
            int depth = reader.Depth;
            _ = reader.Read();
            while (!IsEndOf(reader, depth) && !reader.EOF)
            {
                checkpoint.Tick();
                if (reader.NodeType == XmlNodeType.Element)
                {
                    valid = false;
                    reader.Skip();
                    continue;
                }

                if (valid && reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA)
                {
                    int count;
                    while (valid && (count = reader.ReadValueChunk(chars, 0, chars.Length)) > 0)
                    {
                        if (decoder.Decode(chars.AsSpan(0, count), bytes, false, out _, out int written) != OperationStatus.Done)
                        {
                            valid = false;
                            break;
                        }

                        total += written;
                        if (total > maxBytes)
                        {
                            _scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxEntryUncompressedBytes, maxBytes, total, location);
                        }

                        content.Write(bytes, 0, written);
                    }
                }

                _ = reader.Read();
            }

            valid &= decoder.IsComplete;
        }
        finally
        {
            ArrayPool<char>.Shared.Return(chars);
            ArrayPool<byte>.Shared.Return(bytes);
        }

        reader.Skip();
        if (!valid)
        {
            ReportInvalidBase64(location);
        }

        return valid;
    }

    private void ReportInvalidBase64(DiagnosticLocation location)
    {
        // PS0410 (a value could not be parsed for its type) belongs to the primitives assembly, whose descriptor list this assembly does not see, so
        // the diagnostic is built from the registered code, as the flat OpenDocument reader does.
        _scope.Diagnostics.Report(new Diagnostic
        {
            Code = DiagnosticCode.Parse("PS0410", CultureInfo.InvariantCulture),
            Severity = DiagnosticSeverity.Warning,
            Category = DiagnosticCategory.SourceCorruption,
            Message = "The content of pkg:binaryData is not valid base64, so the part was ignored.",
            Location = location,
        });
    }

    // ---- The pass over the parts ----------------------------------------------------------------------------------------------------------

    // Relationships parts become relationships, every part gets its content type, and the parts get their relationships (FR-PKG-381).
    private void Settle()
    {
        CancellationCheckpoint checkpoint = _scope.CreateCheckpoint();
        var names = new HashSet<PartName>();
        foreach (LoadedPart loaded in _loaded)
        {
            _ = names.Add(loaded.Part.Name);
        }

        // As in a ZIP package, a relationships part whose source part does not exist stays an ordinary part, and one that belongs to a
        // relationships part is ignored (FR-PKG-157). The others leave the part list before any relationships are read, so that a
        // relationship to a relationships part dangles as it does in a ZIP package.
        var relationshipsParts = new List<LoadedPart>();
        var ordinary = new List<LoadedPart>(_loaded.Count);
        foreach (LoadedPart loaded in _loaded)
        {
            checkpoint.Tick();
            PartName name = loaded.Part.Name;
            if (!name.IsRelationshipsPart)
            {
                ordinary.Add(loaded);
                continue;
            }

            PartName? owner = name.GetSourcePartName();
            if (owner is { IsRelationshipsPart: true })
            {
                // Not part of the model: the reader reports PS0635 without reading the stream.
                _ = RelationshipsReader.Read(Stream.Null, name, _scope);
                _package.RemoveFlatPart(loaded.Part);
            }
            else if (owner is not { } source || names.Contains(source))
            {
                relationshipsParts.Add(loaded);
                _package.RemoveFlatPart(loaded.Part);
            }
            else
            {
                ordinary.Add(loaded);
            }
        }

        var byOwner = new Dictionary<PartName, RelationshipCollection>();
        foreach (LoadedPart loaded in relationshipsParts)
        {
            checkpoint.Tick();
            PartName name = loaded.Part.Name;
            RelationshipCollection collection;
            using (Stream stream = loaded.Part.OpenRead())
            {
                collection = _package.ReadRelationships(name, stream);
            }

            if (name.GetSourcePartName() is { } owner)
            {
                byOwner[owner] = collection;
            }
            else
            {
                _package.SetFlatPackageRelationships(collection);
            }
        }

        foreach (LoadedPart loaded in ordinary)
        {
            checkpoint.Tick();
            OpcPart part = loaded.Part;
            string contentType = SettleContentType(loaded);
            _package.ContentTypes.Set(part.Name, contentType);
            part.CompleteFlatRead(contentType, byOwner.GetValueOrDefault(part.Name), loaded.Attributes);
        }
    }

    // The declared content type is kept, and compared with the signature of the content where the sniffer can tell (PS0681); a part without a
    // usable one gets an inferred type (PS0623), as in a ZIP package (FR-PKG-132).
    private string SettleContentType(LoadedPart loaded)
    {
        OpcPart part = loaded.Part;
        string? declared = loaded.DeclaredContentType;
        if (declared is not null && !ContentTypeSniffing.IsChecked(declared))
        {
            return declared;
        }

        Span<byte> header = stackalloc byte[MediaSniffer.MaxBytes];
        int length = ReadHeader(part, header);
        if (declared is not null)
        {
            _ = ContentTypesReader.ReportIfContradicts(part.Name, declared, header[..length], _scope);
            return declared;
        }

        _scope.Diagnostics.Report(DiagnosticDescriptors.MissingContentType, new DiagnosticLocation(PartName: MessageText.Sanitize(part.Name.Value)));
        return ContentTypeSniffing.Infer(part.Name.Extension, header[..length]);
    }

    private static int ReadHeader(OpcPart part, Span<byte> buffer)
    {
        using Stream stream = part.OpenRead();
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

    // ---- Failures ---------------------------------------------------------------------------------------------------------------------------

    // Spec 06 registers no code for a damaged flat OPC document (spec gap); the code of a structure that is inconsistent beyond reading is the
    // closest one registered, and the message says what failed.
    [DoesNotReturn]
    private void ThrowNotFlat()
    {
        string message = "The XML document is not a flat OPC package: its root element is not pkg:package in " + FlatOpcReader.PackageNamespace + ".";
        var exception = new UnsupportedFormatException(DiagnosticDescriptors.CorruptZipStructure.Code, message);
        var diagnostic = new Diagnostic
        {
            Code = DiagnosticDescriptors.CorruptZipStructure.Code,
            Severity = DiagnosticSeverity.Error,
            Category = DiagnosticCategory.Compatibility,
            Message = message,
        };
        _scope.Diagnostics.ReportAndThrow(diagnostic, exception);
    }

    [DoesNotReturn]
    private void ThrowMalformed(XmlException cause)
    {
        int line = cause.LineNumber;
        int position = cause.LinePosition;
        DiagnosticLocation location = line > 0 ? new DiagnosticLocation(Line: line, Column: position > 0 ? position : null) : new DiagnosticLocation();
        string where = line > 0 ? string.Create(CultureInfo.InvariantCulture, $" (line {line}, position {position})") : string.Empty;
        string message = "The flat OPC document is not well-formed XML" + where + ".";
        var diagnostic = new Diagnostic
        {
            Code = DiagnosticDescriptors.CorruptZipStructure.Code,
            Severity = DiagnosticSeverity.Error,
            Category = DiagnosticCategory.SourceCorruption,
            Message = message,
            Location = location,
        };
        _scope.Diagnostics.ReportAndThrow(diagnostic, new CorruptDocumentException(diagnostic.Code, message, location, cause));
    }

    // The content of a pkg:xmlData element cannot be copied into a standalone part (spec gap, as for ThrowMalformed): the same code, and a message
    // that names the part.
    [DoesNotReturn]
    private void ThrowUnwritable(DiagnosticLocation location, Exception cause)
    {
        const string Message = "The content of a pkg:xmlData element is not valid XML with namespaces: it uses a name or prefix that XML reserves, so the part was not read.";
        var diagnostic = new Diagnostic
        {
            Code = DiagnosticDescriptors.CorruptZipStructure.Code,
            Severity = DiagnosticSeverity.Error,
            Category = DiagnosticCategory.SourceCorruption,
            Message = Message,
            Location = location,
        };
        _scope.Diagnostics.ReportAndThrow(diagnostic, new CorruptDocumentException(diagnostic.Code, Message, location, cause));
    }

    /// <summary>
    /// A write-only stream that counts the bytes that pass and fails with PS0511 (<c>MaxXmlPartBytes</c>) past the limit (FR-PKG-387), so that the
    /// serialized XML of one <c>pkg:xmlData</c> is bounded before the part's buffer grows.
    /// </summary>
    private sealed class BoundedWriteStream : Stream
    {
        private readonly Stream _inner;
        private readonly OperationScope _scope;
        private readonly DiagnosticLocation _location;
        private readonly long _max;
        private long _written;

        public BoundedWriteStream(Stream inner, OperationScope scope, DiagnosticLocation location)
        {
            _inner = inner;
            _scope = scope;
            _location = location;
            _max = scope.Limits.MaxXmlPartBytes;
        }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => _written;

        public override long Position
        {
            get => _written;
            set => throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            ValidateBufferArguments(buffer, offset, count);
            Write(buffer.AsSpan(offset, count));
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            _written += buffer.Length;
            if (_written > _max)
            {
                _scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxXmlPartBytes, _max, _written, _location);
            }

            _inner.Write(buffer);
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
