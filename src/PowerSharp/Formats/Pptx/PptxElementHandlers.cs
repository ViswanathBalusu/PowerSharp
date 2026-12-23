// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Xml;
using PowerSharp.Security.Protection;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// Reads one child element of a part root or of a page's <c>p:cSld</c> into the owning page (spec 21 section 6.2, FR-PPTX-030). The reader is on the
/// start tag of the child, with its attributes available. The handler may consume the element or any part of it, including none, or all of it with
/// <see cref="XmlReader.Skip"/> or <see cref="XmlReader.ReadOuterXml"/>: the caller skips what is left of the child and carries on with the next sibling.
/// A handler must not read beyond the first node after the end tag of its child.
/// </summary>
/// <param name="context">The read context of the load (limits, diagnostics, conformance class).</param>
/// <param name="reader">The reader, on the start tag of the child.</param>
/// <param name="owner">The model object that owns the element: the page or presentation that was passed to <see cref="PptxElementHandlerTable.ReadChildren"/>.</param>
internal delegate void PptxElementReadHandler(PptxReadContext context, PptxPartReader reader, object owner);

/// <summary>Writes the XML of one child element that a <see cref="PptxElementReadHandler"/> pairs with, from the owning page (spec 21 section 6.2).</summary>
/// <param name="writer">The writer, positioned in the content of the parent element, where the child belongs.</param>
/// <param name="owner">The model object that owns the element.</param>
internal delegate void PptxElementWriteHandler(XmlWriter writer, object owner);

/// <summary>
/// Receives a child element that no handler is registered for, for the preservation story to record (spec 21 section 6.2, FR-PPTX-030). The reader is
/// on the start tag of the child. The callback may read the element (for example to capture its raw XML); the caller skips whatever it leaves unread.
/// </summary>
/// <param name="child">Where the child stands: the part kind, the parent, the name of the child and its position among its siblings.</param>
/// <param name="reader">The reader, on the start tag of the child.</param>
internal delegate void PptxUnhandledChildHandler(in PptxUnhandledChild child, PptxPartReader reader);

/// <summary>A child element of a container that no handler of the hand-off table reads, and where it stands (spec 21 section 6.2, FR-PPTX-030).</summary>
/// <param name="Kind">The kind of the part that holds the container.</param>
/// <param name="ParentNamespace">The namespace URI of the container element.</param>
/// <param name="ParentLocalName">The local name of the container element: the root of the part or <c>cSld</c>.</param>
/// <param name="Namespace">The namespace URI of the child.</param>
/// <param name="LocalName">The local name of the child.</param>
/// <param name="ChildIndex">
/// The position of the child among all element children of the container, counting from 0 and counting handled children as well, in the view that the
/// markup-compatibility reader presents. It is the anchor that keeps a preserved child between its mapped siblings when the part is written back.
/// </param>
/// <param name="Owner">The number of the chapter that owns the element when the table lists it (its handler is not registered yet), or 0 when the table does not list it.</param>
internal readonly record struct PptxUnhandledChild(
    PartKind Kind,
    string ParentNamespace,
    string ParentLocalName,
    string Namespace,
    string LocalName,
    int ChildIndex,
    int Owner);

/// <summary>The counts that <see cref="PptxElementHandlerTable.ReadChildren"/> returns.</summary>
/// <param name="Handled">The number of children that a registered handler read.</param>
/// <param name="Unhandled">The number of children that no handler was registered for and that went to the unhandled-child callback.</param>
internal readonly record struct PptxChildDispatch(int Handled, int Unhandled);

/// <summary>
/// One row of the element hand-off table of spec 21 section 6.2: the child element of a container, for each page kind the row covers, with the pair of
/// delegates that the owner chapter registers. A row without a <see cref="Read"/> delegate is a placeholder: its children are preserved.
/// </summary>
internal sealed class PptxElementHandlerRow
{
    /// <summary>Initializes a row.</summary>
    /// <param name="kinds">The part kinds whose container holds the child.</param>
    /// <param name="parentLocalName">The local name of the container (in the PresentationML namespace) when it is not the root of the part, such as <c>cSld</c>; <see langword="null"/> for the root element of the part.</param>
    /// <param name="childLocalName">The local name of the child, in the PresentationML namespace.</param>
    /// <param name="owner">The number of the owner chapter.</param>
    /// <param name="read">The read delegate, or <see langword="null"/> while the owner has not registered one.</param>
    /// <param name="write">The write delegate, or <see langword="null"/> while the owner has not registered one.</param>
    /// <exception cref="ArgumentException"><paramref name="kinds"/> is empty or default.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="childLocalName"/> is <see langword="null"/>.</exception>
    public PptxElementHandlerRow(
        ImmutableArray<PartKind> kinds,
        string? parentLocalName,
        string childLocalName,
        int owner,
        PptxElementReadHandler? read = null,
        PptxElementWriteHandler? write = null)
    {
        ArgumentNullException.ThrowIfNull(childLocalName);
        if (kinds.IsDefaultOrEmpty)
        {
            throw new ArgumentException("A row covers at least one part kind.", nameof(kinds));
        }

        Kinds = kinds;
        ParentLocalName = parentLocalName;
        ChildLocalName = childLocalName;
        Owner = owner;
        Read = read;
        Write = write;
    }

    /// <summary>Gets the part kinds whose container holds the child.</summary>
    public ImmutableArray<PartKind> Kinds { get; }

    /// <summary>Gets the local name of the container, or <see langword="null"/> when the child belongs to the root element of the part.</summary>
    public string? ParentLocalName { get; }

    /// <summary>Gets the local name of the child, in the PresentationML namespace.</summary>
    public string ChildLocalName { get; }

    /// <summary>Gets the number of the chapter that owns the element and registers its handlers.</summary>
    public int Owner { get; }

    /// <summary>Gets the read delegate, or <see langword="null"/> when none is registered and the child is preserved.</summary>
    public PptxElementReadHandler? Read { get; }

    /// <summary>Gets the write delegate, or <see langword="null"/> when none is registered.</summary>
    public PptxElementWriteHandler? Write { get; }

    /// <summary>Gets a value indicating whether a read delegate is registered.</summary>
    public bool IsRegistered => Read is not null;
}

/// <summary>
/// An element hand-off table: maps (part kind, container, child element) to a <see cref="PptxElementHandlerRow"/> and dispatches the children of a container
/// through it (spec 21 section 6.2, FR-PPTX-030). The shipped table is <see cref="PptxElementHandlers.Default"/>; a table can be built over other rows,
/// which is how the tests dispatch to fake handlers.
/// </summary>
/// <remarks>
/// <para>
/// <b>Lookup.</b> A row is found by the kind of the part, whether the container is the root element of the part or a named container (<c>p:cSld</c>), and
/// the expanded name of the child. All names are in the PresentationML namespace. Names are compared ordinally; the readers hand out the atomized
/// strings of the load, so the comparison is mostly a reference test.
/// </para>
/// <para>
/// <b>Dispatch.</b> <see cref="ReadChildren"/> walks the element children of a container in document order. A child with a registered handler goes to it;
/// every other child, including the children of rows that are only placeholders, goes to the unhandled-child callback together with its position, which is
/// what lets the preservation story keep it at its place between mapped siblings. Either way the dispatcher leaves the reader on the end of the child.
/// </para>
/// </remarks>
internal sealed class PptxElementHandlerTable
{
    private readonly FrozenDictionary<PartKind, PptxElementHandlerRow[]> _byKind;

    /// <summary>Initializes a table over rows.</summary>
    /// <param name="rows">The rows.</param>
    /// <exception cref="ArgumentNullException"><paramref name="rows"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Two rows cover the same child of the same container for one part kind.</exception>
    public PptxElementHandlerTable(IEnumerable<PptxElementHandlerRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var byKind = new Dictionary<PartKind, List<PptxElementHandlerRow>>();
        var all = new List<PptxElementHandlerRow>();
        foreach (PptxElementHandlerRow row in rows)
        {
            ArgumentNullException.ThrowIfNull(row);
            all.Add(row);
            foreach (PartKind kind in row.Kinds)
            {
                if (!byKind.TryGetValue(kind, out List<PptxElementHandlerRow>? list))
                {
                    list = [];
                    byKind.Add(kind, list);
                }

                foreach (PptxElementHandlerRow other in list)
                {
                    if (string.Equals(other.ParentLocalName, row.ParentLocalName, StringComparison.Ordinal)
                        && string.Equals(other.ChildLocalName, row.ChildLocalName, StringComparison.Ordinal))
                    {
                        throw new ArgumentException(
                            "Two rows cover " + (row.ParentLocalName ?? "the root") + "/" + row.ChildLocalName + " of " + kind + ".",
                            nameof(rows));
                    }
                }

                list.Add(row);
            }
        }

        Rows = [.. all];
        var frozen = new Dictionary<PartKind, PptxElementHandlerRow[]>(byKind.Count);
        foreach (KeyValuePair<PartKind, List<PptxElementHandlerRow>> pair in byKind)
        {
            frozen.Add(pair.Key, [.. pair.Value]);
        }

        _byKind = frozen.ToFrozenDictionary();
    }

    /// <summary>Gets the rows of the table, in the order they were given.</summary>
    public ImmutableArray<PptxElementHandlerRow> Rows { get; }

    /// <summary>Finds the row of a child.</summary>
    /// <param name="kind">The kind of the part.</param>
    /// <param name="parentLocalName">The local name of the container, or <see langword="null"/> for the root element of the part.</param>
    /// <param name="childNamespace">The namespace URI of the child; only the PresentationML namespace has rows.</param>
    /// <param name="childLocalName">The local name of the child.</param>
    /// <param name="row">The row, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the table lists the child. The row may still be a placeholder; see <see cref="PptxElementHandlerRow.IsRegistered"/>.</returns>
    public bool TryGet(PartKind kind, string? parentLocalName, string childNamespace, string childLocalName, [NotNullWhen(true)] out PptxElementHandlerRow? row)
    {
        row = null;
        if (!string.Equals(childNamespace, PptxNames.PresentationMl, StringComparison.Ordinal)
            || !_byKind.TryGetValue(kind, out PptxElementHandlerRow[]? candidates))
        {
            return false;
        }

        foreach (PptxElementHandlerRow candidate in candidates)
        {
            if (string.Equals(candidate.ChildLocalName, childLocalName, StringComparison.Ordinal)
                && string.Equals(candidate.ParentLocalName, parentLocalName, StringComparison.Ordinal))
            {
                row = candidate;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Dispatches the element children of the container that the reader is on: each child with a registered read handler to it, every other child to
    /// <paramref name="onUnhandled"/> (FR-PPTX-030).
    /// </summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of the container: the root element of the part, or a container such as <c>p:cSld</c>. On return it is on the end tag of the container, or on its start tag when the container is empty.</param>
    /// <param name="kind">The kind of the part that holds the container.</param>
    /// <param name="owner">The model object that owns the children, which handlers receive.</param>
    /// <param name="onUnhandled">The callback for children without a registered handler, or <see langword="null"/> to drop them.</param>
    /// <returns>How many children went to handlers and how many to the callback.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="reader"/> or <paramref name="owner"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of an element.</exception>
    public PptxChildDispatch ReadChildren(
        PptxReadContext context,
        PptxPartReader reader,
        PartKind kind,
        object owner,
        PptxUnhandledChildHandler? onUnhandled = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(owner);
        if (reader.NodeType != XmlNodeType.Element)
        {
            throw new ArgumentException("The reader must be on the start tag of the container.", nameof(reader));
        }

        string parentNamespace = reader.NamespaceURI;
        string parentLocalName = reader.LocalName;
        string? lookupParent = reader.Depth == 0 ? null : parentLocalName;
        int depth = reader.Depth;
        int childDepth = depth + 1;
        int handled = 0;
        int unhandled = 0;
        int index = 0;
        if (reader.IsEmptyElement)
        {
            return default;
        }

        bool onNextChild = false;
        while (onNextChild || reader.Read())
        {
            onNextChild = false;
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                break;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            string childNamespace = reader.NamespaceURI;
            string childLocalName = reader.LocalName;
            long nodesBefore = reader.NodesRead;
            if (TryGet(kind, lookupParent, childNamespace, childLocalName, out PptxElementHandlerRow? row) && row.Read is { } read)
            {
                read(context, reader, owner);
                handled++;
            }
            else
            {
                unhandled++;
                if (onUnhandled is not null)
                {
                    var child = new PptxUnhandledChild(kind, parentNamespace, parentLocalName, childNamespace, childLocalName, index, row?.Owner ?? 0);
                    onUnhandled(in child, reader);
                }
            }

            index++;
            ChildEnd end = FinishChild(reader, childDepth, nodesBefore);
            if (end == ChildEnd.OnNextChild)
            {
                onNextChild = true;
            }
            else if (end != ChildEnd.AtEnd)
            {
                break;
            }
        }

        return new PptxChildDispatch(handled, unhandled);
    }

    // Where the reader stands after a handler or the callback has had its child.
    internal enum ChildEnd
    {
        // On the end tag of the child, or on the start tag of an empty child: the next Read moves to the next sibling.
        AtEnd,

        // The handler consumed the child and moved on to the start tag of the next sibling (XmlReader.Skip, ReadOuterXml): that sibling is dispatched next, without a Read.
        OnNextChild,

        // The reader is outside the container (on its end tag, or beyond it): the walk is over.
        Outside,
    }

    // Brings the reader to the end of the child that started at childDepth, whatever the handler left unread, and says where it stands.
    internal static ChildEnd FinishChild(PptxPartReader reader, int childDepth, long nodesBefore)
    {
        reader.MoveToElement();
        if (reader.NodesRead == nodesBefore)
        {
            // The handler read no node, so the reader is still on the start tag of the child: skip its content.
            return SkipToEndOfChild(reader, childDepth);
        }

        if (reader.Depth < childDepth)
        {
            return ChildEnd.Outside;
        }

        if (reader.Depth == childDepth)
        {
            return reader.NodeType switch
            {
                XmlNodeType.EndElement => ChildEnd.AtEnd,

                // The start tag of the next sibling, or white space, a comment or text between siblings: the walk goes on from this node.
                _ => ChildEnd.OnNextChild,
            };
        }

        // Deeper than the child: the handler stopped inside it.
        return SkipToEndOfChild(reader, childDepth);
    }

    private static ChildEnd SkipToEndOfChild(PptxPartReader reader, int childDepth)
    {
        if (reader.Depth == childDepth && reader.NodeType == XmlNodeType.Element && reader.IsEmptyElement)
        {
            return ChildEnd.AtEnd;
        }

        while (!(reader.NodeType == XmlNodeType.EndElement && reader.Depth == childDepth))
        {
            if (!reader.Read())
            {
                return ChildEnd.Outside;
            }
        }

        return ChildEnd.AtEnd;
    }
}

/// <summary>
/// The static element hand-off table of spec 21 section 6.2 (FR-PPTX-030, IR-PPTX-003): which child of a part root, or of <c>p:cSld</c>, belongs to which area
/// chapter, with the read and write delegates that chapter registers.
/// </summary>
/// <remarks>
/// <para>
/// <b>Adding a handler.</b> The rows are one line each in <see cref="s_rows"/>. An area epic fills in its row by naming its static methods in the trailing
/// <c>read:</c> and <c>write:</c> arguments of that line, and by nothing else: no switch, no reflection and no module initializer (AP6); the delegates are
/// method groups, so the table is trimming and NativeAOT safe. A row without a read delegate is a placeholder: the child is passed to the unhandled-child
/// callback, which the preservation story wires to its recorder, so a deck round-trips before the area epics exist.
/// </para>
/// <para>
/// The row "other children" of <c>p:presentation</c> in section 6.2 is not a row: those children (the master, slide and section lists, sizes, and so on) are mapped
/// by the presentation-part reader of this epic and need no hand-off.
/// </para>
/// </remarks>
internal static class PptxElementHandlers
{
    // The kinds of parts that have a p:cSld, and the kinds that have each root-level element of the table.
    private static readonly ImmutableArray<PartKind> s_pageKinds =
    [
        PartKind.Slide,
        PartKind.SlideLayout,
        PartKind.SlideMaster,
        PartKind.NotesSlide,
        PartKind.NotesMaster,
        PartKind.HandoutMaster,
    ];

    private static readonly ImmutableArray<PartKind> s_presentation = [PartKind.Presentation];
    private static readonly ImmutableArray<PartKind> s_slideLayoutNotes = [PartKind.Slide, PartKind.SlideLayout, PartKind.NotesSlide];
    private static readonly ImmutableArray<PartKind> s_masters = [PartKind.SlideMaster, PartKind.NotesMaster, PartKind.HandoutMaster];
    private static readonly ImmutableArray<PartKind> s_slideLayoutMaster = [PartKind.Slide, PartKind.SlideLayout, PartKind.SlideMaster];
    private static readonly ImmutableArray<PartKind> s_layoutAndMasters = [PartKind.SlideLayout, PartKind.SlideMaster, PartKind.NotesMaster, PartKind.HandoutMaster];
    private static readonly ImmutableArray<PartKind> s_slideMaster = [PartKind.SlideMaster];
    private static readonly ImmutableArray<PartKind> s_notesMaster = [PartKind.NotesMaster];

    // Column order of section 6.2: part root or container, child element, owner chapter. An owner chapter registers its handlers by adding read: and write: to its lines.
    private static readonly PptxElementHandlerRow[] s_rows =
    [
        // p:presentation
        Row(s_presentation, null, PptxNames.EmbeddedFontLst, owner: 12),
        Row(s_presentation, null, PptxNames.DefaultTextStyle, owner: 11),
        Row(s_presentation, null, PptxNames.ModifyVerifier, owner: 32, read: ModifyVerifierHandlers.Read, write: ModifyVerifierHandlers.Write),

        // p:cSld of every page kind
        Row(s_pageKinds, PptxNames.CSld, PptxNames.Bg, owner: 10),
        Row(s_pageKinds, PptxNames.CSld, PptxNames.SpTree, owner: 9),
        Row(s_pageKinds, PptxNames.CSld, PptxNames.Controls, owner: 15),
        Row(s_pageKinds, PptxNames.CSld, PptxNames.CustDataLst, owner: 7),

        // Colour map and its override
        Row(s_slideLayoutNotes, null, PptxNames.ClrMapOvr, owner: 8),
        Row(s_masters, null, PptxNames.ClrMap, owner: 8),

        // Transitions and timing
        Row(s_slideLayoutMaster, null, PptxNames.Transition, owner: 20),
        Row(s_slideLayoutMaster, null, PptxNames.Timing, owner: 20),

        // Header and footer, text styles
        Row(s_layoutAndMasters, null, PptxNames.Hf, owner: 7),
        Row(s_slideMaster, null, PptxNames.TxStyles, owner: 11),
        Row(s_notesMaster, null, PptxNames.NotesStyle, owner: 11),
    ];

    /// <summary>Gets the shipped element hand-off table, over the rows of spec 21 section 6.2.</summary>
    public static PptxElementHandlerTable Default { get; } = new(s_rows);

    private static PptxElementHandlerRow Row(
        ImmutableArray<PartKind> kinds,
        string? parent,
        string child,
        int owner,
        PptxElementReadHandler? read = null,
        PptxElementWriteHandler? write = null)
    {
        return new PptxElementHandlerRow(kinds, parent, child, owner, read, write);
    }
}
