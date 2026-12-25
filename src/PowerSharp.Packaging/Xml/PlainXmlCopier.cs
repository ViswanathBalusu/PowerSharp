// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Text;

namespace PowerSharp.Packaging.Xml;

/// <summary>
/// Writes an element of a <see cref="PlainXmlDocument"/> on its own, byte for byte as the framework writer does for the nodes of the framework reader: with the declarations that the element needs from outside, one space between
/// attributes, quotation marks around values and a space before the end of an empty tag. Runs of the text that are like that already are copied as they are.
/// </summary>
internal struct PlainXmlCopier : IDisposable
{
    private readonly PlainXmlDocument _document;
    private byte[] _output;
    private int _length;

    // The namespace of each prefix in what was written, and what the open elements hide.
    private string?[] _uris;
    private List<(int Node, int Prefix, string? Uri)>? _hidden;
    private List<PlainXmlName>? _needed;

    /// <summary>Initializes a copier.</summary>
    /// <param name="document">The document, in which no namespace has a Strict name.</param>
    public PlainXmlCopier(PlainXmlDocument document)
    {
        _document = document;
        _output = [];
        _uris = [];
    }

    /// <summary>Gets what was written.</summary>
    public readonly ReadOnlySpan<byte> Written => _output.AsSpan(0, _length);

    /// <summary>Writes an element.</summary>
    /// <param name="element">The number of its node.</param>
    /// <param name="only">The number of the child element that is written, or -1 for the whole content.</param>
    public void Copy(int element, int only = -1)
    {
        PlainXmlNames names = _document.Names;
        _uris = ArrayPool<string?>.Shared.Rent(names.PrefixCount);
        Array.Clear(_uris);
        _uris[0] = string.Empty;
        ReadOnlySpan<PlainXmlNode> nodes = _document.Nodes;
        ReadOnlySpan<byte> bytes = _document.Bytes;
        int last = nodes[element].Partner;
        int from = nodes[element].Start - 1;

        // An empty tag gets a space, so that the copy is a little longer than the original.
        _output = ArrayPool<byte>.Shared.Rent(nodes[last].End - from + last - element + 128);
        _length = 0;
        for (int i = element; i <= last; i++)
        {
            if (only >= 0 && i == element + 1)
            {
                // From the start tag, which is written by now, to the child, and from there to the end tag.
                Append(bytes[from..nodes[element].End]);
                i = only;
                from = nodes[only].Start - 1;
            }
            else if (only >= 0 && i == nodes[only].Partner + 1)
            {
                Append(bytes[from..nodes[i - 1].End]);
                i = last;
                from = nodes[last].Start - 2;
            }

            ref readonly PlainXmlNode node = ref nodes[i];
            switch (node.Kind)
            {
                case PlainXmlKind.Element:
                    PlainXmlName name = names[node.Name];
                    if ((node.Flags & (PlainXmlFlags.Unusual | PlainXmlFlags.Prefixed)) != 0 || !ReferenceEquals(_uris[name.PrefixIndex], name.NamespaceUri))
                    {
                        Append(bytes[from..(node.Start - 1)]);
                        WriteTag(node, name, i, bytes);
                        from = node.End;
                    }
                    else if ((node.Flags & PlainXmlFlags.Empty) != 0 && bytes[node.End - 3] != (byte)' ')
                    {
                        Append(bytes[from..(node.End - 2)]);
                        Append(" />"u8);
                        from = node.End;
                    }

                    break;
                case PlainXmlKind.EndElement:
                    if ((node.Flags & PlainXmlFlags.Unusual) != 0)
                    {
                        Append(bytes[from..(node.Start - 2)]);
                        Append("</"u8);
                        AppendAscii(names[node.Name].QualifiedName);
                        Append(">"u8);
                        from = node.End;
                    }

                    Uncover(node.Partner);
                    break;
                default:
                    if ((node.Flags & PlainXmlFlags.Unusual) != 0)
                    {
                        Append(bytes[from..node.Start]);
                        AppendValue(bytes[node.Start..node.End], isAttribute: false);
                        from = node.End;
                    }

                    break;
            }
        }

        Append(bytes[from..nodes[last].End]);
    }

    /// <summary>Gives the text away with its buffer, which the caller returns to the pool.</summary>
    /// <param name="length">The length of the text.</param>
    /// <returns>The rented buffer.</returns>
    public byte[] Detach(out int length)
    {
        length = _length;
        byte[] output = _output;
        _output = [];
        _length = 0;
        return output;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_output.Length > 0)
        {
            ArrayPool<byte>.Shared.Return(_output);
            _output = [];
            _length = 0;
        }

        if (_uris.Length > 0)
        {
            ArrayPool<string?>.Shared.Return(_uris, clearArray: true);
            _uris = [];
        }
    }

    // Writes a start tag attribute by attribute. The writer writes a declaration of the text where it stands, unless the same one is in scope, and the others that the names need behind the attributes, the last one first.
    private void WriteTag(in PlainXmlNode node, PlainXmlName name, int index, ReadOnlySpan<byte> bytes)
    {
        PlainXmlNames names = _document.Names;
        List<PlainXmlName> needed = _needed ??= [];
        needed.Clear();
        Need(name, needed);
        Append("<"u8);
        AppendAscii(name.QualifiedName);
        foreach (ref readonly PlainXmlAttribute attribute in _document.AttributesOf(node))
        {
            PlainXmlName attributeName = names[attribute.Name];
            if (attributeName.IsDeclaration)
            {
                string uri = names.Intern(_document.Decode(attribute.Start, attribute.Length, attribute.Flags));
                int prefix = attributeName.PrefixIndex;
                int waiting = IndexOf(needed, prefix);
                if (waiting >= 0)
                {
                    needed.RemoveAt(waiting);
                }
                else if (ReferenceEquals(_uris[prefix], uri))
                {
                    continue;
                }

                Declare(index, prefix, uri);
            }
            else if (attributeName.Prefix.Length > 0)
            {
                Need(attributeName, needed);
            }

            Append(" "u8);
            AppendAscii(attributeName.QualifiedName);
            Append("=\""u8);
            ReadOnlySpan<byte> value = bytes.Slice(attribute.Start, attribute.Length);
            if ((attribute.Flags & PlainXmlFlags.Unusual) != 0)
            {
                AppendValue(value, isAttribute: true);
            }
            else
            {
                Append(value);
            }

            Append("\""u8);
        }

        for (int i = needed.Count - 1; i >= 0; i--)
        {
            PlainXmlName item = needed[i];
            Append(item.Prefix.Length == 0 ? " xmlns"u8 : " xmlns:"u8);
            AppendAscii(item.Prefix);
            Append("=\""u8);
            AppendAscii(item.NamespaceUri);
            Append("\""u8);
            Declare(index, item.PrefixIndex, item.NamespaceUri);
        }

        bool isEmpty = (node.Flags & PlainXmlFlags.Empty) != 0;
        Append(isEmpty ? " />"u8 : ">"u8);
        if (isEmpty)
        {
            Uncover(index);
        }
    }

    private readonly void Need(PlainXmlName name, List<PlainXmlName> needed)
    {
        if (!ReferenceEquals(_uris[name.PrefixIndex], name.NamespaceUri) && IndexOf(needed, name.PrefixIndex) < 0)
        {
            needed.Add(name);
        }
    }

    private static int IndexOf(List<PlainXmlName> names, int prefix)
    {
        for (int i = 0; i < names.Count; i++)
        {
            if (names[i].PrefixIndex == prefix)
            {
                return i;
            }
        }

        return -1;
    }

    private void Declare(int node, int prefix, string uri)
    {
        (_hidden ??= []).Add((node, prefix, _uris[prefix]));
        _uris[prefix] = uri;
    }

    private readonly void Uncover(int node)
    {
        while (_hidden is { Count: > 0 } hidden && hidden[^1].Node == node)
        {
            (_, int prefix, string? uri) = hidden[^1];
            hidden.RemoveAt(hidden.Count - 1);
            _uris[prefix] = uri;
        }
    }

    // Writes a value or a text again: a quotation mark is a reference in an attribute only, an apostrophe never, and a line end is a line feed.
    private void AppendValue(ReadOnlySpan<byte> value, bool isAttribute)
    {
        while (value.Length > 0)
        {
            int next = value.IndexOfAny("&>\"\r"u8);
            if (next < 0)
            {
                Append(value);
                return;
            }

            Append(value[..next]);
            byte character = value[next];
            int size = 1;
            if (character == (byte)'&')
            {
                character = PlainXmlDocument.ReferenceAt(value[next..], out size);
            }

            ReadOnlySpan<byte> written = character switch
            {
                (byte)'&' => "&amp;"u8,
                (byte)'<' => "&lt;"u8,
                (byte)'>' => "&gt;"u8,
                (byte)'"' => isAttribute ? "&quot;"u8 : "\""u8,
                (byte)'\'' => "'"u8,
                _ => default,
            };
            Append(written);
            value = value[(next + size)..];
        }
    }

    private void Append(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length > _output.Length - _length)
        {
            Grow(bytes.Length);
        }

        bytes.CopyTo(_output.AsSpan(_length));
        _length += bytes.Length;
    }

    private void AppendAscii(string text)
    {
        if (text.Length > _output.Length - _length)
        {
            Grow(text.Length);
        }

        _ = Ascii.FromUtf16(text, _output.AsSpan(_length), out int written);
        _length += written;
    }

    private void Grow(int more)
    {
        byte[] grown = ArrayPool<byte>.Shared.Rent(Math.Max(_length + more, _output.Length * 2));
        _output.AsSpan(0, _length).CopyTo(grown);
        ArrayPool<byte>.Shared.Return(_output);
        _output = grown;
    }
}
