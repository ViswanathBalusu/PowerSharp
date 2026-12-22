// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp;

/// <summary>
/// Every custom XML part of a presentation, in file order (<see cref="Presentation.CustomXmlParts"/>; spec 07 section 4.11,
/// FR-DOM-200 to FR-DOM-202, FR-DOM-204, FR-DOM-206, FR-DOM-207).
/// </summary>
/// <remarks>
/// <para>
/// The collection lists the parts of the package, not the parts a page or shape refers to: the customer data lists refer to parts
/// of this collection by reference, a part may be referred to by several of them, and a part that none refers to stays here until it
/// is removed (FR-DOM-206). <see cref="Remove"/> and <see cref="Clear"/> drop every reference to the parts they remove (FR-DOM-204).
/// </para>
/// <para>
/// Item IDs are unique (FR-DOM-202). <c>Add</c> without an ID takes the next deterministic GUID of the ID seed of the presentation
/// (spec 07 section 6.10); <c>Add</c> with an ID refuses one that another part has. The content is checked with the secure XML reader
/// of the packaging layer before it is stored (FR-DOM-201), and its length and the number of parts are limited by
/// <c>MaxCustomXmlPartBytes</c> and <c>MaxCustomXmlParts</c>.
/// </para>
/// </remarks>
public sealed class CustomXmlPartCollection : ModelCollection<CustomXmlPart>
{
    private static readonly ResourceLimits s_defaultLimits = new();

    private readonly Presentation _presentation;
    private readonly Dictionary<Guid, CustomXmlPart> _byId = [];

    // Whether the item ID of a part was ever changed. Undoing such a change (a rollback, or undo and redo) writes the ID of the part back
    // without this collection, so from then on _byId may miss a part, or find one under an ID that it no longer has.
    private bool _itemIdsChanged;

    /// <summary>Initializes the empty collection of <paramref name="presentation"/>.</summary>
    /// <param name="presentation">The presentation that owns the parts.</param>
    internal CustomXmlPartCollection(Presentation presentation)
        : base(presentation)
    {
        _presentation = presentation;
        Limits = s_defaultLimits;
    }

    /// <summary>
    /// Gets or sets the limits that apply to the parts: <c>MaxCustomXmlParts</c>, <c>MaxCustomXmlPartBytes</c> and the XML limits of the
    /// reader that checks the content. The readers of a file set them from the limits of the load; the defaults apply otherwise.
    /// </summary>
    internal ResourceLimits Limits { get; set; }

    /// <summary>
    /// Adds a part with the next deterministic item ID, after checking that <paramref name="xml"/> is well-formed (FR-DOM-201,
    /// FR-DOM-202). The text is stored as <see cref="CustomXmlPart.SetXml"/> stores it.
    /// </summary>
    /// <param name="xml">The XML document, with or without a declaration.</param>
    /// <returns>The new part, which is the last of the collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="xml"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="xml"/> is not well-formed, has a document type declaration or declares an encoding that text cannot be stored in. Nothing changes.</exception>
    /// <exception cref="ResourceLimitExceededException">The collection holds the most parts it may, or the content is too long or nests too deeply.</exception>
    public CustomXmlPart Add(string xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        return AddCore(null, CustomXmlPart.Encode(xml), nameof(xml));
    }

    /// <summary>
    /// Adds a part with the next deterministic item ID, after checking that the bytes are a well-formed document; the bytes are stored
    /// unchanged, with their encoding and declaration (FR-DOM-201, FR-DOM-202).
    /// </summary>
    /// <param name="data">The bytes of the XML document.</param>
    /// <returns>The new part, which is the last of the collection.</returns>
    /// <exception cref="ArgumentException">The bytes are not well-formed, have a document type declaration or contain a character that XML 1.0 forbids. Nothing changes.</exception>
    /// <exception cref="ResourceLimitExceededException">The collection holds the most parts it may, or the content is too long or nests too deeply.</exception>
    public CustomXmlPart Add(ReadOnlyMemory<byte> data)
    {
        return AddCore(null, data, nameof(data));
    }

    /// <summary>Adds a part with the item ID <paramref name="itemId"/>; otherwise the same as <see cref="Add(string)"/> (FR-DOM-202).</summary>
    /// <param name="itemId">The item ID, which no other part of the presentation may have.</param>
    /// <param name="xml">The XML document, with or without a declaration.</param>
    /// <returns>The new part, which is the last of the collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="xml"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Another part has <paramref name="itemId"/>, or <paramref name="xml"/> cannot be stored. Nothing changes.</exception>
    /// <exception cref="ResourceLimitExceededException">The collection holds the most parts it may, or the content is too long or nests too deeply.</exception>
    public CustomXmlPart Add(Guid itemId, string xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        return AddCore(itemId, CustomXmlPart.Encode(xml), nameof(xml));
    }

    /// <summary>Adds a part with the item ID <paramref name="itemId"/>; otherwise the same as <see cref="Add(ReadOnlyMemory{byte})"/> (FR-DOM-202).</summary>
    /// <param name="itemId">The item ID, which no other part of the presentation may have.</param>
    /// <param name="data">The bytes of the XML document.</param>
    /// <returns>The new part, which is the last of the collection.</returns>
    /// <exception cref="ArgumentException">Another part has <paramref name="itemId"/>, or the bytes cannot be stored. Nothing changes.</exception>
    /// <exception cref="ResourceLimitExceededException">The collection holds the most parts it may, or the content is too long or nests too deeply.</exception>
    public CustomXmlPart Add(Guid itemId, ReadOnlyMemory<byte> data)
    {
        return AddCore(itemId, data, nameof(data));
    }

    /// <summary>Returns the part with the item ID <paramref name="itemId"/> (FR-DOM-202).</summary>
    /// <param name="itemId">The item ID.</param>
    /// <returns>The part, or <see langword="null"/> when no part has the ID.</returns>
    public CustomXmlPart? FindByItemId(Guid itemId)
    {
        if (_byId.TryGetValue(itemId, out CustomXmlPart? found) && (!_itemIdsChanged || (found.ItemId == itemId && Contains(found))))
        {
            return found;
        }

        if (_itemIdsChanged)
        {
            foreach (CustomXmlPart part in this)
            {
                if (part.ItemId == itemId)
                {
                    return part;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Removes <paramref name="part"/> and drops every reference to it from the customer data lists that refer to it (FR-DOM-204). The
    /// item ID is not reused.
    /// </summary>
    /// <param name="part">The part to remove.</param>
    /// <returns><see langword="true"/> when the part was removed; <see langword="false"/> when it is not in this collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="part"/> is <see langword="null"/>.</exception>
    public bool Remove(CustomXmlPart part)
    {
        ArgumentNullException.ThrowIfNull(part);
        int index = IndexOf(part);
        if (index < 0)
        {
            return false;
        }

        using var mutation = MutationScope.Begin(_presentation.VersionStamp);
        PresentationVersion stamp = _presentation.VersionStamp;
        stamp.BeginBatch();
        try
        {
            part.ClearReferences();
            _ = DetachAt(index);
        }
        finally
        {
            // One change, and one undo step, also when lists referred to the part.
            stamp.EndBatch(ChangeKind.Remove, _presentation, part, index, null);
        }

        return true;
    }

    /// <summary>Removes every part and every reference to them. Clearing an empty collection changes nothing.</summary>
    public void Clear()
    {
        if (Count == 0)
        {
            return;
        }

        using var mutation = MutationScope.Begin(_presentation.VersionStamp);
        PresentationVersion stamp = _presentation.VersionStamp;
        CustomXmlPart[] parts = [.. this];
        stamp.BeginBatch();
        try
        {
            foreach (CustomXmlPart part in parts)
            {
                part.ClearReferences();
            }

            DetachAll();
        }
        finally
        {
            stamp.EndBatch(ChangeKind.Clear, _presentation, null, -1, parts);
        }
    }

    /// <summary>
    /// Appends a part read from a file whose bytes are already in the blob store (FR-DOM-207): the content is not read and not checked,
    /// so a damaged part is kept as bytes and its <see cref="CustomXmlPart.RootElement"/> is empty. An item ID that another part has, and
    /// a part without an ID, get the next deterministic ID; the duplicate is reported with <c>PS0715</c> once per file (FR-DOM-202).
    /// </summary>
    /// <param name="blob">The blob of the bytes of the item part, which must be in the blob store of the presentation.</param>
    /// <param name="itemId">The <c>ds:itemID</c> as read, or <see langword="null"/> when the file has no properties part for the item.</param>
    /// <param name="schemaReferences">The <c>ds:schemaRef@ds:uri</c> values as read, in order, or <see langword="null"/> for none.</param>
    /// <param name="reporter">The reporter of the load, or <see langword="null"/> to report nothing.</param>
    /// <returns>The new part.</returns>
    /// <exception cref="ArgumentException"><paramref name="blob"/> is not in the blob store of the presentation.</exception>
    /// <exception cref="ResourceLimitExceededException">The collection holds the most parts it may, or the blob is longer than <c>MaxCustomXmlPartBytes</c>.</exception>
    internal CustomXmlPart AddLoaded(BlobId blob, Guid? itemId, IEnumerable<string>? schemaReferences, DiagnosticsReporter? reporter)
    {
        BlobStore store = _presentation.Blobs;
        if (!store.TryGet(blob, out IBlobSource? source))
        {
            throw new ArgumentException("The blob of the custom XML part is not in the blob store of the presentation.", nameof(blob));
        }

        EnsureRoom();
        ThrowIfTooLong(source.Length);
        Guid id;
        if (itemId is { } read && FindByItemId(read) is null)
        {
            id = read;
            _ = _presentation.Ids.TryReserveGuid(id);
        }
        else
        {
            id = NextItemId();
            if (itemId is not null)
            {
                reporter?.Report(DiagnosticDescriptors.CustomXmlRepaired, deduplicationKey: "customXmlRepaired");
            }
        }

        var part = new CustomXmlPart(this, store, blob, source.Length, id, root: null);
        if (schemaReferences is not null)
        {
            part.SetSchemaReferences(schemaReferences);
        }

        AttachLast(part);
        return part;
    }

    /// <summary>Changes the item ID of a part after checking that no other part of the collection has it (FR-DOM-202).</summary>
    /// <param name="part">The part.</param>
    /// <param name="itemId">The new ID.</param>
    /// <exception cref="ArgumentException">Another part has the ID. Nothing changes.</exception>
    internal void ChangeItemId(CustomXmlPart part, Guid itemId)
    {
        if (IndexOf(part) < 0)
        {
            part.SetItemIdCore(itemId);
            return;
        }

        if (FindByItemId(itemId) is { } other && !ReferenceEquals(other, part))
        {
            throw new ArgumentException("Another custom XML part has the item ID " + itemId.ToString("D") + " (FR-DOM-202).", nameof(itemId));
        }

        using var mutation = MutationScope.Begin(_presentation.VersionStamp);
        _itemIdsChanged = true;
        _ = _byId.Remove(part.ItemId);
        _byId[itemId] = part;
        _ = _presentation.Ids.TryReserveGuid(itemId);
        part.SetItemIdCore(itemId);
    }

    /// <summary>
    /// Checks that <paramref name="data"/> is a well-formed XML document with the secure reader of the packaging layer: no document type
    /// declaration, no external resource, the XML limits of the collection, and no character that XML 1.0 forbids (FR-DOM-201).
    /// </summary>
    /// <param name="data">The bytes.</param>
    /// <param name="paramName">The name of the parameter that holds them, for the exception.</param>
    /// <returns>The name of the root element.</returns>
    /// <exception cref="ArgumentException">The bytes are not a well-formed document.</exception>
    /// <exception cref="ResourceLimitExceededException">The bytes are longer than <c>MaxCustomXmlPartBytes</c> or exceed an XML limit.</exception>
    internal XmlQualifiedName CheckWellFormed(ReadOnlyMemory<byte> data, string paramName)
    {
        ThrowIfTooLong(data.Length);
        try
        {
            return ScanRoot(data, wholeDocument: true)
                ?? throw new ArgumentException("The custom XML has no root element.", paramName);
        }
        catch (XmlException exception)
        {
            throw new ArgumentException("The custom XML is not well-formed: " + exception.Message, paramName, exception);
        }
        catch (CorruptDocumentException exception)
        {
            throw new ArgumentException("The custom XML contains a character that XML 1.0 forbids: " + exception.Message, paramName, exception);
        }
    }

    /// <summary>
    /// Reads the root element of stored bytes without checking the rest of the document; a part that is damaged before its root element
    /// has the empty name (FR-DOM-200).
    /// </summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The root element, or <see cref="XmlQualifiedName.Empty"/>.</returns>
    /// <exception cref="ResourceLimitExceededException">An XML limit is exceeded before the root element.</exception>
    internal XmlQualifiedName ReadRootName(ReadOnlyMemory<byte> data)
    {
        try
        {
            return ScanRoot(data, wholeDocument: false) ?? XmlQualifiedName.Empty;
        }
        catch (Exception exception) when (exception is XmlException or CorruptDocumentException)
        {
            return XmlQualifiedName.Empty;
        }
    }

    /// <summary>Throws <c>PS0511</c> when <paramref name="length"/> is longer than <c>MaxCustomXmlPartBytes</c> or cannot be held in one array.</summary>
    /// <param name="length">The length in bytes.</param>
    /// <exception cref="ResourceLimitExceededException">The length is over the limit.</exception>
    internal void ThrowIfTooLong(long length)
    {
        long limit = Limits.MaxCustomXmlPartBytes;
        if (length > limit || length > Array.MaxLength)
        {
            Reporter().ThrowLimitExceeded(LimitIds.MaxCustomXmlPartBytes, limit, length);
        }
    }

    /// <inheritdoc/>
    private protected override void OnAttaching(CustomXmlPart item)
    {
        if (FindByItemId(item.ItemId) is { } other && !ReferenceEquals(other, item))
        {
            throw new ArgumentException("Another custom XML part has the item ID " + item.ItemId.ToString("D") + " (FR-DOM-202).", nameof(item));
        }
    }

    /// <inheritdoc/>
    private protected override void OnAttached(CustomXmlPart item)
    {
        _byId[item.ItemId] = item;
    }

    /// <inheritdoc/>
    private protected override void OnDetached(CustomXmlPart item)
    {
        _ = _byId.Remove(item.ItemId);
    }

    private CustomXmlPart AddCore(Guid? requestedId, ReadOnlyMemory<byte> data, string paramName)
    {
        EnsureRoom();
        XmlQualifiedName root = CheckWellFormed(data, paramName);
        if (requestedId is { } requested && FindByItemId(requested) is not null)
        {
            throw new ArgumentException("Another custom XML part has the item ID " + requested.ToString("D") + " (FR-DOM-202).", nameof(requestedId));
        }

        BlobStore store = _presentation.Blobs;
        Guid id;
        if (requestedId is { } given)
        {
            id = given;
            _ = _presentation.Ids.TryReserveGuid(id);
        }
        else
        {
            id = NextItemId();
        }

        BlobId blob = store.Add(data.Span);
        var part = new CustomXmlPart(this, store, blob, data.Length, id, root);
        AttachLast(part);
        return part;
    }

    // The ids that readers and callers gave are reserved with the allocator, which never returns a reserved one; the loop only guards
    // that promise.
    private Guid NextItemId()
    {
        Guid id = _presentation.Ids.NewCustomXmlItemId();
        while (FindByItemId(id) is not null)
        {
            id = _presentation.Ids.NewCustomXmlItemId();
        }

        return id;
    }

    // A reader over the bytes with the secure settings: DTDs are prohibited, nothing is resolved, and a character XML 1.0 forbids is an
    // error rather than replaced, because the bytes are stored as given (FR-DOM-201). The scope has a reporter of its own, which it
    // completes when it ends; the diagnostics of the presentation are not touched.
    private XmlQualifiedName? ScanRoot(ReadOnlyMemory<byte> data, bool wholeDocument)
    {
        var options = new SafeXmlReaderOptions(XmlDtdPolicy.Prohibit, RecoverInvalidCharacters: false) { ReportNonUtfEncoding = false };
        using var scope = new OperationScope(Limits, new DiagnosticsReporter(DiagnosticsSinks.Null));
        using MemoryStream stream = MemoryOf(data);
        using XmlReader reader = SafeXml.CreateReader(stream, options, scope);
        XmlQualifiedName? root = null;
        while (reader.Read())
        {
            if (root is null && reader.NodeType == XmlNodeType.Element)
            {
                root = new XmlQualifiedName(reader.LocalName, reader.NamespaceURI);
                if (!wholeDocument)
                {
                    break;
                }
            }
        }

        scope.Complete();
        return root;
    }

    private static MemoryStream MemoryOf(ReadOnlyMemory<byte> data)
    {
        return MemoryMarshal.TryGetArray(data, out ArraySegment<byte> segment) && segment.Array is { } array
            ? new MemoryStream(array, segment.Offset, segment.Count, writable: false)
            : new MemoryStream(data.ToArray(), writable: false);
    }

    private void EnsureRoom()
    {
        long limit = Limits.MaxCustomXmlParts;
        if (Count >= limit)
        {
            Reporter().ThrowLimitExceeded(LimitIds.MaxCustomXmlParts, limit, (long)Count + 1);
        }
    }

    private DiagnosticsReporter Reporter()
    {
        return _presentation.EditDiagnostics ?? new DiagnosticsReporter(DiagnosticsSinks.Null);
    }
}
