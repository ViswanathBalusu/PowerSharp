// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Xml;

namespace PowerSharp.Formats.Pptx.Preservation;

/// <summary>
/// Writes a preserved <c>ext</c> element back into a part (FR-PPTX-105, SR-PPTX-040): the payload of the extension, with its prefixes declared and its markup
/// compatibility restored by the payload emitter. <see cref="ExtensionListHandler.Write"/> takes it as a delegate so that the extension list does not depend on how
/// payloads are emitted.
/// </summary>
/// <param name="writer">The writer, inside the <c>extLst</c> element.</param>
/// <param name="payload">The payload to write; its kind is <see cref="PreservedKind.Extension"/>.</param>
internal delegate void PptxPreservedPayloadWriter(PptxXmlWriter writer, PreservedPayload payload);

/// <summary>One <c>ext</c> element of an extension list as the reader found it: handed to its owner, or preserved.</summary>
/// <param name="Uri">The <c>uri</c> attribute as written, in its case and brace form (SR-PPTX-043), or <see langword="null"/> when the element had none.</param>
/// <param name="Payload">The preserved payload of the extension, or <see langword="null"/> when the extension was handed to its owner.</param>
/// <param name="Row">The row of the extension table that lists the extension, or <see langword="null"/> when the table does not list it under its parent.</param>
internal readonly record struct ExtensionListEntry(string? Uri, PreservedPayload? Payload, PptxExtensionRow? Row)
{
    /// <summary>Gets a value indicating whether the extension went to its owner and has no payload.</summary>
    public bool IsHandedToOwner => Payload is null;
}

/// <summary>
/// The order of the <c>ext</c> elements of one extension list as they were read, known and unknown ones together, so that a save writes them in the same order
/// (FR-PPTX-104). The part reader keeps it next to the node that owns the extension list and gives it back to <see cref="ExtensionListHandler.Write"/>.
/// </summary>
/// <remarks>The layout is immutable. It refers to preserved payloads, which are immutable too; a payload that was removed from its node since the read is skipped on write.</remarks>
internal sealed class ExtensionListLayout
{
    /// <summary>Gets the layout of a list without entries, which a node that was made in memory has.</summary>
    public static ExtensionListLayout Empty { get; } = new([]);

    /// <summary>Initializes a layout.</summary>
    /// <param name="entries">The entries in the order of the file.</param>
    /// <exception cref="ArgumentException">An entry that went to its owner has no row.</exception>
    public ExtensionListLayout(ImmutableArray<ExtensionListEntry> entries)
    {
        entries = entries.IsDefault ? [] : entries;
        foreach (ExtensionListEntry entry in entries)
        {
            if (entry.IsHandedToOwner && entry.Row is null)
            {
                throw new ArgumentException("An extension handed to its owner names its row.", nameof(entries));
            }
        }

        Entries = entries;
    }

    /// <summary>Gets the entries in the order of the file.</summary>
    public ImmutableArray<ExtensionListEntry> Entries { get; }
}

/// <summary>
/// Reads and writes the extension list (<c>p:extLst</c> or <c>a:extLst</c>) of an element (spec 21 section 5.6, FR-PPTX-102 to FR-PPTX-104, SR-PPTX-043): an
/// extension whose (parent, URI) pair the extension table lists with a read delegate goes to its owner, every other extension is preserved at the
/// <see cref="PreservedAnchor.ExtensionList"/> anchor in file order, and a save writes the extensions in the order they were read.
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading.</b> <see cref="Read"/> takes the reader on the <c>extLst</c> element and the recorder of the part, with the frame of the node that owns the list
/// entered (<see cref="PreservedXmlRecorder.Enter"/>), because the preserved extensions go to the current target of the recorder. Each <c>ext</c> child is looked up by
/// its <c>uri</c> attribute under the parent element, ignoring case and braces (FR-PPTX-103). A row with a read delegate takes the extension once; a row without one
/// (a placeholder), a URI that the table does not list under the parent, an <c>ext</c> without <c>uri</c> and a repeated URI are preserved, so that no content is lost.
/// An element of the list that is not an <c>ext</c> in the namespace of the list is not content of the schema and is dropped.
/// </para>
/// <para>
/// <b>Writing.</b> <see cref="Write"/> walks the layout of the read: an extension that went to its owner is written, with the URI as it was read, when its owner has it
/// still; a preserved extension is written when its payload is still on the node; one that the owner dropped or the node lost is left out. Preserved extensions that the
/// layout does not know follow, in the order of the node, and the extensions that the owner has and the file did not hold come last, in the order of the extension table, with
/// the URI in upper case with braces (FR-PPTX-104, SR-PPTX-043). A list without extensions is not written.
/// </para>
/// <para>The handler holds no state besides its table and may be shared by threads.</para>
/// </remarks>
internal sealed class ExtensionListHandler
{
    // The element hand-off table without rows, which the walk over the children of an extension list borrows for its bookkeeping of the reader position.
    private static readonly PptxElementHandlerTable s_noRows = new([]);

    private readonly PptxExtensionTable _table;

    /// <summary>Initializes a handler over an extension table.</summary>
    /// <param name="table">The table.</param>
    /// <exception cref="ArgumentNullException"><paramref name="table"/> is <see langword="null"/>.</exception>
    public ExtensionListHandler(PptxExtensionTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        _table = table;
    }

    /// <summary>Gets the handler over the shipped extension table, <see cref="PptxExtensions.Default"/>.</summary>
    public static ExtensionListHandler Default { get; } = new(PptxExtensions.Default);

    /// <summary>Reads the extension list that the reader is on (FR-PPTX-102, FR-PPTX-103).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of the <c>extLst</c> element. On return it is on its end tag, or on its start tag when the list is empty.</param>
    /// <param name="recorder">The recorder of the part, whose current target receives the preserved extensions.</param>
    /// <param name="parentNamespace">The namespace URI of the element that carries the list.</param>
    /// <param name="parentLocalName">The local name of the element that carries the list.</param>
    /// <param name="owner">The model object that owns the list, which the read delegates receive.</param>
    /// <param name="extensionNamespace">The namespace URI of the <c>ext</c> elements, or <see langword="null"/> for that of the list; the lists of a diagram hold <c>a:ext</c>.</param>
    /// <returns>The order of the extensions, to keep for <see cref="Write"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of an element, or is not the reader of <paramref name="recorder"/>.</exception>
    public ExtensionListLayout Read(
        PptxReadContext context,
        PptxPartReader reader,
        PreservedXmlRecorder recorder,
        string parentNamespace,
        string parentLocalName,
        object owner,
        string? extensionNamespace = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(recorder);
        ArgumentNullException.ThrowIfNull(parentNamespace);
        ArgumentNullException.ThrowIfNull(parentLocalName);
        ArgumentNullException.ThrowIfNull(owner);
        if (reader.NodeType != XmlNodeType.Element)
        {
            throw new ArgumentException("The reader must be on the start tag of the extension list.", nameof(reader));
        }

        var walk = new ReadWalk(_table, context, recorder, new PptxExtensionParent(parentNamespace, parentLocalName), extensionNamespace ?? reader.NamespaceURI, owner);
        _ = s_noRows.ReadChildren(context, reader, PartKind.Unknown, owner, walk.OnChild);
        return walk.ToLayout();
    }

    /// <summary>Writes the extension list of an element (FR-PPTX-104, SR-PPTX-043).</summary>
    /// <param name="writer">The writer, inside the element that carries the list, at the place of its <c>extLst</c> child.</param>
    /// <param name="prefix">The prefix of the namespace of the list: <c>p</c> or <c>a</c>, declared on the root of the part.</param>
    /// <param name="parentNamespace">The namespace URI of the element that carries the list.</param>
    /// <param name="parentLocalName">The local name of the element that carries the list.</param>
    /// <param name="owner">The model object that owns the list, which the write delegates and presence delegates receive.</param>
    /// <param name="preserved">The preserved payloads of the node that owns the list; those of kind <see cref="PreservedKind.Extension"/> are the preserved extensions.</param>
    /// <param name="layout">The layout that <see cref="Read"/> returned for the node, or <see langword="null"/> when the node was not read from a file.</param>
    /// <param name="writePayload">Writes a preserved extension.</param>
    /// <param name="extensionPrefix">The prefix of the <c>ext</c> elements, or <see langword="null"/> for that of the list.</param>
    /// <returns><see langword="true"/> when the <c>extLst</c> element was written; <see langword="false"/> when the list has no extension and nothing was written.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="layout"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="prefix"/> is empty.</exception>
    public bool Write(
        PptxXmlWriter writer,
        string prefix,
        string parentNamespace,
        string parentLocalName,
        object owner,
        IEnumerable<PreservedPayload> preserved,
        ExtensionListLayout? layout,
        PptxPreservedPayloadWriter writePayload,
        string? extensionPrefix = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentException.ThrowIfNullOrEmpty(prefix);
        ArgumentNullException.ThrowIfNull(parentNamespace);
        ArgumentNullException.ThrowIfNull(parentLocalName);
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(preserved);
        ArgumentNullException.ThrowIfNull(writePayload);

        List<PlannedExtension> plan = Plan(parentNamespace, parentLocalName, owner, preserved, layout);
        if (plan.Count == 0)
        {
            return false;
        }

        writer.StartElement(prefix, PptxNames.ExtLst);
        foreach (PlannedExtension item in plan)
        {
            if (item.Payload is { } payload)
            {
                writePayload(writer, payload);
                continue;
            }

            writer.StartElement(extensionPrefix ?? prefix, PptxNames.Ext);
            writer.WriteAttribute("uri", item.Uri!);
            item.Row!.Write!(writer, owner);
            writer.EndElement();
        }

        writer.EndElement();
        return true;
    }

    // The extensions to write, in order: the layout of the read, the preserved extensions it does not know, and the new extensions of the owner in table order.
    private List<PlannedExtension> Plan(
        string parentNamespace,
        string parentLocalName,
        object owner,
        IEnumerable<PreservedPayload> preserved,
        ExtensionListLayout? layout)
    {
        var extensions = new List<PreservedPayload>();
        foreach (PreservedPayload payload in preserved)
        {
            if (payload.Kind == PreservedKind.Extension)
            {
                extensions.Add(payload);
            }
        }

        var available = new List<PptxExtensionRow>();
        foreach (PptxExtensionRow row in _table.GetRows(parentNamespace, parentLocalName))
        {
            if (row.Write is not null && (row.IsPresent is null || row.IsPresent(owner)))
            {
                available.Add(row);
            }
        }

        var plan = new List<PlannedExtension>();
        var written = new List<PptxExtensionRow>();
        bool[] used = new bool[extensions.Count];
        if (layout is not null)
        {
            foreach (ExtensionListEntry entry in layout.Entries)
            {
                if (entry.Payload is null)
                {
                    PptxExtensionRow? row = Find(available, entry.Row!);
                    if (row is not null && !Contains(written, row))
                    {
                        plan.Add(new PlannedExtension(entry.Uri, row, null));
                        written.Add(row);
                    }

                    continue;
                }

                int index = IndexOf(extensions, entry.Payload);
                if (index >= 0 && !used[index])
                {
                    used[index] = true;
                    plan.Add(new PlannedExtension(null, null, extensions[index]));
                }
            }
        }

        for (int i = 0; i < extensions.Count; i++)
        {
            if (!used[i])
            {
                plan.Add(new PlannedExtension(null, null, extensions[i]));
            }
        }

        foreach (PptxExtensionRow row in available)
        {
            if (!Contains(written, row))
            {
                plan.Add(new PlannedExtension(row.Uri, row, null));
            }
        }

        return plan;
    }

    // A row of a layout is the same row as one of the table when it lists the same URI: the layout may come from another instance of the table.
    private static bool Contains(List<PptxExtensionRow> rows, PptxExtensionRow row)
    {
        return Find(rows, row) is not null;
    }

    private static PptxExtensionRow? Find(List<PptxExtensionRow> rows, PptxExtensionRow row)
    {
        foreach (PptxExtensionRow candidate in rows)
        {
            if (string.Equals(candidate.Uri, row.Uri, StringComparison.Ordinal))
            {
                return candidate;
            }
        }

        return null;
    }

    private static int IndexOf(List<PreservedPayload> payloads, PreservedPayload payload)
    {
        for (int i = 0; i < payloads.Count; i++)
        {
            if (payloads[i].IsSameEntryAs(payload))
            {
                return i;
            }
        }

        return -1;
    }

    // One extension to write: a payload, or a row of the owner with the URI to write.
    private readonly record struct PlannedExtension(string? Uri, PptxExtensionRow? Row, PreservedPayload? Payload);

    // The state of one walk over the children of an extension list.
    private sealed class ReadWalk
    {
        private readonly PptxExtensionTable _table;
        private readonly PptxReadContext _context;
        private readonly PreservedXmlRecorder _recorder;
        private readonly PptxExtensionParent _parent;
        private readonly string _extensionNamespace;
        private readonly object _owner;
        private readonly List<ExtensionListEntry> _entries = [];
        private readonly List<PptxExtensionRow> _taken = [];

        public ReadWalk(
            PptxExtensionTable table,
            PptxReadContext context,
            PreservedXmlRecorder recorder,
            PptxExtensionParent parent,
            string extensionNamespace,
            object owner)
        {
            _table = table;
            _context = context;
            _recorder = recorder;
            _parent = parent;
            _extensionNamespace = extensionNamespace;
            _owner = owner;
        }

        public ExtensionListLayout ToLayout()
        {
            return new ExtensionListLayout([.. _entries]);
        }

        // The callback for the children of the list: the reader is on the start tag of the child, and the walk leaves it where the child ends.
        public void OnChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            if (!string.Equals(child.Namespace, _extensionNamespace, StringComparison.Ordinal)
                || !string.Equals(child.LocalName, PptxNames.Ext, StringComparison.Ordinal))
            {
                return;
            }

            string? uri = reader.GetAttribute("uri");
            PptxExtensionRow? row = null;
            if (uri is not null && _table.TryGet(_parent.Namespace, _parent.LocalName, uri, out row)
                && row.Read is { } read && !_taken.Contains(row))
            {
                _taken.Add(row);
                _entries.Add(new ExtensionListEntry(uri, null, row));
                read(_context, reader, _owner);
                return;
            }

            PreservedPayload payload = _recorder.RecordExtension();
            _entries.Add(new ExtensionListEntry(uri, payload, row));
        }
    }
}
