// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Linq;
using System.Text;
using System.Xml;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>
/// An <see cref="XmlWriter"/> that passes to another writer only what an <see cref="OdfTargetProfile"/> allows (FR-ODP-392): an element or attribute
/// that the profile does not allow is not written, an element that is not written takes its content with it, and a namespace declaration of a
/// namespace that is not allowed is left out. The characters that XML 1.0 forbids are dropped from the text and the values: a damaged file can have them in any string of the model.
/// </summary>
/// <remarks>
/// A namespace declaration is held until its value is known, because the namespace it declares is only known from the value. Everything else is
/// decided from the namespace name that the caller gave. The wrapper owns nothing: disposing it does not close the inner writer.
/// </remarks>
internal sealed class OdfProfileXmlWriter : XmlWriter
{
    private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";

    private static readonly SearchValues<char> s_forbidden = SearchValues.Create(
        "\u0000\u0001\u0002\u0003\u0004\u0005\u0006\u0007\u0008\u000B\u000C\u000E\u000F\u0010\u0011\u0012\u0013\u0014\u0015\u0016\u0017\u0018\u0019\u001A\u001B\u001C\u001D\u001E\u001F\uFFFE\uFFFF");

    private readonly XmlWriter _inner;
    private readonly OdfTargetProfile? _profile;
    private int _skippedElements;
    private bool _skippingAttribute;
    private StringBuilder? _declaration;
    private string _declarationPrefix = string.Empty;
    private string _declarationLocalName = string.Empty;

    /// <summary>Initializes a wrapper.</summary>
    /// <param name="inner">The writer that receives what is allowed.</param>
    /// <param name="profile">The profile that decides.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public OdfProfileXmlWriter(XmlWriter inner, OdfTargetProfile profile)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(profile);
        _inner = inner;
        _profile = profile;
    }

    private OdfProfileXmlWriter(XmlWriter inner)
    {
        _inner = inner;
    }

    /// <inheritdoc/>
    public override WriteState WriteState => _inner.WriteState;

    /// <inheritdoc/>
    public override XmlWriterSettings? Settings => _inner.Settings;

    private bool Dropping => _skippedElements > 0 || _skippingAttribute;

    /// <summary>Wraps a callback that writes a fragment, so that only the forbidden characters are dropped: the profile decides when the fragment gets into its part.</summary>
    /// <param name="write">The callback.</param>
    /// <returns>A callback to give to the writer in its place.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="write"/> is <see langword="null"/>.</exception>
    internal static Action<XmlWriter> DropForbiddenCharacters(Action<XmlWriter> write)
    {
        ArgumentNullException.ThrowIfNull(write);
        return xml =>
        {
            using var clean = new OdfProfileXmlWriter(xml);
            write(clean);
        };
    }

    /// <inheritdoc/>
    public override void WriteStartDocument()
    {
        _inner.WriteStartDocument();
    }

    /// <inheritdoc/>
    public override void WriteStartDocument(bool standalone)
    {
        _inner.WriteStartDocument(standalone);
    }

    /// <inheritdoc/>
    public override void WriteEndDocument()
    {
        _inner.WriteEndDocument();
    }

    /// <inheritdoc/>
    public override void WriteDocType(string name, string? pubid, string? sysid, string? subset)
    {
        _inner.WriteDocType(name, pubid, sysid, subset);
    }

    /// <inheritdoc/>
    public override void WriteStartElement(string? prefix, string localName, string? ns)
    {
        if (_skippedElements > 0)
        {
            _skippedElements++;
            return;
        }

        if (_profile?.Allows(ns, localName, isElement: true) == false)
        {
            _skippedElements = 1;
            return;
        }

        _inner.WriteStartElement(prefix, localName, ns);
    }

    /// <inheritdoc/>
    public override void WriteEndElement()
    {
        if (_skippedElements > 0)
        {
            _skippedElements--;
            return;
        }

        _inner.WriteEndElement();
    }

    /// <inheritdoc/>
    public override void WriteFullEndElement()
    {
        if (_skippedElements > 0)
        {
            _skippedElements--;
            return;
        }

        _inner.WriteFullEndElement();
    }

    /// <inheritdoc/>
    public override void WriteStartAttribute(string? prefix, string localName, string? ns)
    {
        if (_skippedElements > 0)
        {
            _skippingAttribute = true;
            return;
        }

        if (IsNamespaceDeclaration(prefix, localName))
        {
            _declaration = new StringBuilder();
            _declarationPrefix = prefix ?? string.Empty;
            _declarationLocalName = localName;
            return;
        }

        if (_profile?.Allows(ns, localName, isElement: false) == false)
        {
            _skippingAttribute = true;
            return;
        }

        _inner.WriteStartAttribute(prefix, localName, ns);
    }

    /// <inheritdoc/>
    public override void WriteEndAttribute()
    {
        if (_declaration is { } declaration)
        {
            _declaration = null;
            string uri = declaration.ToString();
            if (_profile?.AllowsNamespace(uri) != false)
            {
                _inner.WriteStartAttribute(_declarationPrefix.Length == 0 ? null : _declarationPrefix, _declarationLocalName, XmlnsNamespace);
                _inner.WriteString(uri);
                _inner.WriteEndAttribute();
            }

            return;
        }

        if (_skippingAttribute)
        {
            _skippingAttribute = false;
            return;
        }

        _inner.WriteEndAttribute();
    }

    /// <inheritdoc/>
    public override void WriteCData(string? text)
    {
        if (!Dropping && _declaration is null)
        {
            _inner.WriteCData(Clean(text));
        }
    }

    /// <inheritdoc/>
    public override void WriteComment(string? text)
    {
        if (!Dropping && _declaration is null)
        {
            _inner.WriteComment(Clean(text));
        }
    }

    /// <inheritdoc/>
    public override void WriteProcessingInstruction(string name, string? text)
    {
        if (!Dropping && _declaration is null)
        {
            _inner.WriteProcessingInstruction(name, text);
        }
    }

    /// <inheritdoc/>
    public override void WriteEntityRef(string name)
    {
        if (!Dropping && _declaration is null)
        {
            _inner.WriteEntityRef(name);
        }
    }

    /// <inheritdoc/>
    public override void WriteCharEntity(char ch)
    {
        if (_declaration is { } declaration)
        {
            _ = declaration.Append(ch);
        }
        else if (!Dropping && !s_forbidden.Contains(ch))
        {
            _inner.WriteCharEntity(ch);
        }
    }

    /// <inheritdoc/>
    public override void WriteWhitespace(string? ws)
    {
        if (_declaration is { } declaration)
        {
            _ = declaration.Append(ws);
        }
        else if (!Dropping)
        {
            _inner.WriteWhitespace(ws);
        }
    }

    /// <inheritdoc/>
    public override void WriteString(string? text)
    {
        if (_declaration is { } declaration)
        {
            _ = declaration.Append(text);
        }
        else if (!Dropping)
        {
            _inner.WriteString(Clean(text));
        }
    }

    /// <inheritdoc/>
    public override void WriteSurrogateCharEntity(char lowChar, char highChar)
    {
        if (_declaration is { } declaration)
        {
            _ = declaration.Append(highChar).Append(lowChar);
        }
        else if (!Dropping)
        {
            _inner.WriteSurrogateCharEntity(lowChar, highChar);
        }
    }

    /// <inheritdoc/>
    public override void WriteChars(char[] buffer, int index, int count)
    {
        if (_declaration is { } declaration)
        {
            _ = declaration.Append(buffer, index, count);
        }
        else if (!Dropping)
        {
            // Text that comes in chunks can have the halves of a pair in two of them.
            if (buffer.AsSpan(index, count).IndexOfAny(s_forbidden) >= 0)
            {
                buffer = [.. buffer.AsSpan(index, count).ToArray().Where(static c => !s_forbidden.Contains(c))];
                (index, count) = (0, buffer.Length);
            }

            _inner.WriteChars(buffer, index, count);
        }
    }

    /// <inheritdoc/>
    public override void WriteRaw(char[] buffer, int index, int count)
    {
        if (_declaration is { } declaration)
        {
            _ = declaration.Append(buffer, index, count);
        }
        else if (!Dropping)
        {
            _inner.WriteRaw(buffer, index, count);
        }
    }

    /// <inheritdoc/>
    public override void WriteRaw(string data)
    {
        if (_declaration is { } declaration)
        {
            _ = declaration.Append(data);
        }
        else if (!Dropping)
        {
            _inner.WriteRaw(data);
        }
    }

    /// <inheritdoc/>
    public override void WriteBase64(byte[] buffer, int index, int count)
    {
        if (_declaration is { } declaration)
        {
            _ = declaration.Append(Convert.ToBase64String(buffer, index, count));
        }
        else if (!Dropping)
        {
            _inner.WriteBase64(buffer, index, count);
        }
    }

    /// <inheritdoc/>
    public override void Flush()
    {
        _inner.Flush();
    }

    /// <inheritdoc/>
    public override string? LookupPrefix(string ns)
    {
        return _inner.LookupPrefix(ns);
    }

    // Without the characters that XML 1.0 forbids: control characters, U+FFFE, U+FFFF and surrogates without their other half.
    private static string? Clean(string? text)
    {
        if (text is null || (text.AsSpan().IndexOfAny(s_forbidden) < 0 && !HasLoneSurrogate(text)))
        {
            return text;
        }

        var result = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsSurrogatePair(text, i))
            {
                _ = result.Append(text, i, 2);
                i++;
            }
            else if (XmlConvert.IsXmlChar(text[i]))
            {
                _ = result.Append(text[i]);
            }
        }

        return result.ToString();
    }

    private static bool HasLoneSurrogate(string text)
    {
        for (int i = text.AsSpan().IndexOfAnyInRange('\uD800', '\uDFFF'); i >= 0 && i < text.Length; i++)
        {
            if (char.IsSurrogatePair(text, i))
            {
                i++;
            }
            else if (char.IsSurrogate(text[i]))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsNamespaceDeclaration(string? prefix, string localName)
    {
        return string.Equals(prefix, "xmlns", StringComparison.Ordinal) || (string.IsNullOrEmpty(prefix) && string.Equals(localName, "xmlns", StringComparison.Ordinal));
    }
}
