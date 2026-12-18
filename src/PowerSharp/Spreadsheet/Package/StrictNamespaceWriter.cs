// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Namespaces;

namespace PowerSharp.Spreadsheet.Package;

/// <summary>
/// An <see cref="XmlWriter"/> that writes every Transitional namespace of the table of spec 06 section 6.9 as its Strict counterpart, the inverse of
/// <see cref="NamespaceNormalizingReader"/> (FR-PKG-304), so that a part of a Strict workbook that the writer rewrites goes back in Strict form
/// (spec 16 SR-CHM-120).
/// </summary>
/// <remarks>
/// <para>
/// The namespaces of elements and attributes and the values of namespace declarations are mapped; text and other attribute values are not. Every
/// call goes to the wrapped writer, which the wrapper disposes. The copying helpers of the base class (<c>WriteNode</c>, <c>WriteAttributes</c>) are
/// not overridden, so what they copy passes through the mapping.
/// </para>
/// </remarks>
internal sealed class StrictNamespaceWriter : XmlWriter
{
    private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";

    private readonly XmlWriter _inner;

    // The value of a namespace declaration that is being written, mapped when the attribute ends; null outside a declaration.
    private StringBuilder? _declaration;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="inner">The writer of the part.</param>
    internal StrictNamespaceWriter(XmlWriter inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
    }

    /// <inheritdoc />
    public override WriteState WriteState => _inner.WriteState;

    /// <summary>Wraps a writer when the part is written in Strict form.</summary>
    /// <param name="writer">The writer of the part.</param>
    /// <param name="strict">Whether the workbook is Strict.</param>
    /// <returns>The wrapper, or <paramref name="writer"/> itself for a Transitional workbook.</returns>
    internal static XmlWriter Wrap(XmlWriter writer, bool strict)
    {
        return strict ? new StrictNamespaceWriter(writer) : writer;
    }

    /// <inheritdoc />
    public override void Flush()
    {
        _inner.Flush();
    }

    /// <inheritdoc />
    public override string? LookupPrefix(string ns)
    {
        return _inner.LookupPrefix(OoxmlNamespaces.ToStrict(ns));
    }

    /// <inheritdoc />
    public override void WriteBase64(byte[] buffer, int index, int count)
    {
        _inner.WriteBase64(buffer, index, count);
    }

    /// <inheritdoc />
    public override void WriteCData(string? text)
    {
        _inner.WriteCData(text);
    }

    /// <inheritdoc />
    public override void WriteCharEntity(char ch)
    {
        if (_declaration is not null)
        {
            _declaration.Append(ch);
            return;
        }

        _inner.WriteCharEntity(ch);
    }

    /// <inheritdoc />
    public override void WriteChars(char[] buffer, int index, int count)
    {
        if (_declaration is not null)
        {
            _declaration.Append(buffer, index, count);
            return;
        }

        _inner.WriteChars(buffer, index, count);
    }

    /// <inheritdoc />
    public override void WriteComment(string? text)
    {
        _inner.WriteComment(text);
    }

    /// <inheritdoc />
    public override void WriteDocType(string name, string? pubid, string? sysid, string? subset)
    {
        _inner.WriteDocType(name, pubid, sysid, subset);
    }

    /// <inheritdoc />
    public override void WriteEndAttribute()
    {
        if (_declaration is not null)
        {
            string value = _declaration.ToString();
            _declaration = null;
            _inner.WriteString(OoxmlNamespaces.ToStrict(value));
        }

        _inner.WriteEndAttribute();
    }

    /// <inheritdoc />
    public override void WriteEndDocument()
    {
        _inner.WriteEndDocument();
    }

    /// <inheritdoc />
    public override void WriteEndElement()
    {
        _inner.WriteEndElement();
    }

    /// <inheritdoc />
    public override void WriteEntityRef(string name)
    {
        _inner.WriteEntityRef(name);
    }

    /// <inheritdoc />
    public override void WriteFullEndElement()
    {
        _inner.WriteFullEndElement();
    }

    /// <inheritdoc />
    public override void WriteProcessingInstruction(string name, string? text)
    {
        _inner.WriteProcessingInstruction(name, text);
    }

    /// <inheritdoc />
    public override void WriteRaw(char[] buffer, int index, int count)
    {
        _inner.WriteRaw(buffer, index, count);
    }

    /// <inheritdoc />
    public override void WriteRaw(string data)
    {
        _inner.WriteRaw(data);
    }

    /// <inheritdoc />
    public override void WriteStartAttribute(string? prefix, string localName, string? ns)
    {
        bool declaration = string.Equals(ns, XmlnsNamespace, StringComparison.Ordinal)
            || string.Equals(prefix, "xmlns", StringComparison.Ordinal)
            || (string.IsNullOrEmpty(prefix) && string.Equals(localName, "xmlns", StringComparison.Ordinal));
        _declaration = declaration ? new StringBuilder() : null;
        _inner.WriteStartAttribute(prefix, localName, ns is null || declaration ? ns : OoxmlNamespaces.ToStrict(ns));
    }

    /// <inheritdoc />
    public override void WriteStartDocument()
    {
        _inner.WriteStartDocument();
    }

    /// <inheritdoc />
    public override void WriteStartDocument(bool standalone)
    {
        _inner.WriteStartDocument(standalone);
    }

    /// <inheritdoc />
    public override void WriteStartElement(string? prefix, string localName, string? ns)
    {
        _inner.WriteStartElement(prefix, localName, ns is null ? null : OoxmlNamespaces.ToStrict(ns));
    }

    /// <inheritdoc />
    public override void WriteString(string? text)
    {
        if (_declaration is not null)
        {
            _declaration.Append(text);
            return;
        }

        _inner.WriteString(text);
    }

    /// <inheritdoc />
    public override void WriteSurrogateCharEntity(char lowChar, char highChar)
    {
        _inner.WriteSurrogateCharEntity(lowChar, highChar);
    }

    /// <inheritdoc />
    public override void WriteWhitespace(string? ws)
    {
        _inner.WriteWhitespace(ws);
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }
}
