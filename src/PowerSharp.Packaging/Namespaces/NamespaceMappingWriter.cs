// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Packaging.Namespaces;

/// <summary>
/// An <see cref="XmlWriter"/> that wraps the writer of a part and writes every Transitional namespace of the table of spec 06 section 6.9 as its
/// Strict counterpart, so that one format writer serves both conformance classes (FR-PKG-304). It is the writing counterpart of
/// <see cref="NamespaceNormalizingReader"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>What changes.</b> With <see cref="ConformanceClass.Strict"/>, the namespace URI of every element and attribute that the caller starts, the
/// value of every namespace declaration (<c>xmlns</c> and <c>xmlns:p</c>, however the caller writes the attribute), and the namespace that
/// <see cref="LookupPrefix"/> and <see cref="WriteQualifiedName"/> resolve. A caller therefore works with the canonical Transitional namespaces
/// (<see cref="OoxmlNamespaces"/>) throughout, and a Transitional URI that it asks about is found where it declared the Strict one. Everything
/// else passes unchanged: prefixes (a part declares <c>p</c>, <c>a</c> and <c>r</c> with the same prefixes in both classes), local names, text, and every namespace that is
/// not a Transitional namespace of the table, so the OPC, markup-compatibility and Office extension namespaces are untouched.
/// </para>
/// <para>
/// <b>What does not change.</b> Text and attribute values that merely contain a URI are not rewritten, for example the <c>uri</c> attribute of
/// <c>a:graphicData</c>: a format writer maps it with <see cref="OoxmlNamespaces.ToStrict(string)"/> when it writes it. Relationship types are
/// mapped by the relationships writer, not here (FR-PKG-304; <see cref="RelationshipsWriter"/>), and the names of elements that only Transitional has are
/// omitted by the format writer (FR-PKG-305).
/// </para>
/// <para>
/// <b>Value syntax.</b> <see cref="ValueSyntax"/> is the syntax that the format writer passes to the value codecs of chapter 04: percent strings for
/// Strict, integers for Transitional (FR-PKG-304, FR-CORE-274). With <see cref="ConformanceClass.Transitional"/> the wrapper passes everything through, so a format
/// writer has one code path for both classes.
/// </para>
/// <para>
/// <b>Content that comes from a reader.</b> <see cref="XmlWriter.WriteNode(XmlReader, bool)"/> and <see cref="XmlWriter.WriteAttributes"/> write through this
/// wrapper, so a preserved payload that was read through a <see cref="NamespaceNormalizingReader"/> is written back in Strict names; the
/// declarations on its elements are mapped like any other. The writer is synchronous: the asynchronous members of <see cref="XmlWriter"/> are not supported. The wrapped writer
/// is disposed with the wrapper.
/// </para>
/// </remarks>
public sealed class NamespaceMappingWriter : XmlWriter
{
    private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";
    private const string XmlnsPrefix = "xmlns";

    // The longest namespace URI of the table on the Transitional side: a longer declaration value cannot be mapped, so it is not held back.
    private static readonly int s_longestMappedUri = ComputeLongestMappedUri();

    private readonly XmlWriter _inner;
    private readonly bool _strict;

    // The value of the namespace declaration that is being written, held back until the attribute ends, so that the whole URI is mapped.
    private StringBuilder? _declaration;

    // True from the start of a namespace declaration to its end; the held-back value is empty when the value was passed through instead.
    private bool _inDeclaration;

    // True when something other than plain text came, or the value is longer than any mapped URI: the value goes straight to the wrapped writer.
    private bool _declarationPassThrough;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="inner">The writer of the part, positioned anywhere; the wrapper disposes it.</param>
    /// <param name="conformance">The conformance class to write; <see cref="ConformanceClass.Transitional"/> passes everything through.</param>
    /// <exception cref="ArgumentNullException"><paramref name="inner"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="conformance"/> is not a member of <see cref="ConformanceClass"/>.</exception>
    public NamespaceMappingWriter(XmlWriter inner, ConformanceClass conformance)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ValueSyntax = ConformanceDetector.GetValueSyntax(conformance);
        _inner = inner;
        Conformance = conformance;
        _strict = conformance == ConformanceClass.Strict;
    }

    /// <summary>Gets the conformance class that is written.</summary>
    public ConformanceClass Conformance { get; }

    /// <summary>Gets the value syntax of the conformance class, which format writers pass to the value codecs of chapter 04 (FR-PKG-304): Strict for Strict, Transitional otherwise.</summary>
    public OoxmlValueSyntax ValueSyntax { get; }

    /// <inheritdoc />
    public override WriteState WriteState => _inner.WriteState;

    /// <inheritdoc />
    public override XmlWriterSettings? Settings => _inner.Settings;

    /// <inheritdoc />
    public override XmlSpace XmlSpace => _inner.XmlSpace;

    /// <inheritdoc />
    public override string? XmlLang => _inner.XmlLang;

    /// <inheritdoc />
    public override void Flush()
    {
        _inner.Flush();
    }

    /// <inheritdoc />
    public override void Close()
    {
        _inner.Close();
    }

    /// <inheritdoc />
    public override string? LookupPrefix(string ns)
    {
        ArgumentNullException.ThrowIfNull(ns);
        return _inner.LookupPrefix(_strict ? OoxmlNamespaces.ToStrict(ns) : ns);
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
    public override void WriteEndDocument()
    {
        _inner.WriteEndDocument();
    }

    /// <inheritdoc />
    public override void WriteDocType(string name, string? pubid, string? sysid, string? subset)
    {
        _inner.WriteDocType(name, pubid, sysid, subset);
    }

    /// <summary>Starts an element; a Transitional namespace of the table is written as its Strict counterpart.</summary>
    /// <param name="prefix">The prefix, which is written as it is, or <see langword="null"/>.</param>
    /// <param name="localName">The local name.</param>
    /// <param name="ns">The namespace URI, or <see langword="null"/> to let the wrapped writer resolve the prefix.</param>
    public override void WriteStartElement(string? prefix, string localName, string? ns)
    {
        _inner.WriteStartElement(prefix, localName, Map(ns));
    }

    /// <inheritdoc />
    public override void WriteEndElement()
    {
        _inner.WriteEndElement();
    }

    /// <inheritdoc />
    public override void WriteFullEndElement()
    {
        _inner.WriteFullEndElement();
    }

    /// <summary>
    /// Starts an attribute; a Transitional namespace of the table is written as its Strict counterpart. For a namespace declaration the value is
    /// held back until <see cref="WriteEndAttribute"/> and mapped as a whole.
    /// </summary>
    /// <param name="prefix">The prefix, which is written as it is, or <see langword="null"/>.</param>
    /// <param name="localName">The local name.</param>
    /// <param name="ns">The namespace URI, or <see langword="null"/> to let the wrapped writer resolve the prefix.</param>
    public override void WriteStartAttribute(string? prefix, string localName, string? ns)
    {
        if (_strict && IsDeclaration(prefix, localName, ns))
        {
            _inner.WriteStartAttribute(prefix, localName, ns);
            _inDeclaration = true;
            _declarationPassThrough = false;
            _declaration?.Clear();
            return;
        }

        _inner.WriteStartAttribute(prefix, localName, Map(ns));
    }

    /// <inheritdoc />
    public override void WriteEndAttribute()
    {
        if (_inDeclaration)
        {
            if (_declaration is { Length: > 0 })
            {
                _inner.WriteString(OoxmlNamespaces.ToStrict(_declaration.ToString()));
                _declaration.Clear();
            }

            _inDeclaration = false;
            _declarationPassThrough = false;
        }

        _inner.WriteEndAttribute();
    }

    /// <inheritdoc />
    public override void WriteString(string? text)
    {
        if (text is not null && HoldBack(text.AsSpan()))
        {
            return;
        }

        _inner.WriteString(text);
    }

    /// <inheritdoc />
    public override void WriteChars(char[] buffer, int index, int count)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        if (_inDeclaration && !_declarationPassThrough)
        {
            if (index < 0 || count < 0 || count > buffer.Length - index)
            {
                throw new ArgumentOutOfRangeException(nameof(count));
            }

            if (HoldBack(buffer.AsSpan(index, count)))
            {
                return;
            }
        }

        _inner.WriteChars(buffer, index, count);
    }

    /// <inheritdoc />
    public override void WriteCharEntity(char ch)
    {
        // A character reference of a declaration value stands for the character itself, so it is held back as that character.
        if (_inDeclaration && !_declarationPassThrough && HoldBack(new ReadOnlySpan<char>(in ch)))
        {
            return;
        }

        _inner.WriteCharEntity(ch);
    }

    /// <inheritdoc />
    public override void WriteSurrogateCharEntity(char lowChar, char highChar)
    {
        if (_inDeclaration && !_declarationPassThrough)
        {
            ReadOnlySpan<char> pair = [highChar, lowChar];
            if (HoldBack(pair))
            {
                return;
            }
        }

        _inner.WriteSurrogateCharEntity(lowChar, highChar);
    }

    /// <inheritdoc />
    public override void WriteEntityRef(string name)
    {
        PassDeclarationThrough();
        _inner.WriteEntityRef(name);
    }

    /// <inheritdoc />
    public override void WriteRaw(char[] buffer, int index, int count)
    {
        PassDeclarationThrough();
        _inner.WriteRaw(buffer, index, count);
    }

    /// <inheritdoc />
    public override void WriteRaw(string data)
    {
        PassDeclarationThrough();
        _inner.WriteRaw(data);
    }

    /// <inheritdoc />
    public override void WriteBase64(byte[] buffer, int index, int count)
    {
        PassDeclarationThrough();
        _inner.WriteBase64(buffer, index, count);
    }

    /// <inheritdoc />
    public override void WriteWhitespace(string? ws)
    {
        PassDeclarationThrough();
        _inner.WriteWhitespace(ws);
    }

    /// <inheritdoc />
    public override void WriteCData(string? text)
    {
        _inner.WriteCData(text);
    }

    /// <inheritdoc />
    public override void WriteComment(string? text)
    {
        _inner.WriteComment(text);
    }

    /// <inheritdoc />
    public override void WriteProcessingInstruction(string name, string? text)
    {
        _inner.WriteProcessingInstruction(name, text);
    }

    /// <summary>Writes a qualified name whose namespace is a Transitional namespace of the table with the prefix that the Strict counterpart is bound to.</summary>
    /// <param name="localName">The local name.</param>
    /// <param name="ns">The namespace URI.</param>
    public override void WriteQualifiedName(string localName, string? ns)
    {
        if (_inDeclaration)
        {
            // The text goes through WriteString, which holds it back.
            base.WriteQualifiedName(localName, ns);
            return;
        }

        _inner.WriteQualifiedName(localName, Map(ns));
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

    private static int ComputeLongestMappedUri()
    {
        int longest = 0;
        foreach (OoxmlNamespacePair pair in OoxmlNamespaces.Table)
        {
            longest = Math.Max(longest, pair.Transitional.Length);
        }

        return longest;
    }

    // A namespace declaration is xmlns="…" or xmlns:p="…", in the namespace of xmlns or with none (the framework writers accept both).
    private static bool IsDeclaration(string? prefix, string localName, string? ns)
    {
        if (ns is { Length: > 0 } && !string.Equals(ns, XmlnsNamespace, StringComparison.Ordinal))
        {
            return false;
        }

        return string.Equals(prefix, XmlnsPrefix, StringComparison.Ordinal)
            || (string.IsNullOrEmpty(prefix) && string.Equals(localName, XmlnsPrefix, StringComparison.Ordinal));
    }

    private string? Map(string? ns)
    {
        return _strict && ns is not null ? OoxmlNamespaces.ToStrict(ns) : ns;
    }

    // Holds the text of a declaration value back; false when the text is not part of a declaration value (or is passed through) and goes to the wrapped writer.
    private bool HoldBack(ReadOnlySpan<char> text)
    {
        if (!_inDeclaration || _declarationPassThrough)
        {
            return false;
        }

        _declaration ??= new StringBuilder();
        if (_declaration.Length + text.Length > s_longestMappedUri)
        {
            // No URI of the table is that long: write what was held back and the rest as they are.
            PassDeclarationThrough();
            return false;
        }

        _ = _declaration.Append(text);
        return true;
    }

    // Writes the held-back part of a declaration value as it is, and leaves the rest of the value to the wrapped writer.
    private void PassDeclarationThrough()
    {
        if (!_inDeclaration || _declarationPassThrough)
        {
            return;
        }

        _declarationPassThrough = true;
        if (_declaration is { Length: > 0 })
        {
            _inner.WriteString(_declaration.ToString());
            _declaration.Clear();
        }
    }
}
