// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Xml;

namespace PowerSharp.Packaging.Mce;

/// <summary>
/// Raw reading of an element that the processed view shows, for a format reader that preserves an element it does not model (spec 06 section 6.7,
/// FR-ARC-020).
/// </summary>
public sealed partial class MceXmlReader
{
    // Longer texts are rare, and their buffer is not worth keeping.
    private const int MaxKeptRawText = 64 * 1024;

    private const int RawValueSize = 512;

    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private StringBuilder? _rawText;
    private char[]? _rawValue;
    private XmlWriter? _rawWriter;

    /// <summary>
    /// Reads the element that the processed view is on, with all its content, as the raw XML of the input, and leaves the reader at its end: the
    /// way an ignored element reaches the sink (<see cref="IMcePreservationSink.OnIgnoredElement"/>), for an element that the processed view
    /// shows but the format reader does not model and keeps as it is.
    /// </summary>
    /// <param name="scope">
    /// The markup-compatibility values in scope where the element goes back, as <see cref="GetPreservationScope"/> gives them while the sink
    /// receives an element: those of the parent, and the element's own <c>mc:MustUnderstand</c> in <see cref="MceScope.MustUnderstand"/>.
    /// </param>
    /// <returns>
    /// The element as XML, written as <see cref="IMcePreservationSink"/> describes raw XML: every attribute of the input, those that the processed
    /// view hides included (the markup-compatibility attributes and the attributes in ignored namespaces), and the content unprocessed, so that
    /// ignored content, <c>mc:ProcessContent</c> wrappers and <c>mc:AlternateContent</c> blocks inside it stay where they are and the sink
    /// receives none of them.
    /// </returns>
    /// <remarks>
    /// <para>
    /// After the call the reader is on the end tag of the element, or still on the element when it is empty, at the element's depth, and the next
    /// <see cref="Read"/> moves to the node that follows the element. The attributes of the element in ignored namespaces reached the sink when
    /// the reader moved to the element; they are in the returned XML as well. Every element inside is counted against
    /// <see cref="PowerSharp.Primitives.Limits.ResourceLimits.MaxXmlDepth"/> (FR-PKG-244).
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">The reader is not on an element, or on an attribute of one.</exception>
    public string ReadRawElement(out MceScope scope)
    {
        bool empty = BeginRawElement(out scope);
        if (TryCopyPlain(out PlainXmlCopier copy))
        {
            string copied = Encoding.UTF8.GetString(copy.Written);
            copy.Dispose();
            EndRawElement(empty);
            return copied;
        }

        // A page has several such elements, each of a few characters, while a writer brings large buffers: one writer serves them all. An exception leaves it in the middle
        // of an element, so it is only put back after success.
        StringBuilder builder = _rawText ?? new StringBuilder();
        XmlWriter writer = _rawWriter ?? XmlWriter.Create(new StringWriter(builder, CultureInfo.InvariantCulture), CreateRawSettings());
        _rawText = null;
        _rawWriter = null;
        Consume(writer);
        writer.Flush();
        string raw = builder.ToString();
        if (builder.Capacity <= MaxKeptRawText)
        {
            _ = builder.Clear();
            _rawText = builder;
            _rawWriter = writer;
        }

        EndRawElement(empty);
        return raw;
    }

    /// <summary>
    /// Reads the element that the processed view is on as <see cref="ReadRawElement(out MceScope)"/> does, and writes the same XML in UTF-8 to a stream. It is for an element that can be long, such as the
    /// timing of a slide: no part of it becomes a string.
    /// </summary>
    /// <param name="output">The stream, which gets the element without a declaration or a byte order mark.</param>
    /// <param name="scope">The markup-compatibility values in scope where the element goes back.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The reader is not on an element, or on an attribute of one.</exception>
    public void ReadRawElement(Stream output, out MceScope scope)
    {
        ArgumentNullException.ThrowIfNull(output);
        bool empty = BeginRawElement(out scope);
        if (TryCopyPlain(out PlainXmlCopier copy))
        {
            output.Write(copy.Written);
            copy.Dispose();
            EndRawElement(empty);
            return;
        }

        XmlWriterSettings settings = CreateRawSettings();
        settings.Encoding = s_utf8;
        settings.OmitXmlDeclaration = true;
        settings.CloseOutput = false;
        var writer = XmlWriter.Create(output, settings);
        Consume(writer);
        writer.Flush();
        EndRawElement(empty);
    }

    /// <summary>
    /// Gets the element that the processed view is on as the list of its nodes, when the part is plain XML that is in memory. The list has what <see cref="ReadRawElement(out MceScope)"/> gives, without the processing of
    /// markup compatibility, and the reader does not move.
    /// </summary>
    /// <returns>The element, which is valid until the reader is disposed, or <see langword="null"/>.</returns>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Advanced)]
    public PlainXmlElement? TryGetPlainElement()
    {
        return _plain is { NodeType: XmlNodeType.Element } plain && ReferenceEquals(_inner, _outer) && !plain.Document.HasStrictNamespaces
            ? new PlainXmlElement(plain.Document, plain.NodeIndex, ownsDocument: false)
            : null;
    }

    /// <summary>
    /// Reads an element whose only content is a child of the given name that has a text and nothing else, as the points of a chart are, in one step instead of one for each node: the reader is on the end tag of the element then.
    /// </summary>
    /// <param name="localName">The local name of the child.</param>
    /// <param name="namespaceUri">The namespace of the child, which is the one of the element.</param>
    /// <param name="maxLength">The most bytes that the text may have.</param>
    /// <returns>The text, or <see langword="null"/> when the content is another or the part was not scanned; the reader did not move then.</returns>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Advanced)]
    public string? TryReadTextOfOnlyChild(string localName, string namespaceUri, int maxLength)
    {
        if (_active is not { Document.HasStrictNamespaces: false } plain || NamespaceURI != namespaceUri || plain.GetTextOfOnlyChild(localName, namespaceUri, maxLength) is not { } text)
        {
            return null;
        }

        (_inner as AlternateContentBranch)?.PassElements(plain.Document, plain.NodeIndex);
        plain.MoveToEnd();
        EndRawElement(empty: false);
        return text;
    }

    // Copies the element that the wrapped reader is on from the text of a scanned part and moves to its end, with the result that Consume gives with a writer.
    private bool TryCopyPlain(out PlainXmlCopier copy)
    {
        copy = default;
        if (_active is not { } plain || plain.Document.HasStrictNamespaces)
        {
            return false;
        }

        copy = new PlainXmlCopier(plain.Document);
        copy.Copy(plain.NodeIndex);
        (_inner as AlternateContentBranch)?.PassElements(plain.Document, plain.NodeIndex);
        plain.MoveToEnd();
        return true;
    }

    private bool BeginRawElement(out MceScope scope)
    {
        _ = MoveToElement();
        if (_inner.NodeType != XmlNodeType.Element)
        {
            throw new InvalidOperationException("The reader must be on the start tag of an element to read it as raw XML.");
        }

        _deliveringElement = true;
        try
        {
            scope = GetPreservationScope();
        }
        finally
        {
            _deliveringElement = false;
        }

        return _inner.IsEmptyElement;
    }

    private void EndRawElement(bool empty)
    {
        if (!empty)
        {
            // The reader is on the end tag, which the processed view shows: what PresentEndElement does for an end tag it shows.
            ResetAttributeView();
            EndChildren();
        }

        _popPending = true;
    }

    // Copies the attributes of the element that the wrapped reader is on. A value goes through a buffer, because its string would be garbage at once.
    private void CopyAttributes(XmlWriter writer)
    {
        if (!_inner.CanReadValueChunk)
        {
            writer.WriteAttributes(_inner, defattr: false);
            return;
        }

        char[] buffer = _rawValue ??= new char[RawValueSize];
        while (_inner.MoveToNextAttribute())
        {
            if (_inner.IsDefault)
            {
                continue;
            }

            writer.WriteStartAttribute(_inner.Prefix, _inner.LocalName, _inner.NamespaceURI);
            if (_inner.NamespaceURI == XmlnsUri)
            {
                // A reader below may give another name for a namespace, which only the whole value shows.
                writer.WriteString(_inner.Value);
                writer.WriteEndAttribute();
                continue;
            }

            int kept = 0;
            for (int read = _inner.ReadValueChunk(buffer, 0, RawValueSize); read > 0; read = _inner.ReadValueChunk(buffer, kept, RawValueSize - kept))
            {
                // The two halves of a surrogate pair have to be written together.
                int length = kept + read;
                kept = length == RawValueSize && char.IsHighSurrogate(buffer[length - 1]) ? 1 : 0;
                writer.WriteChars(buffer, 0, length - kept);
                if (kept > 0)
                {
                    buffer[0] = buffer[length - 1];
                }
            }

            if (kept > 0)
            {
                writer.WriteChars(buffer, 0, kept);
            }

            writer.WriteEndAttribute();
        }
    }
}
