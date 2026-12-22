// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text;
using System.Threading;
using System.Xml;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp;

/// <summary>
/// A custom XML part of a presentation: an XML document that an application stores in the package next to the slides, its item ID
/// and the schema URIs it declares (<c>customXml/itemN.xml</c> and its <c>ds:datastoreItem</c> properties part, ECMA-376 Part 1
/// section 22.5; spec 07 section 4.11, FR-DOM-200 to FR-DOM-202, FR-DOM-206, FR-DOM-207, SR-DOM-070).
/// </summary>
/// <remarks>
/// <para>
/// The bytes of the part are kept in the blob store of the presentation exactly as given, with their encoding, byte order mark and XML
/// declaration (FR-DOM-201, FR-DOM-207), and are read only when <see cref="Data"/>, <see cref="GetXml"/> or <see cref="RootElement"/>
/// is used, so a part that nobody asks for costs no memory. <see cref="SetData"/> and <see cref="SetXml"/> check that the new content
/// is well-formed with the secure XML reader of the packaging layer, which prohibits document type declarations and fetches nothing,
/// and refuse it with an <see cref="ArgumentException"/> otherwise. A part read from a file is not checked until it is used: damaged
/// bytes are kept and <see cref="RootElement"/> is then <see cref="XmlQualifiedName.Empty"/>.
/// </para>
/// <para>
/// A part belongs to <see cref="Presentation.CustomXmlParts"/> until <see cref="Remove"/>. The customer data lists of the presentation,
/// the pages and the shapes refer to parts by reference; a part that several of them refer to stays one part, dropping one reference
/// leaves it in the presentation, and removing the part drops every reference to it (FR-DOM-204, FR-DOM-206).
/// </para>
/// </remarks>
public sealed class CustomXmlPart : ModelNode
{
    private const int DeclarationScanLength = 512;
    private static readonly ReadOnlyCollection<string> s_noSchemaReferences = new([]);

    private readonly CustomXmlPartCollection _collection;
    private readonly BlobStore _store;
    private readonly List<ICustomXmlReferrer> _referrers = [];
    private ReadOnlyCollection<string> _schemaReferences = s_noSchemaReferences;
    private BlobId _blob;
    private long _length;
    private Guid _itemId;
    private XmlQualifiedName? _root;

    /// <summary>Initializes a detached part. The collection creates parts.</summary>
    /// <param name="collection">The collection that creates the part and supplies its limits and diagnostics.</param>
    /// <param name="store">The blob store that holds the bytes.</param>
    /// <param name="blob">The blob that holds the bytes.</param>
    /// <param name="length">The length of the blob in bytes.</param>
    /// <param name="itemId">The item ID, already checked for uniqueness.</param>
    /// <param name="root">The root element when it is known, or <see langword="null"/> to read it on first use.</param>
    internal CustomXmlPart(CustomXmlPartCollection collection, BlobStore store, BlobId blob, long length, Guid itemId, XmlQualifiedName? root)
    {
        _collection = collection;
        _store = store;
        _blob = blob;
        _length = length;
        _itemId = itemId;
        _root = root;
    }

    /// <summary>
    /// Gets or sets the item ID (<c>ds:datastoreItem@ds:itemID</c>, FR-DOM-200). It is unique among the parts of the presentation
    /// (FR-DOM-202): a new part gets a deterministic GUID from the ID seed of the presentation (spec 07 section 6.10).
    /// </summary>
    /// <exception cref="ArgumentException">Another part of the presentation has the new ID. Nothing changes.</exception>
    public Guid ItemId
    {
        get => _itemId;
        set
        {
            if (value != _itemId)
            {
                _collection.ChangeItemId(this, value);
            }
        }
    }

    /// <summary>
    /// Gets the schema URIs the part declares (<c>ds:schemaRefs/ds:schemaRef@ds:uri</c>, FR-DOM-200), in order. Empty when it
    /// declares none. <see cref="SetSchemaReferences"/> changes them.
    /// </summary>
    public IReadOnlyList<string> SchemaReferences => _schemaReferences;

    /// <summary>
    /// Gets the bytes of the part exactly as stored, including the byte order mark and the XML declaration (FR-DOM-201). They are read
    /// from the blob store on each call, so keep the result when it is used more than once.
    /// </summary>
    /// <exception cref="ResourceLimitExceededException">The stored bytes are longer than <c>MaxCustomXmlPartBytes</c>.</exception>
    public ReadOnlyMemory<byte> Data => ReadData();

    /// <summary>
    /// Gets the name and namespace of the root element, or <see cref="XmlQualifiedName.Empty"/> when a part read from a file is not
    /// well-formed before its root element (FR-DOM-200). The first call reads the bytes; the result is remembered until the content
    /// is replaced.
    /// </summary>
    public XmlQualifiedName RootElement
    {
        get
        {
            XmlQualifiedName? known = Volatile.Read(ref _root);
            if (known is not null)
            {
                return known;
            }

            XmlQualifiedName read = _collection.ReadRootName(ReadData());
            Volatile.Write(ref _root, read);
            return read;
        }
    }

    /// <summary>Gets the number of lists that refer to the part (FR-DOM-206).</summary>
    internal int ReferenceCount => _referrers.Count;

    /// <summary>Gets the length of the stored bytes without reading them.</summary>
    internal long Length => _length;

    /// <summary>
    /// Gets the blob that holds the bytes; the writer of the package part registers it. It stays in the blob store of the presentation.
    /// </summary>
    internal BlobId Blob => _blob;

    /// <summary>
    /// Returns the content as text (FR-DOM-200): the bytes are decoded as UTF-16 when they start with a UTF-16 byte order mark or with
    /// an XML declaration in UTF-16, as the encoding the XML declaration names when that encoding is known to the framework, and
    /// as UTF-8 otherwise. A byte order mark is not part of the text; the XML declaration is.
    /// </summary>
    /// <returns>The text of the part.</returns>
    /// <exception cref="ResourceLimitExceededException">The stored bytes are longer than <c>MaxCustomXmlPartBytes</c>.</exception>
    public string GetXml()
    {
        return Decode(ReadData().Span);
    }

    /// <summary>
    /// Replaces the content with <paramref name="xml"/> after checking that it is well-formed (FR-DOM-201). The text is stored in UTF-8
    /// without a byte order mark, or in UTF-16 little endian (big endian for <c>utf-16be</c>) with a byte order mark when its XML
    /// declaration says <c>utf-16</c>, so that the stored bytes agree with the declaration; any other declared encoding is refused, and
    /// <see cref="SetData"/> stores bytes in any encoding. Setting content equal to the stored bytes changes nothing.
    /// </summary>
    /// <param name="xml">The XML document, with or without a declaration.</param>
    /// <exception cref="ArgumentNullException"><paramref name="xml"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="xml"/> is not a well-formed document, has a document type declaration, or declares an encoding that the text
    /// cannot be stored in. Nothing changes.
    /// </exception>
    /// <exception cref="ResourceLimitExceededException">The encoded text is longer than <c>MaxCustomXmlPartBytes</c> or nests deeper than the limits allow.</exception>
    public void SetXml(string xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        Replace(Encode(xml), nameof(xml));
    }

    /// <summary>
    /// Replaces the content with the bytes <paramref name="xml"/> after checking that they are a well-formed document (FR-DOM-201).
    /// The bytes are stored unchanged, in UTF-8, UTF-16 or any other encoding the XML declaration names. Setting bytes equal to the
    /// stored ones changes nothing.
    /// </summary>
    /// <param name="xml">The bytes of the XML document.</param>
    /// <exception cref="ArgumentException">
    /// The bytes are not a well-formed document, have a document type declaration or contain a character that XML 1.0 forbids.
    /// Nothing changes.
    /// </exception>
    /// <exception cref="ResourceLimitExceededException">The bytes are longer than <c>MaxCustomXmlPartBytes</c> or nest deeper than the limits allow.</exception>
    public void SetData(ReadOnlyMemory<byte> xml)
    {
        Replace(xml, nameof(xml));
    }

    /// <summary>
    /// Replaces the schema URIs of the part (<c>ds:schemaRef@ds:uri</c>, FR-DOM-200). The URIs are kept as given, in order, and are
    /// not interpreted. Setting the URIs the part already has changes nothing.
    /// </summary>
    /// <param name="uris">The URIs; may be empty.</param>
    /// <exception cref="ArgumentNullException"><paramref name="uris"/> or one of its items is <see langword="null"/>.</exception>
    public void SetSchemaReferences(IEnumerable<string> uris)
    {
        ArgumentNullException.ThrowIfNull(uris);
        var copy = new List<string>();
        foreach (string uri in uris)
        {
            copy.Add(uri ?? throw new ArgumentNullException(nameof(uris), "A schema reference must not be null."));
        }

        if (SameReferences(copy))
        {
            return;
        }

        ModelProperty.WillSet(this, ref _schemaReferences);
        _schemaReferences = copy.Count == 0 ? s_noSchemaReferences : new ReadOnlyCollection<string>(copy);
        OnChanged(ChangeKind.Property);
    }

    /// <summary>
    /// Removes the part from <see cref="Presentation.CustomXmlParts"/> and drops every reference to it from the customer data lists of
    /// the presentation, the pages and the shapes (FR-DOM-204). Does nothing for a part that was removed already.
    /// </summary>
    public void Remove()
    {
        _ = _collection.Remove(this);
    }

    /// <summary>
    /// Records that a list refers to this part (FR-DOM-206). The customer data lists call it when they take the part.
    /// </summary>
    /// <param name="referrer">The list.</param>
    /// <returns><see langword="true"/> when the reference is new; <see langword="false"/> when the list referred to the part already.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="referrer"/> is <see langword="null"/>.</exception>
    internal bool AddReference(ICustomXmlReferrer referrer)
    {
        ArgumentNullException.ThrowIfNull(referrer);
        if (IndexOfReferrer(referrer) >= 0)
        {
            return false;
        }

        ModelJournal.ListChanging(this, _referrers, recorded: false);
        _referrers.Add(referrer);
        return true;
    }

    /// <summary>
    /// Drops the reference of a list that no longer refers to the part. The part stays in the presentation, also when it was the last
    /// reference (FR-DOM-206).
    /// </summary>
    /// <param name="referrer">The list.</param>
    /// <returns><see langword="true"/> when the list referred to the part; <see langword="false"/> otherwise.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="referrer"/> is <see langword="null"/>.</exception>
    internal bool ReleaseReference(ICustomXmlReferrer referrer)
    {
        ArgumentNullException.ThrowIfNull(referrer);
        int index = IndexOfReferrer(referrer);
        if (index < 0)
        {
            return false;
        }

        ModelJournal.ListChanging(this, _referrers, recorded: false);
        _referrers.RemoveAt(index);
        return true;
    }

    /// <summary>
    /// Tells every list that refers to the part to forget it and clears the references; the collection calls it when the part is
    /// removed (FR-DOM-204).
    /// </summary>
    internal void ClearReferences()
    {
        if (_referrers.Count == 0)
        {
            return;
        }

        ICustomXmlReferrer[] snapshot = [.. _referrers];
        ModelJournal.ListChanging(this, _referrers, recorded: false);
        _referrers.Clear();
        foreach (ICustomXmlReferrer referrer in snapshot)
        {
            referrer.OnCustomXmlPartRemoved(this);
        }
    }

    /// <summary>Stores the item ID after the collection has checked it.</summary>
    /// <param name="itemId">The new ID.</param>
    internal void SetItemIdCore(Guid itemId)
    {
        ModelProperty.WillSet(this, ref _itemId);
        _itemId = itemId;
        OnChanged(ChangeKind.Property);
    }

    private void Replace(ReadOnlyMemory<byte> data, string paramName)
    {
        XmlQualifiedName root = _collection.CheckWellFormed(data, paramName);
        BlobId id = _store.Add(data.Span);
        if (id.Equals(_blob))
        {
            Volatile.Write(ref _root, root);
            return;
        }

        ModelProperty.WillSet(this, ref _blob);
        _blob = id;
        ModelProperty.WillSet(this, ref _length);
        _length = data.Length;
        ModelProperty.WillSet(this, ref _root);
        Volatile.Write(ref _root, root);
        OnChanged(ChangeKind.Property);
    }

    // The bytes from the blob store: the resident memory when there is some, otherwise one array of the exact length. The length is
    // checked against the limit first, so damaged or oversized content never sizes an allocation.
    private ReadOnlyMemory<byte> ReadData()
    {
        IBlobSource source = _store.Get(_blob);
        if (source.TryGetMemory(out ReadOnlyMemory<byte> resident))
        {
            return resident;
        }

        long length = source.Length;
        _collection.ThrowIfTooLong(length);
        byte[] buffer = new byte[length];
        using System.IO.Stream stream = source.OpenRead();
        stream.ReadExactly(buffer);
        return buffer;
    }

    private bool SameReferences(List<string> other)
    {
        if (other.Count != _schemaReferences.Count)
        {
            return false;
        }

        for (int i = 0; i < other.Count; i++)
        {
            if (!string.Equals(other[i], _schemaReferences[i], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private int IndexOfReferrer(ICustomXmlReferrer referrer)
    {
        for (int i = 0; i < _referrers.Count; i++)
        {
            if (ReferenceEquals(_referrers[i], referrer))
            {
                return i;
            }
        }

        return -1;
    }

    private static string Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            return Encoding.Unicode.GetString(bytes[2..]);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            return Encoding.BigEndianUnicode.GetString(bytes[2..]);
        }

        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            return Encoding.UTF8.GetString(bytes[3..]);
        }

        // "<?" without a byte order mark: the two ways a writer can lay out the first two characters of UTF-16.
        if (bytes.Length >= 4 && bytes[0] == 0x3C && bytes[1] == 0x00 && bytes[2] == 0x3F && bytes[3] == 0x00)
        {
            return Encoding.Unicode.GetString(bytes);
        }

        if (bytes.Length >= 4 && bytes[0] == 0x00 && bytes[1] == 0x3C && bytes[2] == 0x00 && bytes[3] == 0x3F)
        {
            return Encoding.BigEndianUnicode.GetString(bytes);
        }

        string? declared = DeclaredEncoding(ReadDeclarationText(bytes));
        if (declared is not null && !IsUtf8Name(declared) && TryGetEncoding(declared) is { } encoding)
        {
            return encoding.GetString(bytes);
        }

        return Encoding.UTF8.GetString(bytes);
    }

    internal static byte[] Encode(string xml)
    {
        string? declared = DeclaredEncoding(xml.AsSpan().TrimStart('\uFEFF'));
        try
        {
            if (declared is null || IsUtf8Name(declared))
            {
                return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetBytes(xml);
            }

            if (IsUtf16Name(declared, out bool bigEndian))
            {
                var utf16 = new UnicodeEncoding(bigEndian, byteOrderMark: true, throwOnInvalidBytes: true);
                byte[] preamble = utf16.GetPreamble();
                byte[] body = utf16.GetBytes(xml);
                byte[] all = new byte[preamble.Length + body.Length];
                preamble.CopyTo(all, 0);
                body.CopyTo(all, preamble.Length);
                return all;
            }
        }
        catch (EncoderFallbackException exception)
        {
            throw new ArgumentException("The text contains a lone surrogate and cannot be stored: " + exception.Message, nameof(xml), exception);
        }

        throw new ArgumentException(
            "The XML declaration names the encoding '" + declared + "', but text can be stored only in UTF-8 or UTF-16; use SetData for bytes in another encoding.",
            nameof(xml));
    }

    // The first characters of the bytes as Latin-1, enough to read an XML declaration of an ASCII-compatible encoding.
    private static string ReadDeclarationText(ReadOnlySpan<byte> bytes)
    {
        return Encoding.Latin1.GetString(bytes[..Math.Min(bytes.Length, DeclarationScanLength)]);
    }

    // The value of the encoding pseudo-attribute of the XML declaration at the start of the text, or null when there is none.
    private static string? DeclaredEncoding(ReadOnlySpan<char> text)
    {
        if (!text.StartsWith("<?xml", StringComparison.Ordinal) || text.Length < 6 || !char.IsWhiteSpace(text[5]))
        {
            return null;
        }

        int end = text.IndexOf("?>", StringComparison.Ordinal);
        if (end < 0)
        {
            return null;
        }

        ReadOnlySpan<char> declaration = text[5..end];
        int at = declaration.IndexOf("encoding", StringComparison.Ordinal);
        if (at < 0)
        {
            return null;
        }

        ReadOnlySpan<char> rest = declaration[(at + "encoding".Length)..].TrimStart();
        if (rest.Length == 0 || rest[0] != '=')
        {
            return null;
        }

        rest = rest[1..].TrimStart();
        if (rest.Length == 0 || rest[0] is not ('"' or '\''))
        {
            return null;
        }

        int close = rest[1..].IndexOf(rest[0]);
        return close < 0 ? null : rest.Slice(1, close).ToString();
    }

    private static bool IsUtf8Name(string name)
    {
        return name.Equals("utf-8", StringComparison.OrdinalIgnoreCase) || name.Equals("utf8", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsUtf16Name(string name, out bool bigEndian)
    {
        bigEndian = name.Equals("utf-16be", StringComparison.OrdinalIgnoreCase);
        return bigEndian
            || name.Equals("utf-16", StringComparison.OrdinalIgnoreCase)
            || name.Equals("utf-16le", StringComparison.OrdinalIgnoreCase)
            || name.Equals("utf16", StringComparison.OrdinalIgnoreCase);
    }

    private static Encoding? TryGetEncoding(string name)
    {
        try
        {
            return CodePagesEncodingProvider.Instance.GetEncoding(name) ?? Encoding.GetEncoding(name);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}

/// <summary>
/// A list that refers to custom XML parts (the customer data of the presentation, a page or a shape, FR-DOM-203). The part counts its
/// references and tells each list to forget it when it is removed (FR-DOM-204).
/// </summary>
internal interface ICustomXmlReferrer
{
    /// <summary>
    /// Drops <paramref name="part"/> from the list of parts. The part has already cleared its references, so the list must not call
    /// <see cref="CustomXmlPart.ReleaseReference"/>.
    /// </summary>
    /// <param name="part">The removed part.</param>
    void OnCustomXmlPartRemoved(CustomXmlPart part);
}
