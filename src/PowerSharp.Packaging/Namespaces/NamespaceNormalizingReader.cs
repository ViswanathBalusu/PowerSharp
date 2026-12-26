// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Xml;

namespace PowerSharp.Packaging.Namespaces;

/// <summary>
/// An <see cref="XmlReader"/> that wraps the reader of a part and presents every Strict namespace of the table of spec 06 section 6.9 as its
/// Transitional counterpart, so that one format reader serves both conformance classes (FR-PKG-301).
/// </summary>
/// <remarks>
/// <para>
/// <b>What changes.</b> <see cref="NamespaceURI"/> of elements and attributes, the value of namespace declarations (<c>xmlns</c> and
/// <c>xmlns:p</c>, as <see cref="Value"/>, <see cref="GetAttribute(string)"/>, <see cref="GetAttribute(int)"/> and attribute-value reading do
/// give it), and <see cref="LookupNamespace"/>. Lookups by namespace (<see cref="GetAttribute(string, string)"/>,
/// <see cref="MoveToAttribute(string, string)"/>) accept the Transitional URI and find an attribute that the input wrote with the Strict one.
/// Everything else passes unchanged: names, prefixes, depth, line information, text, and every namespace that is not a Strict namespace of the
/// table, so the OPC, markup-compatibility and Office extension namespaces are untouched.
/// </para>
/// <para>
/// <b>What does not change.</b> Text and attribute values that merely contain a URI are not rewritten, for example the <c>uri</c> attribute of
/// <c>a:graphicData</c>; format readers that compare it map it with <see cref="OoxmlNamespaces.ToTransitional(string)"/>.
/// Relationship types are mapped by the relationships reader, not here (FR-PKG-302).
/// </para>
/// <para>
/// <b>Position.</b> The wrapper may sit directly on the reader of the part or on top of the markup-compatibility reader: both see the same
/// namespaces in the end, because the understood-namespace table holds both forms of every Strict namespace (spec 06 section 6.8).
/// The wrapped reader is disposed with the wrapper.
/// </para>
/// </remarks>
public sealed class NamespaceNormalizingReader : XmlReader, IXmlLineInfo
{
    private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";
    private const string XmlnsPrefix = "xmlns";

    private readonly XmlReader _inner;

    // The scanned part when it has no strict namespace, so that there is nothing to normalize: the names, values and attributes that are read all the time are asked of it directly.
    private readonly Xml.PlainXmlReader? _transitional;

    // True while the reader is inside the value of a namespace declaration that ReadAttributeValue entered.
    private bool _inDeclarationValue;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="inner">The reader of the part, positioned anywhere; the wrapper disposes it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="inner"/> is <see langword="null"/>.</exception>
    public NamespaceNormalizingReader(XmlReader inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
        _transitional = inner is Xml.PlainXmlReader { Document.HasStrictNamespaces: false } plain ? plain : null;
    }

    /// <summary>Gets whether the whole part is known to be well-formed and within the limits, so that nobody has to read it to its end to find out.</summary>
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Advanced)]
    public bool IsChecked => Plain is not null;

    /// <summary>Gets the reader of a scanned part when this one reads from it.</summary>
    internal Xml.PlainXmlReader? Plain => _inner as Xml.PlainXmlReader;

    /// <inheritdoc />
    public override int AttributeCount => _inner.AttributeCount;

    /// <inheritdoc />
    public override string BaseURI => _inner.BaseURI;

    /// <inheritdoc />
    public override bool CanResolveEntity => _inner.CanResolveEntity;

    /// <inheritdoc />
    public override bool CanReadValueChunk => _inner.CanReadValueChunk;

    /// <inheritdoc />
    public override int Depth => _inner.Depth;

    /// <inheritdoc />
    public override bool EOF => _inner.EOF;

    /// <inheritdoc />
    public override bool HasValue => _inner.HasValue;

    /// <inheritdoc />
    public override bool IsDefault => _inner.IsDefault;

    /// <inheritdoc />
    public override bool IsEmptyElement => _inner.IsEmptyElement;

    /// <inheritdoc />
    public override string LocalName => _transitional is { } plain ? plain.LocalName : _inner.LocalName;

    /// <inheritdoc />
    public override string Name => _inner.Name;

    /// <summary>Gets the namespace URI of the current node, with a Strict namespace of the table as its Transitional counterpart.</summary>
    public override string NamespaceURI => _transitional is { } plain ? plain.NamespaceURI : OoxmlNamespaces.ToTransitional(_inner.NamespaceURI);

    /// <inheritdoc />
    public override XmlNameTable NameTable => _inner.NameTable;

    /// <inheritdoc />
    public override XmlNodeType NodeType => _transitional is { } plain ? plain.NodeType : _inner.NodeType;

    /// <inheritdoc />
    public override string Prefix => _inner.Prefix;

    /// <inheritdoc />
    public override char QuoteChar => _inner.QuoteChar;

    /// <inheritdoc />
    public override ReadState ReadState => _inner.ReadState;

    /// <inheritdoc />
    public override XmlReaderSettings? Settings => _inner.Settings;

    /// <summary>Gets the value of the current node; for a namespace declaration, the namespace URI with a Strict namespace of the table as its Transitional counterpart.</summary>
    public override string Value
    {
        get
        {
            if (_transitional is { } plain)
            {
                return plain.Value;
            }

            string value = _inner.Value;
            return _inDeclarationValue || IsDeclaration() ? OoxmlNamespaces.ToTransitional(value) : value;
        }
    }

    /// <inheritdoc />
    public override string XmlLang => _inner.XmlLang;

    /// <inheritdoc />
    public override XmlSpace XmlSpace => _inner.XmlSpace;

    /// <inheritdoc />
    public int LineNumber => _inner is IXmlLineInfo info ? info.LineNumber : 0;

    /// <inheritdoc />
    public int LinePosition => _inner is IXmlLineInfo info ? info.LinePosition : 0;

    /// <inheritdoc />
    public bool HasLineInfo()
    {
        return _inner is IXmlLineInfo info && info.HasLineInfo();
    }

    /// <inheritdoc />
    public override bool Read()
    {
        _inDeclarationValue = false;
        return _inner.Read();
    }

    /// <inheritdoc />
    public override void Close()
    {
        _inDeclarationValue = false;
        _inner.Close();
    }

    /// <inheritdoc />
    public override string GetAttribute(int i)
    {
        string value = _inner.GetAttribute(i);
        return OoxmlNamespaces.IsStrictFamily(value) && IsDeclarationAt(i) ? OoxmlNamespaces.ToTransitional(value) : value;
    }

    /// <inheritdoc />
    public override string? GetAttribute(string name)
    {
        if (_transitional is { } plain)
        {
            return plain.GetAttribute(name);
        }

        string? value = _inner.GetAttribute(name);
        return value is not null && IsDeclarationName(name) ? OoxmlNamespaces.ToTransitional(value) : value;
    }

    /// <inheritdoc />
    public override string? GetAttribute(string name, string? namespaceURI)
    {
        if (_transitional is { } plain)
        {
            return plain.GetAttribute(name, namespaceURI);
        }

        string? value = _inner.GetAttribute(name, namespaceURI);
        if (value is null && namespaceURI is not null && OoxmlNamespaces.ToStrict(namespaceURI) is { } strict && !ReferenceEquals(strict, namespaceURI))
        {
            value = _inner.GetAttribute(name, strict);
        }

        return value is not null && string.Equals(namespaceURI, XmlnsNamespace, StringComparison.Ordinal)
            ? OoxmlNamespaces.ToTransitional(value)
            : value;
    }

    /// <inheritdoc />
    public override string? LookupNamespace(string prefix)
    {
        string? uri = _inner.LookupNamespace(prefix);
        return uri is null ? null : OoxmlNamespaces.ToTransitional(uri);
    }

    /// <inheritdoc />
    public override void MoveToAttribute(int i)
    {
        _inDeclarationValue = false;
        _inner.MoveToAttribute(i);
    }

    /// <inheritdoc />
    public override bool MoveToAttribute(string name)
    {
        _inDeclarationValue = false;
        return _inner.MoveToAttribute(name);
    }

    /// <inheritdoc />
    public override bool MoveToAttribute(string name, string? ns)
    {
        _inDeclarationValue = false;
        if (_inner.MoveToAttribute(name, ns))
        {
            return true;
        }

        if (ns is not null && OoxmlNamespaces.ToStrict(ns) is { } strict && !ReferenceEquals(strict, ns))
        {
            return _inner.MoveToAttribute(name, strict);
        }

        return false;
    }

    /// <inheritdoc />
    public override bool MoveToElement()
    {
        _inDeclarationValue = false;
        return _inner.MoveToElement();
    }

    /// <inheritdoc />
    public override bool MoveToFirstAttribute()
    {
        _inDeclarationValue = false;
        return _inner.MoveToFirstAttribute();
    }

    /// <inheritdoc />
    public override bool MoveToNextAttribute()
    {
        _inDeclarationValue = false;
        return _inner.MoveToNextAttribute();
    }

    /// <inheritdoc />
    public override bool ReadAttributeValue()
    {
        bool declaration = IsDeclaration();
        bool read = _inner.ReadAttributeValue();
        if (read && declaration)
        {
            _inDeclarationValue = true;
        }

        return read;
    }

    /// <inheritdoc />
    public override int ReadValueChunk(char[] buffer, int index, int count)
    {
        return _inner.ReadValueChunk(buffer, index, count);
    }

    /// <inheritdoc />
    public override void ResolveEntity()
    {
        _inner.ResolveEntity();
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

    private static bool IsDeclarationName(string name)
    {
        return string.Equals(name, XmlnsPrefix, StringComparison.Ordinal)
            || name.StartsWith("xmlns:", StringComparison.Ordinal);
    }

    // The wrapped reader is on a namespace declaration: an attribute in the namespace of xmlns.
    private bool IsDeclaration()
    {
        return _inner.NodeType == XmlNodeType.Attribute
            && string.Equals(_inner.NamespaceURI, XmlnsNamespace, StringComparison.Ordinal);
    }

    // Tells whether the attribute with this index of the current element is a namespace declaration, and leaves the reader where it was.
    private bool IsDeclarationAt(int index)
    {
        XmlNodeType type = _inner.NodeType;
        if (type == XmlNodeType.Element)
        {
            _inner.MoveToAttribute(index);
            bool declaration = IsDeclaration();
            _ = _inner.MoveToElement();
            return declaration;
        }

        if (type != XmlNodeType.Attribute)
        {
            return false;
        }

        string current = _inner.Name;
        _ = _inner.MoveToElement();
        _inner.MoveToAttribute(index);
        bool isDeclaration = IsDeclaration();
        _ = _inner.MoveToElement();
        _ = _inner.MoveToAttribute(current);
        return isDeclaration;
    }
}
