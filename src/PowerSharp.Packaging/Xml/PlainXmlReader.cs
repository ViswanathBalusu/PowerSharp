// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using System.Xml;

namespace PowerSharp.Packaging.Xml;

/// <summary>
/// Reads a <see cref="PlainXmlDocument"/>: the same nodes, names, values and positions as the framework reader gives for its bytes. The document was scanned before, so nothing here can fail for what the part has.
/// </summary>
internal sealed class PlainXmlReader : XmlReader, IXmlLineInfo, IXmlNamespaceResolver
{
    private readonly PlainXmlDocument _document;
    private readonly PlainXmlNames _names;
    private readonly XmlReaderSettings _settings;
    private readonly XmlNameTable _table;
    private readonly bool _ownsDocument;
    private readonly bool _skipsWhiteSpace;

    // The declarations of the open elements, the innermost last.
    private readonly List<PlainXmlName> _scopeNames = [];
    private readonly List<string> _scopeUris = [];
    private ReadState _state = ReadState.Initial;
    private int _node = -1;
    private int _depth;
    private int _attribute = -1;
    private bool _isInValue;

    // How many bytes of the value were given as a chunk, or the characters when the value had to be decoded.
    private int _chunkOffset;
    private string? _chunkText;

    // The last position that was asked for: the byte, its line and its column.
    private int _positionOffset;
    private int _positionLine = 1;
    private int _positionColumn = 1;

    /// <summary>Initializes a reader.</summary>
    /// <param name="document">The document.</param>
    /// <param name="settings">The settings that the reader reports.</param>
    /// <param name="table">The name table, which has the names of the document.</param>
    /// <param name="ownsDocument">Whether the document is disposed with the reader.</param>
    public PlainXmlReader(PlainXmlDocument document, XmlReaderSettings settings, XmlNameTable table, bool ownsDocument = true)
    {
        _document = document;
        _names = document.Names;
        _settings = settings;
        _table = table;
        _ownsDocument = ownsDocument;
        _skipsWhiteSpace = settings.IgnoreWhitespace;
        _positionOffset = document.Origin;
    }

    /// <summary>Gets the document.</summary>
    public PlainXmlDocument Document => _document;

    /// <summary>Gets the number of the node that the reader is on or in.</summary>
    public int NodeIndex => _node;

    /// <summary>Gets whether the reader is on an element without prefixed attributes and declarations.</summary>
    public bool HasOnlyPlainAttributes => IsOnNode && (Current.Flags & (PlainXmlFlags.Declares | PlainXmlFlags.Prefixed)) == 0;

    /// <inheritdoc />
    public override int AttributeCount => IsOnNode ? Current.AttributeCount : 0;

    /// <inheritdoc />
    public override string BaseURI => string.Empty;

    /// <inheritdoc />
    public override bool CanReadValueChunk => true;

    /// <inheritdoc />
    public override int Depth => IsOnNode ? _depth + (_attribute < 0 ? 0 : _isInValue ? 2 : 1) : 0;

    /// <inheritdoc />
    public override bool EOF => _state == ReadState.EndOfFile;

    /// <inheritdoc />
    public override bool IsEmptyElement => IsOnNode && _attribute < 0 && Current is { Kind: PlainXmlKind.Element } node && (node.Flags & PlainXmlFlags.Empty) != 0;

    /// <inheritdoc />
    public override string LocalName => CurrentName?.LocalName ?? (IsOnDeclaration ? "xml" : string.Empty);

    /// <inheritdoc />
    public override string Name => CurrentName?.QualifiedName ?? (IsOnDeclaration ? "xml" : string.Empty);

    /// <inheritdoc />
    public override string NamespaceURI => CurrentName?.NamespaceUri ?? string.Empty;

    /// <inheritdoc />
    public override XmlNameTable NameTable => _table;

    /// <inheritdoc />
    public override XmlNodeType NodeType
    {
        get
        {
            if (!IsOnNode)
            {
                return XmlNodeType.None;
            }

            if (_attribute >= 0)
            {
                return _isInValue ? XmlNodeType.Text : XmlNodeType.Attribute;
            }

            return Current.Kind switch
            {
                PlainXmlKind.Element => XmlNodeType.Element,
                PlainXmlKind.EndElement => XmlNodeType.EndElement,
                PlainXmlKind.Text => XmlNodeType.Text,
                PlainXmlKind.WhiteSpace => XmlNodeType.Whitespace,
                _ => XmlNodeType.XmlDeclaration,
            };
        }
    }

    /// <inheritdoc />
    public override string Prefix => CurrentName?.Prefix ?? string.Empty;

    /// <inheritdoc />
    public override char QuoteChar => IsOnNode && _attribute >= 0 && !_isInValue ? (char)_document.Bytes[CurrentAttribute.Start - 1] : '"';

    /// <inheritdoc />
    public override ReadState ReadState => _state;

    /// <inheritdoc />
    public override XmlReaderSettings Settings => _settings;

    /// <inheritdoc />
    public override string Value
    {
        get
        {
            if (_chunkText is not null)
            {
                return _chunkText[_chunkOffset..];
            }

            GetValue(out int start, out int length, out PlainXmlFlags flags);
            return _document.Decode(start + _chunkOffset, length - _chunkOffset, flags);
        }
    }

    /// <inheritdoc />
    public override string XmlLang => string.Empty;

    /// <inheritdoc />
    public override XmlSpace XmlSpace => XmlSpace.None;

    /// <inheritdoc />
    public int LineNumber
    {
        get
        {
            MoveToPosition();
            return _state == ReadState.Interactive ? _positionLine : 0;
        }
    }

    /// <inheritdoc />
    public int LinePosition
    {
        get
        {
            MoveToPosition();
            return _state == ReadState.Interactive ? _positionColumn : 0;
        }
    }

    /// <summary>Gets the node that the reader is on, also when it is on an attribute of it. The reader has to be on one.</summary>
    public ref readonly PlainXmlNode CurrentNode => ref _document.Nodes[_node];

    private bool IsOnNode => _state == ReadState.Interactive;

    private bool IsOnDeclaration => IsOnNode && _attribute < 0 && Current.Kind == PlainXmlKind.Declaration;

    private ref readonly PlainXmlNode Current => ref _document.Nodes[_node];

    private ref readonly PlainXmlAttribute CurrentAttribute => ref _document.AttributesOf(Current)[_attribute];

    private PlainXmlName? CurrentName
    {
        get
        {
            if (!IsOnNode)
            {
                return null;
            }

            if (_attribute >= 0)
            {
                return _isInValue ? null : _names[CurrentAttribute.Name];
            }

            ref readonly PlainXmlNode node = ref Current;
            return node.Kind is PlainXmlKind.Element or PlainXmlKind.EndElement ? _names[node.Name] : null;
        }
    }

    /// <summary>Finds the line and the column of an element, wherever the reader is.</summary>
    /// <param name="node">The index of the element.</param>
    /// <returns>The position, or zeros when the reader is closed.</returns>
    public (int Line, int Column) PositionOf(int node)
    {
        if (_state == ReadState.Closed)
        {
            return default;
        }

        MoveToPosition(_document.Nodes[node].Start);
        return (_positionLine, _positionColumn);
    }

    /// <inheritdoc />
    public bool HasLineInfo()
    {
        return true;
    }

    /// <inheritdoc />
    public override bool Read()
    {
        if (_state is not (ReadState.Initial or ReadState.Interactive))
        {
            return false;
        }

        LeaveAttribute();
        if (_node >= 0)
        {
            ref readonly PlainXmlNode left = ref Current;
            bool isEmpty = (left.Flags & PlainXmlFlags.Empty) != 0;
            if (left.Kind == PlainXmlKind.Element && !isEmpty)
            {
                _depth++;
            }

            if ((left.Flags & PlainXmlFlags.Declares) != 0 && (isEmpty || left.Kind == PlainXmlKind.EndElement))
            {
                CloseScope(_document.Nodes[left.Partner]);
            }
        }

        ReadOnlySpan<PlainXmlNode> nodes = _document.Nodes;
        _node++;
        while (_skipsWhiteSpace && _node < nodes.Length && nodes[_node].Kind == PlainXmlKind.WhiteSpace)
        {
            _node++;
        }

        if (_node == nodes.Length)
        {
            _state = ReadState.EndOfFile;
            return false;
        }

        _state = ReadState.Interactive;
        ref readonly PlainXmlNode node = ref Current;
        if (node.Kind == PlainXmlKind.EndElement)
        {
            _depth--;
        }
        else if ((node.Flags & PlainXmlFlags.Declares) != 0)
        {
            OpenScope(node);
        }

        return true;
    }

    /// <summary>Gets the text of the only child of the element that the reader is on, when that child is an element of the given name without attributes that has only a text. The reader does not move.</summary>
    /// <param name="localName">The local name of the child.</param>
    /// <param name="namespaceUri">The namespace of the child.</param>
    /// <param name="maxLength">The most bytes that the text may have.</param>
    /// <returns>The text, or <see langword="null"/> when the content is another.</returns>
    public string? GetTextOfOnlyChild(string localName, string namespaceUri, int maxLength)
    {
        if (!IsOnNode || _attribute >= 0)
        {
            return null;
        }

        // The start and end tag of the child with its text between them, and then the end tag of the element.
        ref readonly PlainXmlNode element = ref Current;
        if (element.Kind != PlainXmlKind.Element || element.Partner != _node + 4)
        {
            return null;
        }

        ReadOnlySpan<PlainXmlNode> content = _document.Nodes.Slice(_node + 1, 3);
        ref readonly PlainXmlNode child = ref content[0];
        ref readonly PlainXmlNode text = ref content[1];
        if (child.Kind != PlainXmlKind.Element || child.AttributeCount != 0 || (child.Flags & PlainXmlFlags.Declares) != 0 || child.Partner != _node + 3 || text.Kind != PlainXmlKind.Text || text.End - text.Start > maxLength)
        {
            return null;
        }

        PlainXmlName name = _names[child.Name];
        return name.LocalName == localName && name.NamespaceUri == namespaceUri ? _document.Decode(text.Start, text.End - text.Start, text.Flags) : null;
    }

    /// <summary>Moves from a start tag to its end tag without a stop at what is between them. The reader stays on an empty element.</summary>
    public void MoveToEnd()
    {
        LeaveAttribute();
        _node = Current.Partner;
    }

    /// <inheritdoc />
    public override void Skip()
    {
        if (!IsOnNode)
        {
            return;
        }

        _ = MoveToElement();
        if (Current.Kind == PlainXmlKind.Element)
        {
            MoveToEnd();
        }

        _ = Read();
    }

    /// <inheritdoc />
    public override void Close()
    {
        if (_state == ReadState.Closed)
        {
            return;
        }

        LeaveAttribute();
        _state = ReadState.Closed;
        if (_ownsDocument)
        {
            _document.Dispose();
        }
    }

    /// <inheritdoc />
    public override string GetAttribute(int i)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(i);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(i, AttributeCount);
        return ValueOf(_document.AttributesOf(Current)[i]);
    }

    /// <inheritdoc />
    public override string? GetAttribute(string name)
    {
        int index = IndexOf(name);
        return index < 0 ? null : ValueOf(_document.AttributesOf(Current)[index]);
    }

    /// <inheritdoc />
    public override string? GetAttribute(string name, string? namespaceURI)
    {
        int index = IndexOf(name, namespaceURI);
        return index < 0 ? null : ValueOf(_document.AttributesOf(Current)[index]);
    }

    /// <inheritdoc />
    public override string? LookupNamespace(string prefix)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        for (int i = _scopeNames.Count - 1; i >= 0; i--)
        {
            if (DeclaredPrefix(_scopeNames[i]) == prefix)
            {
                return _scopeUris[i];
            }
        }

        return prefix switch
        {
            "" => string.Empty,
            "xml" => PlainXmlNames.XmlUri,
            PlainXmlNames.XmlnsPrefix => PlainXmlNames.XmlnsUri,
            _ => null,
        };
    }

    /// <inheritdoc />
    public string? LookupPrefix(string namespaceName)
    {
        ArgumentNullException.ThrowIfNull(namespaceName);
        foreach (KeyValuePair<string, string> declaration in GetNamespacesInScope(XmlNamespaceScope.All))
        {
            if (declaration.Value == namespaceName)
            {
                return declaration.Key;
            }
        }

        return null;
    }

    /// <inheritdoc />
    public IDictionary<string, string> GetNamespacesInScope(XmlNamespaceScope scope)
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        int first = 0;
        if (scope == XmlNamespaceScope.Local)
        {
            first = _scopeNames.Count - (IsOnNode ? CountDeclarations(_document.Nodes[Current.Kind == PlainXmlKind.EndElement ? Current.Partner : _node]) : 0);
        }
        else if (scope == XmlNamespaceScope.All)
        {
            found.Add("xml", PlainXmlNames.XmlUri);
        }

        for (int i = first; i < _scopeNames.Count; i++)
        {
            string prefix = DeclaredPrefix(_scopeNames[i]);
            if (_scopeUris[i].Length == 0 && scope != XmlNamespaceScope.Local)
            {
                _ = found.Remove(prefix);
            }
            else
            {
                found[prefix] = _scopeUris[i];
            }
        }

        return found;
    }

    /// <inheritdoc />
    public override void MoveToAttribute(int i)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(i);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(i, AttributeCount);
        MoveTo(i);
    }

    /// <inheritdoc />
    public override bool MoveToAttribute(string name)
    {
        int index = IndexOf(name);
        if (index >= 0)
        {
            MoveTo(index);
        }

        return index >= 0;
    }

    /// <inheritdoc />
    public override bool MoveToAttribute(string name, string? ns)
    {
        int index = IndexOf(name, ns);
        if (index >= 0)
        {
            MoveTo(index);
        }

        return index >= 0;
    }

    /// <inheritdoc />
    public override bool MoveToElement()
    {
        bool isOnAttribute = IsOnNode && _attribute >= 0;
        LeaveAttribute();
        return isOnAttribute;
    }

    /// <inheritdoc />
    public override bool MoveToFirstAttribute()
    {
        if (AttributeCount == 0)
        {
            return false;
        }

        MoveTo(0);
        return true;
    }

    /// <inheritdoc />
    public override bool MoveToNextAttribute()
    {
        if (_attribute + 1 >= AttributeCount)
        {
            return false;
        }

        MoveTo(_attribute + 1);
        return true;
    }

    /// <inheritdoc />
    public override bool ReadAttributeValue()
    {
        if (!IsOnNode || _attribute < 0 || _isInValue)
        {
            return false;
        }

        ForgetChunk();
        _isInValue = true;
        return true;
    }

    /// <inheritdoc />
    public override int ReadValueChunk(char[] buffer, int index, int count)
    {
        if (!HasValue)
        {
            throw new InvalidOperationException("The " + NodeType + " node has no value to read.");
        }

        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, buffer.Length - index);
        GetValue(out int start, out int length, out PlainXmlFlags flags);
        if (_chunkText is null && _document.IsAscii && (flags & (PlainXmlFlags.References | PlainXmlFlags.Returns)) == 0)
        {
            int size = Math.Min(count, length - _chunkOffset);
            _ = Ascii.ToUtf16(_document.Bytes.Slice(start + _chunkOffset, size), buffer.AsSpan(index, size), out _);
            _chunkOffset += size;
            return size;
        }

        _chunkText ??= _document.Decode(start, length, flags);
        int copied = Math.Min(count, _chunkText.Length - _chunkOffset);

        // The two halves of a character stay together, as in the framework reader.
        copied -= copied > 1 && copied < _chunkText.Length - _chunkOffset && char.IsHighSurrogate(_chunkText[_chunkOffset + copied - 1]) ? 1 : 0;
        _chunkText.CopyTo(_chunkOffset, buffer, index, copied);
        _chunkOffset += copied;
        return copied;
    }

    /// <inheritdoc />
    public override void ResolveEntity()
    {
        throw new InvalidOperationException("The reader is not on a reference to an entity.");
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Close();
        }

        base.Dispose(disposing);
    }

    private static string DeclaredPrefix(PlainXmlName declaration)
    {
        return declaration.Prefix.Length == 0 ? string.Empty : declaration.LocalName;
    }

    private string ValueOf(in PlainXmlAttribute attribute)
    {
        return _document.Decode(attribute.Start, attribute.Length, attribute.Flags);
    }

    private void GetValue(out int start, out int length, out PlainXmlFlags flags)
    {
        (start, length, flags) = (0, 0, PlainXmlFlags.None);
        if (!IsOnNode)
        {
            return;
        }

        if (_attribute >= 0)
        {
            ref readonly PlainXmlAttribute attribute = ref CurrentAttribute;
            (start, length, flags) = (attribute.Start, attribute.Length, attribute.Flags);
            return;
        }

        ref readonly PlainXmlNode node = ref Current;
        if (node.Kind is PlainXmlKind.Text or PlainXmlKind.WhiteSpace)
        {
            (start, length, flags) = (node.Start, node.End - node.Start, node.Flags);
        }
        else if (node.Kind == PlainXmlKind.Declaration)
        {
            // Between "xml " and "?>".
            (start, length) = (node.Start + 4, node.End - node.Start - 6);
        }
    }

    private int IndexOf(string name)
    {
        if (!IsOnNode)
        {
            return -1;
        }

        ReadOnlySpan<PlainXmlAttribute> attributes = _document.AttributesOf(Current);
        for (int i = 0; i < attributes.Length; i++)
        {
            if (_names[attributes[i].Name].QualifiedName == name)
            {
                return i;
            }
        }

        return -1;
    }

    private int IndexOf(string name, string? namespaceUri)
    {
        if (!IsOnNode)
        {
            return -1;
        }

        string uri = namespaceUri ?? string.Empty;
        ReadOnlySpan<PlainXmlAttribute> attributes = _document.AttributesOf(Current);
        for (int i = 0; i < attributes.Length; i++)
        {
            PlainXmlName candidate = _names[attributes[i].Name];
            if (candidate.LocalName == name && candidate.NamespaceUri == uri)
            {
                return i;
            }
        }

        return -1;
    }

    private void MoveTo(int attribute)
    {
        ForgetChunk();
        _isInValue = false;
        _attribute = attribute;
    }

    private void LeaveAttribute()
    {
        ForgetChunk();
        _isInValue = false;
        _attribute = -1;
    }

    private void ForgetChunk()
    {
        _chunkOffset = 0;
        _chunkText = null;
    }

    private void OpenScope(in PlainXmlNode node)
    {
        foreach (ref readonly PlainXmlAttribute attribute in _document.AttributesOf(node))
        {
            PlainXmlName name = _names[attribute.Name];
            if (name.IsDeclaration)
            {
                _scopeNames.Add(name);
                _scopeUris.Add(
                    attribute.Flags == PlainXmlFlags.None && _names.TryGetNamespace(_document.Bytes.Slice(attribute.Start, attribute.Length), out string known, out _)
                        ? known
                        : _names.Intern(ValueOf(attribute)));
            }
        }
    }

    private void CloseScope(in PlainXmlNode node)
    {
        int count = CountDeclarations(node);
        _scopeNames.RemoveRange(_scopeNames.Count - count, count);
        _scopeUris.RemoveRange(_scopeUris.Count - count, count);
    }

    private int CountDeclarations(in PlainXmlNode node)
    {
        int count = 0;
        foreach (ref readonly PlainXmlAttribute attribute in _document.AttributesOf(node))
        {
            count += _names[attribute.Name].IsDeclaration ? 1 : 0;
        }

        return count;
    }

    // Finds the line and the column of the current node. Diagnostics ask for them from the front to the back, so counting goes on from the last place.
    private void MoveToPosition()
    {
        if (!IsOnNode)
        {
            return;
        }

        MoveToPosition(_attribute < 0 ? Current.Start : _isInValue ? CurrentAttribute.Start : CurrentAttribute.NameStart);
    }

    private void MoveToPosition(int offset)
    {
        ReadOnlySpan<byte> bytes = _document.Bytes;
        if (offset < _positionOffset)
        {
            ReadOnlySpan<byte> back = bytes[offset.._positionOffset];
            int lines = back.Count((byte)'\n');
            _positionLine -= lines;
            if (lines == 0)
            {
                _positionColumn -= CountCharacters(back);
            }
            else
            {
                int lineStart = Math.Max(bytes[..offset].LastIndexOf((byte)'\n') + 1, _document.Origin);
                _positionColumn = 1 + CountCharacters(bytes[lineStart..offset]);
            }
        }
        else
        {
            ReadOnlySpan<byte> forth = bytes[_positionOffset..offset];
            int lines = forth.Count((byte)'\n');
            _positionLine += lines;
            _positionColumn = lines == 0 ? _positionColumn + CountCharacters(forth) : 1 + CountCharacters(forth[(forth.LastIndexOf((byte)'\n') + 1)..]);
        }

        _positionOffset = offset;
    }

    private int CountCharacters(ReadOnlySpan<byte> bytes)
    {
        return _document.IsAscii ? bytes.Length : Encoding.UTF8.GetCharCount(bytes);
    }
}
