// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Flat;

/// <summary>An attribute as the XML reader reports it, kept so that an element start can be written later than it was read.</summary>
/// <param name="Prefix">The prefix, empty for none.</param>
/// <param name="LocalName">The local name.</param>
/// <param name="Namespace">The namespace URI, empty for none (a namespace declaration has the XMLNS namespace).</param>
/// <param name="Value">The value.</param>
internal readonly record struct FlatAttribute(string Prefix, string LocalName, string Namespace, string Value);

/// <summary>
/// The start tag of an element, read completely and not written yet: the writer of a flat part waits with it until the first child is known, because
/// a child <c>office:binary-data</c> or <c>office:document</c> adds an <c>xlink:href</c> to it.
/// </summary>
internal sealed class FlatElementStart
{
    /// <summary>The namespace of namespace declarations (<c>xmlns</c> and <c>xmlns:p</c>).</summary>
    public const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";

    private readonly List<FlatAttribute> _attributes;

    private FlatElementStart(string prefix, string localName, string ns, List<FlatAttribute> attributes)
    {
        Prefix = prefix;
        LocalName = localName;
        Namespace = ns;
        _attributes = attributes;
    }

    /// <summary>Gets the prefix of the element, empty for none.</summary>
    public string Prefix { get; }

    /// <summary>Gets the local name of the element.</summary>
    public string LocalName { get; }

    /// <summary>Gets the namespace URI of the element, empty for none.</summary>
    public string Namespace { get; }

    /// <summary>Gets the attributes in the order of the document.</summary>
    public IReadOnlyList<FlatAttribute> Attributes => _attributes;

    /// <summary>Reads the name and the attributes of the element that the reader is on. The reader is left on the element.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="skip">The attributes that are left out, as a namespace and a local name, or <see langword="null"/> to keep all.</param>
    /// <returns>The element start.</returns>
    /// <exception cref="XmlException">The element has the prefix <c>xmlns</c>, which no element may have (Namespaces in XML 1.0, section 3) and which the reader lets pass.</exception>
    public static FlatElementStart Capture(XmlReader reader, (string Namespace, string LocalName)? skip = null)
    {
        if (reader.Prefix == "xmlns")
        {
            var place = reader as IXmlLineInfo;
            throw new XmlException("An element has the reserved prefix xmlns.", null, place?.LineNumber ?? 0, place?.LinePosition ?? 0);
        }

        var attributes = new List<FlatAttribute>(reader.AttributeCount);
        if (reader.MoveToFirstAttribute())
        {
            do
            {
                if (skip is { } leftOut && reader.NamespaceURI == leftOut.Namespace && reader.LocalName == leftOut.LocalName)
                {
                    continue;
                }

                attributes.Add(new FlatAttribute(reader.Prefix, reader.LocalName, reader.NamespaceURI, reader.Value));
            }
            while (reader.MoveToNextAttribute());
            _ = reader.MoveToElement();
        }

        return new FlatElementStart(reader.Prefix, reader.LocalName, reader.NamespaceURI, attributes);
    }

    /// <summary>Creates a start with a given name and the attributes of another one (the root of a part, made from the root of the flat file).</summary>
    /// <param name="prefix">The prefix.</param>
    /// <param name="localName">The local name.</param>
    /// <param name="ns">The namespace URI.</param>
    /// <param name="attributes">The attributes.</param>
    /// <returns>The element start.</returns>
    public static FlatElementStart Create(string prefix, string localName, string ns, IEnumerable<FlatAttribute> attributes)
    {
        return new FlatElementStart(prefix, localName, ns, [.. attributes]);
    }

    /// <summary>Sets an attribute: the value of the one with the same namespace and local name when there is one, a new one at the end otherwise.</summary>
    /// <param name="prefix">The prefix for a new attribute.</param>
    /// <param name="ns">The namespace URI.</param>
    /// <param name="localName">The local name.</param>
    /// <param name="value">The value.</param>
    public void SetAttribute(string prefix, string ns, string localName, string value)
    {
        for (int i = 0; i < _attributes.Count; i++)
        {
            FlatAttribute attribute = _attributes[i];
            if (attribute.Namespace == ns && attribute.LocalName == localName)
            {
                _attributes[i] = attribute with { Value = value };
                return;
            }
        }

        _attributes.Add(new FlatAttribute(prefix, localName, ns, value));
    }

    /// <summary>Writes the start tag.</summary>
    /// <param name="writer">The writer.</param>
    public void WriteTo(XmlWriter writer)
    {
        writer.WriteStartElement(Prefix, LocalName, Namespace.Length == 0 ? null : Namespace);
        foreach (FlatAttribute attribute in _attributes)
        {
            if (attribute.Namespace == XmlnsNamespace)
            {
                if (attribute.Prefix.Length == 0)
                {
                    writer.WriteAttributeString("xmlns", attribute.Value);
                }
                else
                {
                    writer.WriteAttributeString("xmlns", attribute.LocalName, XmlnsNamespace, attribute.Value);
                }
            }
            else
            {
                writer.WriteAttributeString(attribute.Prefix, attribute.LocalName, attribute.Namespace.Length == 0 ? null : attribute.Namespace, attribute.Value);
            }
        }
    }
}

/// <summary>The bytes that the virtual parts of one flat read hold in memory, counted together against the in-memory budget of the blob store.</summary>
internal sealed class FlatSpoolBudget
{
    private readonly long _limit;
    private readonly OperationScope _scope;
    private long _used;

    public FlatSpoolBudget(long limit, OperationScope scope)
    {
        _limit = limit;
        _scope = scope;
    }

    /// <summary>Counts bytes that a part is about to hold; fails with PS0511 (<c>MemoryBudgetBytes</c>) when the total passes the budget.</summary>
    /// <param name="bytes">The number of bytes.</param>
    /// <exception cref="ResourceLimitExceededException">The parts of the document are larger than the in-memory budget (PS0511).</exception>
    public void Charge(int bytes)
    {
        _used += bytes;
        if (_used > _limit)
        {
            _scope.Diagnostics.ThrowLimitExceeded(LimitIds.MemoryBudgetBytes, _limit, _used);
        }
    }
}

/// <summary>The write-only buffer behind the XML writer of a virtual part: a memory stream whose growth is counted against the budget.</summary>
internal sealed class FlatSpoolStream : MemoryStream
{
    private readonly FlatSpoolBudget _budget;

    public FlatSpoolStream(FlatSpoolBudget budget)
    {
        _budget = budget;
    }

    /// <summary>Gets or sets a value indicating whether the content is on its way out, so that closing the writer does not count what it still writes.</summary>
    public bool Abandoned { get; set; }

    public override void Write(byte[] buffer, int offset, int count)
    {
        Charge(count);
        base.Write(buffer, offset, count);
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        Charge(buffer.Length);
        base.Write(buffer);
    }

    public override void WriteByte(byte value)
    {
        Charge(1);
        base.WriteByte(value);
    }

    private void Charge(int bytes)
    {
        if (!Abandoned)
        {
            _budget.Charge(bytes);
        }
    }
}

/// <summary>
/// The writer of one virtual part of a flat document: its root element is written when the output is made, the content of the flat file's children
/// is written into it, and <see cref="Complete"/> closes it and gives the part.
/// </summary>
internal sealed class FlatOdfPartOutput : IDisposable
{
    private readonly string _name;
    private readonly FlatSpoolStream _stream;
    private readonly XmlWriter _writer;

    public FlatOdfPartOutput(string name, FlatElementStart root, FlatSpoolBudget budget)
    {
        _name = name;
        _stream = new FlatSpoolStream(budget);
        _writer = SafeXml.CreateWriter(_stream, new SafeXmlWriterOptions(WriteDeclaration: true, Standalone: false));
        root.WriteTo(_writer);
    }

    public void WriteStart(FlatElementStart start)
    {
        start.WriteTo(_writer);
    }

    public void WriteEnd()
    {
        _writer.WriteEndElement();
    }

    public void WriteString(string text)
    {
        _writer.WriteString(text);
    }

    public void WriteChars(char[] buffer, int index, int count)
    {
        _writer.WriteChars(buffer, index, count);
    }

    /// <summary>Releases the writer and its buffer without completing the part. Calling it after <see cref="Complete"/> or again does nothing.</summary>
    public void Dispose()
    {
        _stream.Abandoned = true;
        _writer.Dispose();
        _stream.Dispose();
    }

    /// <summary>Closes the root element and the document and gives the part.</summary>
    /// <returns>The part.</returns>
    public FlatOdfPart Complete()
    {
        _writer.WriteEndElement();
        _writer.Flush();
        _writer.Dispose();
        int length = checked((int)_stream.Length);
        byte[] content = _stream.GetBuffer();
        _stream.Dispose();
        return new FlatOdfPart(_name, content, length);
    }
}
